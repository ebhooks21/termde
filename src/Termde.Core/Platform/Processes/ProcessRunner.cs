/**
* ProcessRunner.cs
* Author: Eric Hooks, 2026
* Purpose: Runs external programs for termde with .NET's Process class: output captured or
* streamed line by line, standard input written or closed, cancellation and timeouts that
* stop the whole process tree, and (on Linux) no controlling terminal for the program. Also
* starts programs termde keeps talking to.
*/

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Termde.Core.Platform.Processes;

/**
* <summary>
* <see cref="IProcessRunner"/> and <see cref="IProcessStarter"/> built on <see cref="Process"/>.
* <para>
* On Linux every program is started through setsid(1), which gives it a session of its own
* without a controlling terminal. Without that, a program could still open /dev/tty
* directly, as git does to ask for a password and ssh and gpg do for passphrases, and draw
* over termde's screen while both read the same keys. With it, such a program fails to open
* /dev/tty and falls back to its non-interactive behavior (termde supplies credentials
* through askpass helpers in Phase 10). When setsid is not installed, programs run without
* this protection and a warning is logged once.
* </para>
* </summary>
*/
public sealed partial class ProcessRunner : IProcessRunner, IProcessStarter
{
    /**
    * <summary>
    * How long to keep reading output after the program has exited. Output normally closes
    * when the program exits, but a background process it started may keep it open; after
    * this time the output read so far is returned rather than waiting for that process.
    * </summary>
    */
    public static readonly TimeSpan OutputDrainTimeout = TimeSpan.FromSeconds(1);

    /** <summary>How long to wait for a stopped program to exit before giving up on it.</summary> */
    private static readonly TimeSpan KillWaitTimeout = TimeSpan.FromSeconds(5);

    /** <summary>UTF-8 without a byte order mark, for input and output.</summary> */
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /** <summary>Finds programs.</summary> */
    private readonly IExecutableLocator _locator;

    /** <summary>Writes diagnostics to the log file.</summary> */
    private readonly ILogger<ProcessRunner> _logger;

    /** <summary>The full path of setsid, found on first use; null where it is not used or not installed.</summary> */
    private readonly Lazy<string?> _setsid;

    /**
    * <summary>
    * Creates the runner.
    * </summary>
    * <param name="locator">Finds programs.</param>
    * <param name="logger">The log.</param>
    */
    public ProcessRunner(IExecutableLocator locator, ILogger<ProcessRunner> logger)
    {
        _locator = locator;
        _logger = logger;
        _setsid = new Lazy<string?>(FindSetsid);
    }

