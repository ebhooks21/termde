/**
* ProcessRunnerTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for ProcessRunner against real programs (sh, cat, sleep): output capture
* and streaming, input, environment, working directory, errors, cancellation and timeouts
* that stop the whole process tree, and running without a controlling terminal.
*/

using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Platform.Processes;

namespace Termde.Core.Tests.Platform;

/**
* <summary>
* Tests for <see cref="ProcessRunner"/>. They run POSIX programs, so they are skipped on Windows.
* </summary>
*/
public sealed class ProcessRunnerTests
{
    /** <summary>Generous limit for programs that should finish at once.</summary> */
    private static readonly TimeSpan Quick = TimeSpan.FromSeconds(10);

    /** <summary>The runner under test.</summary> */
    private readonly ProcessRunner _runner = new(new PathExecutableLocator(), NullLogger<ProcessRunner>.Instance);

    /**
    * <summary>
    * Skips the test on Windows, where the POSIX programs are missing (Phase 15).
    * </summary>
    */
    public ProcessRunnerTests()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Runs POSIX programs; Windows support arrives in Phase 15.");
    }

    /**
    * <summary>
    * Both outputs are captured exactly as written, with the exit code.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task CapturesOutputAndExitCode()
    {
        ProcessResult result = await RunShellAsync("printf 'a\\nb\\n'; printf 'err' >&2; exit 3");

        Assert.Equal(3, result.ExitCode);
        Assert.False(result.Succeeded);
        Assert.Equal("a\nb\n", result.StandardOutput);
        Assert.Equal("err", result.StandardError);
    }

    /**
    * <summary>
    * A program that runs on is written to and read from, its standard error comes in lines,
    * and it ends by itself when its input does.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task AProgramIsTalkedTo()
    {
        TaskCompletionSource<string> error = new();
        ProcessRequest request = new() { FileName = "sh", Arguments = ["-c", "echo ready >&2; cat; exit 4"], WorkingDirectory = "/" };
        await using IRunningProcess process = _runner.Start(request, error.SetResult);
        byte[] answer = new byte[3];
        await process.Input.WriteAsync("abc"u8.ToArray(), TestContext.Current.CancellationToken);
        await process.Input.FlushAsync(TestContext.Current.CancellationToken);
        await process.Output.ReadExactlyAsync(answer, TestContext.Current.CancellationToken);

        Assert.Equal("abc"u8.ToArray(), answer);
        Assert.Equal("ready", await error.Task.WaitAsync(Quick, TestContext.Current.CancellationToken));
        Assert.False(process.Exited.IsCompleted);

        process.Input.Close();
        Assert.Equal(4, await process.Exited.WaitAsync(Quick, TestContext.Current.CancellationToken));
    }

    /**
    * <summary>
    * Disposing of a program stops it, with what it started; one that cannot start says so.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task ADisposedProgramIsStopped()
    {
        IRunningProcess process = _runner.Start(new ProcessRequest { FileName = "sh", Arguments = ["-c", "sleep 60 & echo $!; wait"] }, _ => { });
        using StreamReader reader = new(process.Output);
        int child = int.Parse((await reader.ReadLineAsync(TestContext.Current.CancellationToken))!, CultureInfo.InvariantCulture);

        await process.DisposeAsync();

        Assert.True(process.Exited.IsCompleted);

        // The child is killed with it, but may be gone some milliseconds after it
        long stopped = Stopwatch.GetTimestamp();
        while (IsRunning(child))
        {
            Assert.True(Stopwatch.GetElapsedTime(stopped) < Quick, "What the program started still runs.");
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }

        Assert.Throws<FileNotFoundException>(() => _runner.Start(new ProcessRequest { FileName = "termde-no-such-program" }, _ => { }));
        Assert.Throws<DirectoryNotFoundException>(() => _runner.Start(new ProcessRequest { FileName = "sh", WorkingDirectory = "/no/such/folder" }, _ => { }));
    }

    /**
    * <summary>
    * Standard input receives the given text, and a megabyte passes through cat without a
    * deadlock between writing input and reading output.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task PassesLargeInputWithoutDeadlock()
    {
        string input = string.Concat(Enumerable.Range(0, 100_000).Select(number => $"line {number}\n"));

        ProcessResult result = await _runner.RunAsync(new ProcessRequest { FileName = "cat", StandardInput = input, Timeout = Quick }, TestContext.Current.CancellationToken);

        Assert.Equal(input, result.StandardOutput);
    }

    /**
    * <summary>
    * Without input, standard input is closed, so a program that asks a question gets end of
    * input instead of waiting forever.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task StandardInputIsClosedWithoutInput()
    {
        ProcessResult result = await RunShellAsync("read answer; echo \"got:$answer\"");

        Assert.Equal("got:\n", result.StandardOutput);
    }

    /**
    * <summary>
    * Streaming reports each line without its line ending, including a last line without one,
    * and tells the two outputs apart.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task StreamsLines()
    {
        List<ProcessOutputLine> lines = [];
        ProcessRequest request = new UnixShell().CreateCommand("echo one; echo two >&2; printf 'three\\r\\nfour'") with { Timeout = Quick };

        ProcessResult result = await _runner.StreamAsync(request, lines.Add, TestContext.Current.CancellationToken);

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.StandardOutput);
        Assert.Equal(
            ["one", "three", "four"],
            lines.Where(line => line.Source == ProcessOutputSource.StandardOutput).Select(line => line.Text));
        Assert.Equal([new ProcessOutputLine(ProcessOutputSource.StandardError, "two")], lines.Where(line => line.Source == ProcessOutputSource.StandardError));
    }

    /**
    * <summary>
    * Environment changes are applied: a value sets a variable, null removes one.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task AppliesEnvironmentChanges()
    {
        ProcessRequest request = new UnixShell().CreateCommand("echo \"$TERMDE_TEST_VALUE:${HOME-unset}\"") with
        {
            Environment = new Dictionary<string, string?> { ["TERMDE_TEST_VALUE"] = "set", ["HOME"] = null },
            Timeout = Quick,
        };

        ProcessResult result = await _runner.RunAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal("set:unset\n", result.StandardOutput);
    }

    /**
    * <summary>
    * The program runs in the requested working directory.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task RunsInTheWorkingDirectory()
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("termde-process-");
        try
        {
            ProcessRequest request = new UnixShell().CreateCommand("pwd -P", directory.FullName) with { Timeout = Quick };

            ProcessResult result = await _runner.RunAsync(request, TestContext.Current.CancellationToken);

            Assert.Equal(directory.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? directory.FullName, result.StandardOutput.TrimEnd('\n'));
        }
        finally
        {
            directory.Delete();
        }
    }

    /**
    * <summary>
    * A missing program or working directory is reported clearly before anything runs.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task ReportsMissingProgramAndDirectory()
    {
        CancellationToken cancellation = TestContext.Current.CancellationToken;

        FileNotFoundException missing = await Assert.ThrowsAsync<FileNotFoundException>(
            () => _runner.RunAsync(new ProcessRequest { FileName = "termde-no-such-program" }, cancellation));
        Assert.Equal("termde-no-such-program", missing.FileName);

        await Assert.ThrowsAsync<DirectoryNotFoundException>(
            () => _runner.RunAsync(new ProcessRequest { FileName = "sh", WorkingDirectory = "/termde/no/such/directory" }, cancellation));
    }

    /**
    * <summary>
    * A token that is already canceled stops the call before the program starts.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task CanceledTokenRunsNothing()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _runner.RunAsync(new ProcessRequest { FileName = "sh" }, new CancellationToken(canceled: true)));
    }

    /**
    * <summary>
    * Canceling stops the program and the processes it started (here a background sleep).
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task CancelStopsTheWholeProcessTree()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Checks processes through /proc.");
        using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        TaskCompletionSource<int> childStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ProcessRequest request = new UnixShell().CreateCommand("sleep 30 & echo $!; wait");

        Task<ProcessResult> run = _runner.StreamAsync(
            request,
            line => childStarted.TrySetResult(int.Parse(line.Text, CultureInfo.InvariantCulture)),
            cancel.Token);
        int sleepId = await childStarted.Task.WaitAsync(Quick, TestContext.Current.CancellationToken);
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(Quick, TestContext.Current.CancellationToken));
        Assert.True(await HasEndedAsync(sleepId), $"The background sleep (process {sleepId}) is still running.");
    }

    /**
    * <summary>
    * No line is reported after a canceled run has ended, even though the program was
    * printing without pause until it was stopped.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task NoLinesAfterCancellation()
    {
        using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        int lines = 0;
        ProcessRequest request = new UnixShell().CreateCommand("while :; do echo line; done");

        Task<ProcessResult> run = _runner.StreamAsync(
            request,
            _ =>
            {
                if (Interlocked.Increment(ref lines) == 100)
                {
                    cancel.Cancel();
                }
            },
            cancel.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(Quick, TestContext.Current.CancellationToken));
        int afterRun = Volatile.Read(ref lines);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Equal(afterRun, Volatile.Read(ref lines));
    }

    /**
    * <summary>
    * A line callback that throws stops the program (which would otherwise block on its full
    * output pipe) and its exception comes out of the call.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task FailingCallbackStopsTheProgram()
    {
        ProcessRequest request = new UnixShell().CreateCommand("while :; do echo line; done");

        Task<ProcessResult> run = _runner.StreamAsync(request, _ => throw new InvalidOperationException("callback failed"), TestContext.Current.CancellationToken);

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => run.WaitAsync(Quick, TestContext.Current.CancellationToken));
        Assert.Equal("callback failed", exception.Message);
    }

    /**
    * <summary>
    * A program that runs past its timeout is stopped and reported with a TimeoutException.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task TimeoutStopsTheProgram()
    {
        ProcessRequest request = new() { FileName = "sleep", Arguments = ["30"], Timeout = TimeSpan.FromMilliseconds(200) };

        Task<ProcessResult> run = _runner.RunAsync(request, TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<TimeoutException>(() => run.WaitAsync(Quick, TestContext.Current.CancellationToken));
    }

    /**
    * <summary>
    * A background process that keeps the output open does not hold up the result: capturing
    * waits only <see cref="ProcessRunner.OutputDrainTimeout"/> after the exit, and discarding
    * does not wait at all.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task BackgroundProcessHoldingOutputDoesNotBlock()
    {
        ProcessRequest request = new UnixShell().CreateCommand("echo started; sleep 5 & exit 0") with { Timeout = Quick };

        ProcessResult captured = await _runner.RunAsync(request, TestContext.Current.CancellationToken);
        ProcessResult discarded = await _runner.RunAsync(request with { DiscardOutput = true }, TestContext.Current.CancellationToken);

        Assert.Equal("started\n", captured.StandardOutput);
        Assert.True(captured.Duration < TimeSpan.FromSeconds(4), $"Capturing took {captured.Duration}.");
        Assert.Empty(discarded.StandardOutput);
        Assert.True(discarded.Duration < ProcessRunner.OutputDrainTimeout, $"Discarding took {discarded.Duration}.");
    }

    /**
    * <summary>
    * On Linux the program runs in a session of its own (through setsid), so it has no
    * controlling terminal and cannot open termde's terminal.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task ProgramHasItsOwnSession()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "setsid and /proc are Linux features.");
        Assert.SkipWhen(new PathExecutableLocator().Find("setsid") is null, "setsid is not installed.");

        ProcessResult result = await RunShellAsync("echo $$; cat /proc/$$/stat");

        string[] lines = result.StandardOutput.Split('\n');
        int shellId = int.Parse(lines[0], CultureInfo.InvariantCulture);
        Assert.Equal(shellId, SessionId(lines[1]));
        Assert.NotEqual(SessionId(File.ReadAllText("/proc/self/stat")), SessionId(lines[1]));
    }

    /**
    * <summary>
    * Runs a command line through /bin/sh and captures the result.
    * </summary>
    * <param name="commandLine">The command line.</param>
    * <returns>The result.</returns>
    */
    private Task<ProcessResult> RunShellAsync(string commandLine)
    {
        return _runner.RunAsync(new UnixShell().CreateCommand(commandLine) with { Timeout = Quick }, TestContext.Current.CancellationToken);
    }

    /**
    * <summary>
    * Reads the session id from a /proc/PID/stat line: the fourth field after the command
    * name, which is in parentheses and may contain spaces.
    * </summary>
    * <param name="stat">The stat line.</param>
    * <returns>The session id.</returns>
    */
    private static int SessionId(string stat)
    {
        string[] fields = stat[(stat.LastIndexOf(')') + 2)..].Split(' ');
        return int.Parse(fields[3], CultureInfo.InvariantCulture);
    }

    /**
    * <summary>
    * Waits up to two seconds for a process to be gone (or a zombie waiting to be reaped).
    * </summary>
    * <param name="processId">The process id.</param>
    * <returns>True when it ended.</returns>
    */
    private static async Task<bool> HasEndedAsync(int processId)
    {
        for (int attempt = 0; attempt < 40; attempt++)
        {
            string statFile = $"/proc/{processId}/stat";
            if (!File.Exists(statFile))
            {
                return true;
            }

            try
            {
                string stat = await File.ReadAllTextAsync(statFile, TestContext.Current.CancellationToken);
                if (stat[(stat.LastIndexOf(')') + 2)..].StartsWith('Z'))
                {
                    return true;
                }
            }
            catch (IOException)
            {
                return true;
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        return false;
    }

    /**
    * <summary>
    * Whether a process runs, which one that has ended and waits for its parent does not.
    * </summary>
    * <param name="id">The process.</param>
    * <returns>True while it runs.</returns>
    */
    private static bool IsRunning(int id)
    {
        try
        {
            return !File.ReadAllText($"/proc/{id}/stat").Contains(" Z ", StringComparison.Ordinal);
        }
        catch (IOException)
        {
            // It is gone, perhaps while it was read
            return false;
        }
    }
}
