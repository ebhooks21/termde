/**
* Program.cs
* Author: Eric Hooks, 2026
* Purpose: Runs the benchmarks chosen on the command line (BenchmarkDotNet's options, such
* as --filter '*'), with few iterations, which is enough to see whether an operation fits in
* a frame.
*/

using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Diagnosers;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;

namespace Termde.Benchmarks;

/**
* <summary>
* The benchmarks' entry point.
* </summary>
*/
internal static class Program
{
    /**
    * <summary>
    * Runs the benchmarks.
    * </summary>
    * <param name="args">BenchmarkDotNet's command-line options.</param>
    */
    public static void Main(string[] args)
    {
        // Each benchmark runs in a process of its own, with three warmup and three measured iterations
        IConfig config = DefaultConfig.Instance
            .AddJob(Job.ShortRun)
            .AddDiagnoser(MemoryDiagnoser.Default);
        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args, config);
    }
}
