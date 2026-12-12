/**
* RecordingProcessRunner.cs
* Author: Eric Hooks, 2026
* Purpose: A process runner for tests that records each request and answers with a chosen
* result instead of running anything.
*/

using Termde.Core.Platform.Processes;

namespace Termde.Core.Tests.Platform;

/**
* <summary>
* <see cref="IProcessRunner"/> that records requests and returns <see cref="Result"/>.
* </summary>
*/
internal sealed class RecordingProcessRunner : IProcessRunner
{
    /** <summary>The requests received, in order.</summary> */
    public List<ProcessRequest> Requests { get; } = [];

    /** <summary>The result every request gets.</summary> */
    public ProcessResult Result { get; set; } = new(0, string.Empty, string.Empty, TimeSpan.Zero);

    /** <summary>What every request fails with; null to answer with <see cref="Result"/>.</summary> */
    public Exception? Failure { get; set; }

    /** <inheritdoc/> */
    public Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Failure is null ? Task.FromResult(Result) : Task.FromException<ProcessResult>(Failure);
    }

    /** <inheritdoc/> */
    public Task<ProcessResult> StreamAsync(ProcessRequest request, Action<ProcessOutputLine> onOutput, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(Result);
    }
}

/**
* <summary>
* <see cref="IExecutableLocator"/> that knows a fixed set of programs.
* </summary>
* <param name="installed">The names of the installed programs.</param>
*/
internal sealed class FixedExecutableLocator(params string[] installed) : IExecutableLocator
{
    /** <inheritdoc/> */
    public string? Find(string name)
    {
        return installed.Contains(name) ? $"/usr/bin/{name}" : null;
    }
}