    /** <inheritdoc/> */
    public Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken)
    {
        return RunCoreAsync(request, onOutput: null, cancellationToken);
    }

    /** <inheritdoc/> */
    public Task<ProcessResult> StreamAsync(ProcessRequest request, Action<ProcessOutputLine> onOutput, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(onOutput);
        return RunCoreAsync(request, onOutput, cancellationToken);
    }

    /** <inheritdoc/> */
    public IRunningProcess Start(ProcessRequest request, Action<string> onErrorLine)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(onErrorLine);
        Process process = new() { StartInfo = CreateStartInfo(request, Locate(request)) };
        try
        {
            process.Start();
        }
        catch
        {
            process.Dispose();
            throw;
        }

        LogStarted(request, process.Id);
        return new RunningProcess(this, process, request, onErrorLine);
    }

    /**
    * <summary>
    * Finds a request's program, and checks its working directory.
    * </summary>
    * <param name="request">What to run.</param>
    * <returns>The program's full path.</returns>
    */
    private string Locate(ProcessRequest request)
    {
        string program = _locator.Find(request.FileName)
            ?? throw new FileNotFoundException($"Program not found: {request.FileName}", request.FileName);
        return request.WorkingDirectory is null || Directory.Exists(request.WorkingDirectory)
            ? program
            : throw new DirectoryNotFoundException($"Working directory not found: {request.WorkingDirectory}");
    }

    /**
    * <summary>
    * Runs a program: starts it, feeds its input, reads its output (capturing it, or
    * reporting it line by line when <paramref name="onOutput"/> is set), and waits for it,
    * stopping it on cancellation or timeout.
    * </summary>
    * <param name="request">What to run.</param>
    * <param name="onOutput">Receives output lines, or null to capture the output instead.</param>
    * <param name="cancellationToken">Stops the program.</param>
    * <returns>The result.</returns>
    */
    private async Task<ProcessResult> RunCoreAsync(ProcessRequest request, Action<ProcessOutputLine>? onOutput, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        string program = Locate(request);
        using Process process = new() { StartInfo = CreateStartInfo(request, program) };
        using CancellationTokenSource timeout = new();
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        // A line callback that throws stops the program, whose output would otherwise go unread
        void StopAfterCallbackFailure()
        {
            try
            {
                stop.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The run has already ended
            }
        }

        long started = Stopwatch.GetTimestamp();
        process.Start();
        if (request.Timeout is { } limit)
        {
            timeout.CancelAfter(limit);
        }

        LogStarted(request, process.Id);

        // Input and both outputs are handled at the same time, so a program that fills one
        // pipe while termde writes or reads another can never deadlock
        Task input = WriteInputAsync(process.StandardInput, request.StandardInput);
        OutputReader? output = request.DiscardOutput ? null : new OutputReader(process, onOutput, StopAfterCallbackFailure);

        try
        {
            try
            {
                await process.WaitForExitAsync(stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                await StopAsync(process, request).ConfigureAwait(false);
                output?.Close();
                output?.ThrowIfCallbackFailed();
                if (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    throw new TimeoutException($"{request.Describe()} did not finish within {request.Timeout} and was stopped.");
                }

                throw new OperationCanceledException($"{request.Describe()} was canceled and stopped.", cancellationToken);
            }

            await input.ConfigureAwait(false);
            if (output is not null)
            {
                bool ended = await output.WaitForEndAsync(OutputDrainTimeout, cancellationToken).ConfigureAwait(false);
                output.Close();
                output.ThrowIfCallbackFailed();
                if (!ended)
                {
                    LogOutputLeftOpen(request);
                }
            }
        }
        finally
        {
            // No line is reported after this method returns, whatever happened
            output?.Close();
        }

        TimeSpan duration = Stopwatch.GetElapsedTime(started);
        LogExited(request, process.ExitCode, duration);
        return new ProcessResult(process.ExitCode, output?.StandardOutput ?? string.Empty, output?.StandardError ?? string.Empty, duration);
    }

    /**
    * <summary>
    * Builds the start information: every stream redirected, UTF-8 throughout, the
    * environment changes applied, and setsid in front of the program where it is used.
    * </summary>
    * <param name="request">What to run.</param>
    * <param name="program">The program's full path.</param>
    * <returns>The start information.</returns>
    */
    private ProcessStartInfo CreateStartInfo(ProcessRequest request, string program)
    {
        string? setsid = _setsid.Value;
        ProcessStartInfo info = new()
        {
            FileName = setsid ?? program,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = Utf8,
            StandardOutputEncoding = Utf8,
            StandardErrorEncoding = Utf8,
            WorkingDirectory = request.WorkingDirectory ?? string.Empty,
        };

        // setsid runs the program in place (it only forks when it is a process group leader,
        // which a child of termde never is), so the process id stays the program's own
        if (setsid is not null)
        {
            info.ArgumentList.Add(program);
        }

        foreach (string argument in request.Arguments)
        {
            info.ArgumentList.Add(argument);
        }

        foreach ((string name, string? value) in request.Environment)
        {
            if (value is null)
            {
                info.Environment.Remove(name);
            }
            else
            {
                info.Environment[name] = value;
            }
        }

        return info;
    }

    /**
    * <summary>
    * Writes the input and closes standard input. A program that exits without reading all
    * of its input closes the pipe; that is not an error.
    * </summary>
    * <param name="writer">The program's standard input.</param>
    * <param name="text">The input, or null to close standard input at once.</param>
    * <returns>A task that completes when standard input is closed.</returns>
    */
    private static async Task WriteInputAsync(StreamWriter writer, string? text)
    {
        try
        {
            if (text is not null)
            {
                await writer.WriteAsync(text).ConfigureAwait(false);
            }

            writer.Close();
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // The program closed its input early (EPIPE), or was stopped and disposed
        }
    }

    /**
    * <summary>
    * Stops a program and every process it started, then waits briefly for it to exit.
    * </summary>
    * <param name="process">The program.</param>
    * <param name="request">What was run, for the log.</param>
    * <returns>A task that completes when the program has exited or the wait gave up.</returns>
    */
    private async Task StopAsync(Process process, ProcessRequest request)
    {
        LogStopping(request, process.Id);
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            // It exited by itself in the meantime, or is already gone
        }

        try
        {
            await process.WaitForExitAsync(CancellationToken.None).WaitAsync(KillWaitTimeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            LogNotStopped(request, process.Id);
        }
    }

    /**
    * <summary>
    * Finds setsid on Linux, where it detaches programs from the terminal.
    * </summary>
    * <returns>Its full path, or null.</returns>
    */
    private string? FindSetsid()
    {
        if (!OperatingSystem.IsLinux())
        {
            return null;
        }

        string? setsid = _locator.Find("setsid");
        if (setsid is null)
        {
            LogNoSetsid();
        }

        return setsid;
    }

    /**
    * <summary>
    * Logs that a program started.
    * </summary>
    * <param name="request">What was run.</param>
    * <param name="processId">Its process id.</param>
    */
    private void LogStarted(ProcessRequest request, int processId)
    {
        if (_logger.IsEnabled(LogLevel.Debug))
        {
            string commandLine = request.Describe();
            string directory = request.WorkingDirectory ?? Environment.CurrentDirectory;
            LogStartedMessage(commandLine, processId, directory);
        }
    }

    /**
    * <summary>
    * Logs that a program exited.
    * </summary>
    * <param name="request">What was run.</param>
    * <param name="exitCode">Its exit code.</param>
    * <param name="duration">How long it ran.</param>
    */
    private void LogExited(ProcessRequest request, int exitCode, TimeSpan duration)
    {
        if (_logger.IsEnabled(LogLevel.Debug))
        {
            string commandLine = request.Describe();
            long milliseconds = (long)duration.TotalMilliseconds;
            LogExitedMessage(commandLine, exitCode, milliseconds);
        }
    }

    /**
    * <summary>
    * Logs that a program is being stopped.
    * </summary>
    * <param name="request">What was run.</param>
    * <param name="processId">Its process id.</param>
    */
    private void LogStopping(ProcessRequest request, int processId)
    {
        if (_logger.IsEnabled(LogLevel.Information))
        {
            string commandLine = request.Describe();
            LogStoppingMessage(commandLine, processId);
        }
    }

    /**
    * <summary>
    * Logs that a stopped program did not exit.
    * </summary>
    * <param name="request">What was run.</param>
    * <param name="processId">Its process id.</param>
    */
    private void LogNotStopped(ProcessRequest request, int processId)
    {
        if (_logger.IsEnabled(LogLevel.Warning))
        {
            string commandLine = request.Describe();
            LogNotStoppedMessage(commandLine, processId);
        }
    }

    /**
    * <summary>
    * Logs that output was still open after the program exited.
    * </summary>
    * <param name="request">What was run.</param>
    */
    private void LogOutputLeftOpen(ProcessRequest request)
    {
        if (_logger.IsEnabled(LogLevel.Warning))
        {
            string commandLine = request.Describe();
            LogOutputLeftOpenMessage(commandLine);
        }
    }

    /**
    * <summary>Logs a started program.</summary>
    * <param name="commandLine">The command line.</param>
    * <param name="processId">The process id.</param>
    * <param name="directory">The working directory.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "Running {CommandLine} (process {ProcessId}) in {Directory}")]
    private partial void LogStartedMessage(string commandLine, int processId, string directory);

    /**
    * <summary>Logs an exited program.</summary>
    * <param name="commandLine">The command line.</param>
    * <param name="exitCode">The exit code.</param>
    * <param name="milliseconds">How long it ran.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "{CommandLine} exited with {ExitCode} after {Milliseconds} ms")]
    private partial void LogExitedMessage(string commandLine, int exitCode, long milliseconds);

    /**
    * <summary>Logs a program being stopped.</summary>
    * <param name="commandLine">The command line.</param>
    * <param name="processId">The process id.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Stopping {CommandLine} (process {ProcessId}) and everything it started")]
    private partial void LogStoppingMessage(string commandLine, int processId);

    /**
    * <summary>Logs a program that did not exit after being stopped.</summary>
    * <param name="commandLine">The command line.</param>
    * <param name="processId">The process id.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "{CommandLine} (process {ProcessId}) did not exit after being stopped")]
    private partial void LogNotStoppedMessage(string commandLine, int processId);

    /**
    * <summary>Logs output that stayed open after exit.</summary>
    * <param name="commandLine">The command line.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "{CommandLine} exited, but a process it started still holds its output open; returning the output read so far")]
    private partial void LogOutputLeftOpenMessage(string commandLine);

    /** <summary>Logs that setsid is missing.</summary> */
    [LoggerMessage(Level = LogLevel.Warning, Message = "setsid was not found: external programs keep termde's controlling terminal and could draw on the screen")]
    private partial void LogNoSetsid();

    /**
    * <summary>
    * A program that runs on, whose standard error is read in the background.
    * </summary>
    */
    private sealed class RunningProcess : IRunningProcess
    {
        /** <summary>Stops it and logs.</summary> */
        private readonly ProcessRunner _runner;

        /** <summary>The process.</summary> */
        private readonly Process _process;

        /** <summary>What was run, for the log.</summary> */
        private readonly ProcessRequest _request;

        /** <summary>Completes when its standard error has ended.</summary> */
        private readonly Task _errors;

        /** <summary>Whether it was disposed of.</summary> */
        private int _disposed;

        /**
        * <summary>
        * Follows a started program.
        * </summary>
        * <param name="runner">Stops it and logs.</param>
        * <param name="process">The process.</param>
        * <param name="request">What was run.</param>
        * <param name="onErrorLine">Takes each line of its standard error.</param>
        */
        public RunningProcess(ProcessRunner runner, Process process, ProcessRequest request, Action<string> onErrorLine)
        {
            _runner = runner;
            _process = process;
            _request = request;
            Id = process.Id;
            Input = process.StandardInput.BaseStream;
            Output = process.StandardOutput.BaseStream;
            _errors = ReadErrorsAsync(process.StandardError, onErrorLine);
            Exited = WaitAsync();
        }

        /** <inheritdoc/> */
        public int Id { get; }

        /** <inheritdoc/> */
        public Stream Input { get; }

        /** <inheritdoc/> */
        public Stream Output { get; }

        /** <inheritdoc/> */
        public Task<int> Exited { get; }

        /** <inheritdoc/> */
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            if (!Exited.IsCompleted)
            {
                await _runner.StopAsync(_process, _request).ConfigureAwait(false);
            }

            // Something it started may hold its error output open
            await Task.WhenAny(_errors, Task.Delay(OutputDrainTimeout)).ConfigureAwait(false);
            _process.Dispose();
        }

        /**
        * <summary>
        * Waits for the exit.
        * </summary>
        * <returns>The exit code; -1 when the program was given up on.</returns>
        */
        private async Task<int> WaitAsync()
        {
            long started = Stopwatch.GetTimestamp();
            try
            {
                await _process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                int code = _process.ExitCode;
                _runner.LogExited(_request, code, Stopwatch.GetElapsedTime(started));
                return code;
            }
            catch (InvalidOperationException)
            {
                // It did not exit after being stopped, and was disposed of
                return -1;
            }
        }

        /**
        * <summary>
        * Reads the standard error to its end.
        * </summary>
        * <param name="reader">The standard error.</param>
        * <param name="onErrorLine">Takes each line.</param>
        * <returns>A task that completes at its end.</returns>
        */
        private static async Task ReadErrorsAsync(StreamReader reader, Action<string> onErrorLine)
        {
            try
            {
                while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
                {
                    onErrorLine(line);
                }
            }
            catch (Exception exception) when (exception is IOException or ObjectDisposedException)
            {
                // The program was stopped and disposed of
            }
        }
    }

    /**
    * <summary>
    * Reads a program's standard output and standard error at the same time, capturing them
    * or splitting them into lines for a callback. Everything that touches the captured text
    * or calls the callback holds one lock, so callbacks never overlap and nothing changes
    * after <see cref="Close"/>.
    * </summary>
    */
    private sealed class OutputReader
    {
        /** <summary>Size of each read, in characters.</summary> */
        private const int BufferSize = 4096;

        /** <summary>Receives lines in streaming mode; null when capturing.</summary> */
        private readonly Action<ProcessOutputLine>? _onOutput;

        /** <summary>Called (outside the lock) when the line callback throws.</summary> */
        private readonly Action _onCallbackFailed;

        /** <summary>Guards the captured text, the callback, and the closed flag.</summary> */
        private readonly Lock _lock = new();

        /** <summary>Captured standard output (capture mode only).</summary> */
        private readonly StringBuilder _standardOutput = new();

        /** <summary>Captured standard error (capture mode only).</summary> */
        private readonly StringBuilder _standardError = new();

        /** <summary>Completes when both outputs have reached their end.</summary> */
        private readonly Task _bothEnded;

        /** <summary>True once the run has ended: later output is dropped.</summary> */
        private bool _closed;

        /** <summary>The first exception thrown by the line callback, if any.</summary> */
        private ExceptionDispatchInfo? _callbackFailure;

        /**
        * <summary>
        * Starts reading both outputs.
        * </summary>
        * <param name="process">The started program.</param>
        * <param name="onOutput">Receives lines, or null to capture.</param>
        * <param name="onCallbackFailed">Called when <paramref name="onOutput"/> throws, to stop the program.</param>
        */
        public OutputReader(Process process, Action<ProcessOutputLine>? onOutput, Action onCallbackFailed)
        {
            _onOutput = onOutput;
            _onCallbackFailed = onCallbackFailed;
            _bothEnded = Task.WhenAll(
                ReadAsync(process.StandardOutput, ProcessOutputSource.StandardOutput),
                ReadAsync(process.StandardError, ProcessOutputSource.StandardError));
        }

        /** <summary>The captured standard output.</summary> */
        public string StandardOutput
        {
            get
            {
                lock (_lock)
                {
                    return _standardOutput.ToString();
                }
            }
        }

        /** <summary>The captured standard error.</summary> */
        public string StandardError
        {
            get
            {
                lock (_lock)
                {
                    return _standardError.ToString();
                }
            }
        }

        /**
        * <summary>
        * Waits, after the program has exited, until both outputs have ended or the time is up.
        * </summary>
        * <param name="limit">How long to wait.</param>
        * <param name="cancellationToken">Stops waiting.</param>
        * <returns>True when both outputs ended; false when one is still open.</returns>
        */
        public async Task<bool> WaitForEndAsync(TimeSpan limit, CancellationToken cancellationToken)
        {
            Task first = await Task.WhenAny(_bothEnded, Task.Delay(limit, cancellationToken)).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return first == _bothEnded;
        }

        /**
        * <summary>
        * Ends the run for the reader: output that still arrives (from a process that holds the
        * output open) is neither captured nor reported. Waits for a callback in progress.
        * </summary>
        */
        public void Close()
        {
            lock (_lock)
            {
                _closed = true;
            }
        }

        /**
        * <summary>
        * Rethrows the line callback's exception, with its original stack trace, if it threw.
        * </summary>
        */
        public void ThrowIfCallbackFailed()
        {
            _callbackFailure?.Throw();
        }

        /**
        * <summary>
        * Reads one output to its end.
        * </summary>
        * <param name="reader">The output.</param>
        * <param name="source">Which output it is.</param>
        * <returns>A task that completes at the end of the output.</returns>
        */
        private async Task ReadAsync(StreamReader reader, ProcessOutputSource source)
        {
            char[] buffer = new char[BufferSize];
            StringBuilder line = new();
            try
            {
                int count;
                while ((count = await reader.ReadAsync(buffer.AsMemory(), CancellationToken.None).ConfigureAwait(false)) > 0)
                {
                    if (_onOutput is null)
                    {
                        Capture(buffer.AsSpan(0, count), source);
                    }
                    else
                    {
                        SplitLines(buffer.AsSpan(0, count), line, source);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or ObjectDisposedException)
            {
                // The reader was abandoned after the drain timeout and the process was disposed
                return;
            }

            // The last line may have no line ending
            if (line.Length > 0)
            {
                Report(source, line);
            }
        }

        /**
        * <summary>
        * Appends characters to the captured text, unless the run has ended.
        * </summary>
        * <param name="characters">The characters read.</param>
        * <param name="source">Which output they came from.</param>
        */
        private void Capture(ReadOnlySpan<char> characters, ProcessOutputSource source)
        {
            lock (_lock)
            {
                if (!_closed)
                {
                    (source == ProcessOutputSource.StandardOutput ? _standardOutput : _standardError).Append(characters);
                }
            }
        }

        /**
        * <summary>
        * Adds characters to the current line and reports every completed line.
        * </summary>
        * <param name="characters">The characters read.</param>
        * <param name="line">The line being built.</param>
        * <param name="source">Which output it is.</param>
        */
        private void SplitLines(ReadOnlySpan<char> characters, StringBuilder line, ProcessOutputSource source)
        {
            foreach (char character in characters)
            {
                if (character == '\n')
                {
                    Report(source, line);
                }
                else
                {
                    line.Append(character);
                }
            }
        }

        /**
        * <summary>
        * Reports a completed line, without a trailing carriage return, and starts a new one.
        * Nothing is reported after the run has ended or after the callback has thrown.
        * </summary>
        * <param name="source">Which output it is.</param>
        * <param name="line">The line; cleared afterwards.</param>
        */
        private void Report(ProcessOutputSource source, StringBuilder line)
        {
            if (line.Length > 0 && line[^1] == '\r')
            {
                line.Length--;
            }

            string text = line.ToString();
            line.Clear();
            bool failed = false;
            lock (_lock)
            {
                if (_closed || _callbackFailure is not null)
                {
                    return;
                }

                try
                {
                    _onOutput!(new ProcessOutputLine(source, text));
                }
                catch (Exception exception)
                {
                    _callbackFailure = ExceptionDispatchInfo.Capture(exception);
                    failed = true;
                }
            }

            if (failed)
            {
                _onCallbackFailed();
            }
        }
    }
}
