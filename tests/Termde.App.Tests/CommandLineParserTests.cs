/**
* CommandLineParserTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for CommandLineParser: every option, both value forms, the path, and the
* error messages for invalid command lines.
*/

using Microsoft.Extensions.Logging;
using Termde.App.CommandLine;

namespace Termde.App.Tests;

/**
* <summary>
* Tests for <see cref="CommandLineParser"/>.
* </summary>
*/
public sealed class CommandLineParserTests
{
    /**
    * <summary>
    * No arguments: open the current folder with the default settings.
    * </summary>
    */
    [Fact]
    public void NoArgumentsGiveTheDefaults()
    {
        CommandLineOptions options = ParseOk();

        Assert.Equal(new CommandLineOptions(), options);
        Assert.Null(options.Path);
        Assert.Null(options.ConfigFile);
        Assert.Equal(LogLevel.Information, options.LogLevel);
    }

    /**
    * <summary>
    * An argument that is not an option is a path, wherever it appears.
    * </summary>
    * <param name="args">The arguments.</param>
    */
    [Theory]
    [InlineData("src/Program.cs")]
    [InlineData("--log-level", "debug", "src/Program.cs")]
    [InlineData("src/Program.cs", "--log-level", "debug")]
    public void PathIsTakenFromAnyPosition(params string[] args)
    {
        Assert.Equal("src/Program.cs", ParseOk(args).Path);
    }

    /**
    * <summary>
    * A lone "-" is a path, not an option.
    * </summary>
    */
    [Fact]
    public void LoneDashIsAPath()
    {
        Assert.Equal("-", ParseOk("-").Path);
    }

    /**
    * <summary>
    * After "--", an argument starting with "-" is the path.
    * </summary>
    */
    [Fact]
    public void DoubleDashEndsTheOptions()
    {
        Assert.Equal("--weird-name", ParseOk("--", "--weird-name").Path);
    }

    /**
    * <summary>
    * Every argument that is not an option is a path, in order, and the first names the
    * workspace.
    * </summary>
    */
    [Fact]
    public void SeveralPathsAreKept()
    {
        CommandLineOptions options = ParseOk("a.txt", "--log-level", "debug", "b.txt", "--", "-c");

        Assert.Equal(["a.txt", "b.txt", "-c"], options.Paths);
        Assert.Equal("a.txt", options.Path);
    }

    /**
    * <summary>
    * --config takes its value as the next argument or after an equals sign.
    * </summary>
    * <param name="args">The arguments.</param>
    */
    [Theory]
    [InlineData("--config", "my.toml")]
    [InlineData("--config=my.toml")]
    public void ConfigTakesAFile(params string[] args)
    {
        Assert.Equal("my.toml", ParseOk(args).ConfigFile);
    }

    /**
    * <summary>
    * --log-level accepts every level name and the short forms, in any case.
    * </summary>
    * <param name="name">The name given.</param>
    * <param name="expected">The level it means.</param>
    */
    [Theory]
    [InlineData("trace", LogLevel.Trace)]
    [InlineData("debug", LogLevel.Debug)]
    [InlineData("information", LogLevel.Information)]
    [InlineData("info", LogLevel.Information)]
    [InlineData("warning", LogLevel.Warning)]
    [InlineData("WARN", LogLevel.Warning)]
    [InlineData("error", LogLevel.Error)]
    [InlineData("Critical", LogLevel.Critical)]
    [InlineData("none", LogLevel.None)]
    public void LogLevelAcceptsEveryLevel(string name, LogLevel expected)
    {
        Assert.Equal(expected, ParseOk("--log-level", name).LogLevel);
        Assert.Equal(expected, ParseOk($"--log-level={name}").LogLevel);
    }

    /**
    * <summary>
    * When an option is given twice, the last one wins.
    * </summary>
    */
    [Fact]
    public void LastOptionWins()
    {
        Assert.Equal(LogLevel.Error, ParseOk("--log-level", "debug", "--log-level", "error").LogLevel);
    }

    /**
    * <summary>
    * --help, -h, --version, --list-keys, and --check-config set their flags.
    * </summary>
    */
    [Fact]
    public void FlagsAreRecognized()
    {
        Assert.True(ParseOk("--help").ShowHelp);
        Assert.True(ParseOk("-h").ShowHelp);
        Assert.True(ParseOk("--version").ShowVersion);
        Assert.False(ParseOk("--version").ShowHelp);
        Assert.True(ParseOk("--list-keys").ListKeys);
        Assert.False(ParseOk("--list-keys").ShowHelp);
        Assert.False(ParseOk().ListKeys);
        Assert.True(ParseOk("--check-config").CheckConfig);
        Assert.False(ParseOk("--check-config").ListKeys);
        Assert.False(ParseOk().CheckConfig);
    }

    /** <summary>A question of git's is taken whole, whatever it has in it.</summary> */
    [Fact]
    public void AQuestionIsTakenWhole()
    {
        Assert.Equal("Password for 'https://a@b?c=d': ", ParseOk("--askpass=Password for 'https://a@b?c=d': ").Askpass);
        Assert.Equal("--help me", ParseOk("--askpass=--help me").Askpass);
        Assert.Equal(string.Empty, ParseOk("--askpass=").Askpass);
        Assert.Null(ParseOk().Askpass);
    }

    /**
    * <summary>
    * Invalid command lines fail with a message that names the problem.
    * </summary>
    * <param name="expectedError">Text the message must contain.</param>
    * <param name="args">The arguments.</param>
    */
    [Theory]
    [InlineData("unknown option '--bogus'", "--bogus")]
    [InlineData("unknown option '-x'", "-x")]
    [InlineData("--config needs a file name", "--config")]
    [InlineData("--config needs a file name", "--config=")]
    [InlineData("--log-level needs a level", "--log-level")]
    [InlineData("unknown log level 'loud'", "--log-level", "loud")]
    [InlineData("--version does not take a value", "--version=yes")]
    [InlineData("--help does not take a value", "--help=1")]
    [InlineData("--list-keys does not take a value", "--list-keys=all")]
    [InlineData("--check-config does not take a value", "--check-config=yes")]
    public void InvalidCommandLinesFail(string expectedError, params string[] args)
    {
        CommandLineParseResult result = CommandLineParser.Parse(args);

        Assert.False(result.Succeeded);
        Assert.Contains(expectedError, result.Error, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * The usage text documents every option the parser accepts.
    * </summary>
    * <param name="option">An option.</param>
    */
    [Theory]
    [InlineData("--config")]
    [InlineData("--log-level")]
    [InlineData("--version")]
    [InlineData("--list-keys")]
    [InlineData("--check-config")]
    [InlineData("--help")]
    [InlineData("-h")]
    public void UsageMentionsEveryOption(string option)
    {
        Assert.Contains(option, CommandLineParser.Usage, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Parses arguments that must be valid.
    * </summary>
    * <param name="args">The arguments.</param>
    * <returns>The options.</returns>
    */
    private static CommandLineOptions ParseOk(params string[] args)
    {
        CommandLineParseResult result = CommandLineParser.Parse(args);
        Assert.True(result.Succeeded, result.Error);
        return result.Options;
    }
}
