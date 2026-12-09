/**
* FileSettingsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the file settings: their defaults, the values they accept and refuse,
* and the options they make.
*/

using Termde.Core.Configuration;
using Termde.Core.Files;
using Termde.Sdk.Configuration;
using Termde.Sdk.Text;

namespace Termde.Core.Tests.Files;

/**
* <summary>
* Tests for <see cref="FileSettings"/> and <see cref="TextFileOptions.FromSettings"/>.
* </summary>
*/
public sealed class FileSettingsTests : IDisposable
{
    /** <summary>The settings, with the file settings registered.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The registrations to remove.</summary> */
    private readonly List<IDisposable> _registrations = [];

    /**
    * <summary>
    * Registers the file settings.
    * </summary>
    */
    public FileSettingsTests()
    {
        foreach (SettingDefinition setting in new FileSettings().GetSettings())
        {
            _registrations.Add(_settings.Register(setting));
        }
    }

    /**
    * <summary>
    * The defaults detect the encoding, fall back to Windows-1252, use the system's line
    * ending, count files from 20 MB as large, and apply .editorconfig.
    * </summary>
    */
    [Fact]
    public void DefaultsMakeTheDefaultOptions()
    {
        TextFileOptions options = TextFileOptions.FromSettings(_settings);

        Assert.Equal(new TextFileOptions(), options);
        Assert.Null(options.Encoding);
        Assert.Equal(FileEncoding.Windows1252, options.FallbackEncoding);
        Assert.Equal(OperatingSystem.IsWindows() ? LineEnding.CrLf : LineEnding.Lf, options.LineEnding);
        Assert.Equal(20L * 1024 * 1024, options.LargeFileSize);
        Assert.True(options.UseEditorConfig);
    }

    /**
    * <summary>
    * Values the user sets make the options.
    * </summary>
    */
    [Fact]
    public void SettingsMakeTheOptions()
    {
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object>
        {
            ["files.encoding"] = "utf-8-bom",
            ["files.fallback-encoding"] = "iso-8859-15",
            ["files.line-ending"] = "crlf",
            ["files.large-file-size"] = 5L,
            ["files.editorconfig"] = false,
        });

        TextFileOptions options = TextFileOptions.FromSettings(_settings);

        Assert.Equal(FileEncoding.Utf8Bom, options.Encoding);
        Assert.Equal("ISO-8859-15", options.FallbackEncoding.DisplayName);
        Assert.Equal(LineEnding.CrLf, options.LineEnding);
        Assert.Equal(5L * 1024 * 1024, options.LargeFileSize);
        Assert.False(options.UseEditorConfig);
    }

    /**
    * <summary>
    * Values that are not encodings, fallbacks that lose bytes, unknown line endings, and
    * sizes out of range are refused.
    * </summary>
    * <param name="key">The setting.</param>
    * <param name="value">The value.</param>
    * <param name="problem">What is wrong with it.</param>
    */
    [Theory]
    [InlineData("files.encoding", "klingon", "must be auto or an encoding")]
    [InlineData("files.fallback-encoding", "utf-8", "must be an encoding that gives every byte a character")]
    [InlineData("files.line-ending", "native", "must be auto, lf, crlf, or cr")]
    [InlineData("files.large-file-size", 0L, "must be between 1 and 1024 megabytes")]
    public void BadValuesAreRefused(string key, object value, string problem)
    {
        Assert.True(_settings.TryGetDefinition(key, out SettingDefinition? setting));

        Assert.False(setting.TryConvert(value, out _, out string message));
        Assert.StartsWith(problem, message, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Removes the registrations.
    * </summary>
    */
    public void Dispose()
    {
        _registrations.ForEach(registration => registration.Dispose());
    }
}
