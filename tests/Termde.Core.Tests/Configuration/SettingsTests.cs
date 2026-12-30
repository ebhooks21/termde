/**
* SettingsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for setting definitions, the settings store and its layers, values for file
* types, the editor loop, and locating the configuration files.
*/

using Termde.Core.Configuration;
using Termde.Core.Threading;
using Termde.Sdk.Configuration;
using Termde.Sdk.FileTypes;

namespace Termde.Core.Tests.Configuration;

/**
* <summary>
* Tests for <see cref="Setting{T}"/>, <see cref="Settings"/>, <see cref="EditorLoop"/>, and
* <see cref="ConfigurationFiles"/>.
* </summary>
*/
public sealed class SettingsTests
{
    /** <summary>A whole-number setting with a range.</summary> */
    private static readonly Setting<long> Size = new("test.size", 4, "A size.", value => value is >= 1 and <= 16 ? null : "must be between 1 and 16");

    /** <summary>A boolean setting.</summary> */
    private static readonly Setting<bool> Flag = new("test.flag", false, "A flag.");

    /** <summary>A text setting.</summary> */
    private static readonly Setting<string> Name = new("test.other-section.name", "none", "A name.");

    /** <summary>A test setting that can differ by file type, at most 16.</summary> */
    private static readonly Setting<long> Indent = new("test.indent", 2, "An indentation.", value => value is >= 1 and <= 16 ? null : "must be between 1 and 16")
    {
        PerFileType = true,
    };

    /** <summary>The store under test.</summary> */
    private readonly Settings _settings = new();

    /**
    * <summary>
    * Setting keys are a section and a name of lowercase words joined by hyphens.
    * </summary>
    * <param name="key">The key.</param>
    * <param name="valid">Whether it is valid.</param>
    */
    [Theory]
    [InlineData("keys.sequence-timeout", true)]
    [InlineData("editor.tab-size", true)]
    [InlineData("editor.line-numbers.relative", true)]
    [InlineData("vcs.git2", true)]
    [InlineData("keys", false)]
    [InlineData("Keys.timeout", false)]
    [InlineData("keys.sequenceTimeout", false)]
    [InlineData("keys.sequence_timeout", false)]
    [InlineData("keys.-timeout", false)]
    [InlineData("keys.timeout-", false)]
    [InlineData("keys..timeout", false)]
    [InlineData("keys.2fast", false)]
    [InlineData("", false)]
    public void KnowsTheFormOfKeys(string key, bool valid)
    {
        Assert.Equal(valid, SettingDefinition.IsValidKey(key));
        if (!valid)
        {
            Assert.Throws<ArgumentException>(() => new Setting<long>(key, 1, "A setting."));
        }
    }

    /**
    * <summary>
    * Definitions refuse unsupported types, a blank description, and a default their own
    * check rejects.
    * </summary>
    */
    [Fact]
    public void RefusesInvalidDefinitions()
    {
        Assert.Throws<ArgumentException>(() => new Setting<double>("test.ratio", 1.5, "A ratio."));
        Assert.Throws<ArgumentException>(() => new Setting<long>("test.size", 4, " "));
        ArgumentException rejected = Assert.Throws<ArgumentException>(() => new Setting<long>("test.size", 0, "A size.", value => value > 0 ? null : "must be positive"));
        Assert.StartsWith("The default value of the setting 'test.size' is not accepted: it must be positive.", rejected.Message, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Values of the right type pass the setting's check; others say what is expected.
    * </summary>
    */
    [Fact]
    public void ConvertsAndChecksValues()
    {
        Assert.True(Size.TryConvert(8L, out object converted, out _));
        Assert.Equal(8L, converted);
        Assert.False(Size.TryConvert(20L, out _, out string range));
        Assert.Equal("must be between 1 and 16", range);
        Assert.False(Size.TryConvert("8", out _, out string type));
        Assert.Equal("must be a whole number", type);
        Assert.False(Flag.TryConvert(1L, out _, out string flag));
        Assert.Equal("must be true or false", flag);
        Assert.False(Name.TryConvert(true, out _, out string name));
        Assert.Equal("must be text in quotes", name);
        Assert.Equal(4L, Size.DefaultValue);
    }

    /**
    * <summary>
    * A setting with a fixed set of values allows only those, names them when it refuses
    * another, and lists them in order; one without has none to list. The set must be given,
    * without a value twice, and hold the default.
    * </summary>
    */
    [Fact]
    public void ASettingWithAFixedSetOfValuesAllowsOnlyThose()
    {
        Setting<string> mode = new("test.mode", "b", "A mode.", ["a", "b", "c"]);
        Assert.Equal(["a", "b", "c"], mode.AllowedValues);
        Assert.Equal(["a", "b", "c"], mode.Values);
        Assert.True(mode.TryConvert("c", out object converted, out _));
        Assert.Equal("c", converted);
        Assert.False(mode.TryConvert("d", out _, out string problem));
        Assert.Equal("must be a, b, or c", problem);
        Assert.False(mode.TryConvert(1L, out _, out string type));
        Assert.Equal("must be text in quotes", type);

        Assert.False(new Setting<string>("test.pair", "a", "A pair.", ["a", "b"]).TryConvert("c", out _, out string pair));
        Assert.Equal("must be a or b", pair);
        Assert.False(new Setting<string>("test.one", "a", "One.", ["a"]).TryConvert("b", out _, out string one));
        Assert.Equal("must be a", one);
        Assert.False(new Setting<long>("test.width", 4, "A width.", [2, 4, 8]).TryConvert(3L, out _, out string width));
        Assert.Equal("must be 2, 4, or 8", width);
        Assert.Empty(Size.AllowedValues);
        Assert.Empty(Flag.AllowedValues);

        ArgumentException outside = Assert.Throws<ArgumentException>(() => new Setting<string>("test.mode", "z", "A mode.", ["a", "b"]));
        Assert.StartsWith("The default value of the setting 'test.mode' is not accepted: it must be a or b.", outside.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => new Setting<string>("test.mode", "a", "A mode.", Array.Empty<string>()));
        Assert.Throws<ArgumentException>(() => new Setting<string>("test.mode", "a", "A mode.", ["a", "a"]));
    }

    /**
    * <summary>
    * Registered settings are listed by key, found by key, refused twice, and removed when
    * their registration is disposed.
    * </summary>
    */
    [Fact]
    public void RegistersSettings()
    {
        IDisposable flag = _settings.Register(Flag);
        _settings.Register(Size);
        _settings.Register(Name);

        Assert.Equal(["test.flag", "test.other-section.name", "test.size"], _settings.Definitions.Select(setting => setting.Key));
        Assert.True(_settings.TryGetDefinition("test.size", out SettingDefinition? found));
        Assert.Same(Size, found);
        Assert.Throws<InvalidOperationException>(() => _settings.Register(new Setting<bool>("test.flag", true, "Another flag.")));

        flag.Dispose();
        flag.Dispose();
        Assert.False(_settings.TryGetDefinition("test.flag", out _));
    }

    /**
    * <summary>
    * The workspace's value wins over the user's, which wins over the default; a setting
    * does not have to be registered to be read.
    * </summary>
    */
    [Fact]
    public void HigherLayersWin()
    {
        Assert.Equal(4L, _settings.GetValue(Size));
        Assert.Equal(ConfigurationLayer.Default, _settings.GetLayer(Size));

        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { ["test.size"] = 8L, ["test.flag"] = true });
        Assert.Equal(8L, _settings.GetValue(Size));
        Assert.Equal(ConfigurationLayer.User, _settings.GetLayer(Size));

        _settings.SetLayer(ConfigurationLayer.Workspace, new Dictionary<string, object> { ["test.size"] = 2L });
        Assert.Equal(2L, _settings.GetValue(Size));
        Assert.Equal(ConfigurationLayer.Workspace, _settings.GetLayer(Size));
        Assert.True(_settings.GetValue(Flag));
        Assert.Equal("none", _settings.GetValue(Name));
    }

    /**
    * <summary>
    * Setting a layer tells which values in effect changed, not which values the layer
    * changed: a user value under a workspace value changes nothing.
    * </summary>
    */
    [Fact]
    public void SettingALayerTellsWhatChanged()
    {
        Assert.Equal(["test.flag", "test.size"], _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { ["test.size"] = 8L, ["test.flag"] = true }));
        Assert.Equal(["test.size"], _settings.SetLayer(ConfigurationLayer.Workspace, new Dictionary<string, object> { ["test.size"] = 2L }));
        Assert.Equal(["test.flag"], _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { ["test.size"] = 12L }));
        Assert.Empty(_settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { ["test.size"] = 12L }));
        Assert.Equal(["test.size"], _settings.SetLayer(ConfigurationLayer.Workspace, new Dictionary<string, object>()));
        Assert.Equal(12L, _settings.GetValue(Size));
        Assert.Throws<ArgumentException>(() => _settings.SetLayer(ConfigurationLayer.Default, new Dictionary<string, object>()));
    }

    /**
    * <summary>
    * For a setting that can differ by file type, the workspace's value for the type wins,
    * then the user's, then the type's own (when it is valid), then the values for every file;
    * other file types, other settings, and the value for every file are not affected.
    * </summary>
    */
    [Fact]
    public void ValuesForAFileTypeWinForItsFiles()
    {
        FileTypeDefinition makefile = new() { Id = "makefile", Name = "Makefile", Settings = new Dictionary<string, object> { ["test.indent"] = 8L, ["test.size"] = 3L } };
        FileTypeDefinition python = new() { Id = "python", Name = "Python", Settings = new Dictionary<string, object> { ["test.indent"] = 99L } };
        Assert.Equal(8L, _settings.GetValue(Indent, makefile));
        Assert.Equal(2L, _settings.GetValue(Indent, python));
        Assert.Equal(4L, _settings.GetValue(Size, makefile));

        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { ["test.indent"] = 6L }, ForType("makefile", 5L));
        Assert.Equal(5L, _settings.GetValue(Indent, makefile));
        Assert.Equal(6L, _settings.GetValue(Indent, python));
        Assert.Equal(6L, _settings.GetValue(Indent));
        Assert.Equal(6L, _settings.GetValue(Indent, null));

        _settings.SetLayer(ConfigurationLayer.Workspace, new Dictionary<string, object> { ["test.indent"] = 7L }, ForType("python", 3L));
        Assert.Equal(5L, _settings.GetValue(Indent, makefile));
        Assert.Equal(3L, _settings.GetValue(Indent, python));
        Assert.Equal(7L, _settings.GetValue(Indent));

        _settings.SetLayer(ConfigurationLayer.Workspace, new Dictionary<string, object>(), ForType("makefile", 1L));
        Assert.Equal(1L, _settings.GetValue(Indent, makefile));
        Assert.Equal(ConfigurationLayer.User, _settings.GetLayer(Indent));
    }

    /**
    * <summary>
    * Setting a layer's values for file types tells which settings changed for some file
    * type's files, by the setting's key.
    * </summary>
    */
    [Fact]
    public void SettingValuesForFileTypesTellsWhatChanged()
    {
        Assert.Equal(["test.indent"], _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object>(), ForType("makefile", 5L)));
        Assert.Empty(_settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object>(), ForType("makefile", 5L)));
        Assert.Equal(["test.indent"], _settings.SetLayer(ConfigurationLayer.Workspace, new Dictionary<string, object>(), ForType("makefile", 6L)));
        Assert.Empty(_settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object>(), ForType("makefile", 2L)));
        Assert.Equal(["test.indent"], _settings.SetLayer(ConfigurationLayer.Workspace, new Dictionary<string, object>(), new Dictionary<string, IReadOnlyDictionary<string, object>>()));
    }

    /**
    * <summary>
    * Values for one file type, as a layer's values for file types.
    * </summary>
    * <param name="fileType">The file type's id.</param>
    * <param name="indent">Its value of test.indent.</param>
    * <returns>The values.</returns>
    */
    private static Dictionary<string, IReadOnlyDictionary<string, object>> ForType(string fileType, long indent)
    {
        return new Dictionary<string, IReadOnlyDictionary<string, object>> { [fileType] = new Dictionary<string, object> { ["test.indent"] = indent } };
    }

    /**
    * <summary>
    * Work posted before the loop starts waits for it and then runs in order; work posted
    * while it runs goes straight to its context; work posted after it ended is dropped.
    * </summary>
    */
    [Fact]
    public void TheEditorLoopRunsWorkOnItsContext()
    {
        EditorLoop loop = new();
        RecordingContext context = new();
        List<string> ran = [];

        loop.Post(() => ran.Add("first"));
        loop.Post(() => ran.Add("second"));
        Assert.Empty(ran);

        loop.Attach(context);
        loop.Post(() => ran.Add("third"));
        Assert.Equal(3, context.Posted.Count);
        context.RunAll();
        Assert.Equal(["first", "second", "third"], ran);

        loop.Detach();
        loop.Post(() => ran.Add("dropped"));
        Assert.Empty(context.Posted);
        Assert.Equal(3, ran.Count);
    }

    /**
    * <summary>
    * The user's file is the one given with --config or config.toml in the configuration
    * folder; the workspace's is .termde/settings.toml in the folder opened, whose files are
    * named from it. A file named opens the current folder when it is in it, as nothing named
    * does, so termde started in a workspace's root with a file of it opens the workspace;
    * elsewhere it opens the file's own folder.
    * </summary>
    */
    [Fact]
    public void LocatesTheConfigurationFiles()
    {
        string root = Directory.CreateTempSubdirectory("termde-files-").FullName;
        try
        {
            string project = Directory.CreateDirectory(Path.Combine(root, "project")).FullName;
            string file = Path.Combine(project, "notes.txt");
            File.WriteAllText(file, "x");

            ConfigurationFiles plain = ConfigurationFiles.Locate(null, "/home/ada/.config/termde", null, project, "/home/ada");
            Assert.Equal("/home/ada/.config/termde/config.toml", plain.UserFile);
            Assert.Equal(Path.Combine(project, ".termde", "settings.toml"), plain.WorkspaceFile);
            Assert.Equal("~/.config/termde/config.toml", plain.Display(plain.UserFile));
            Assert.Equal("/home/adam/x.toml", plain.Display("/home/adam/x.toml"));
            Assert.Equal(project, plain.WorkspaceFolder);
            Assert.Equal(Path.Combine("src", "a.cs"), plain.DisplayInWorkspace(Path.Combine(project, "src", "a.cs")));
            Assert.Equal(Path.Combine(root, "other.cs"), plain.DisplayInWorkspace(Path.Combine(root, "other.cs")));
            Assert.Equal(project + "2/a.cs", plain.DisplayInWorkspace(project + "2/a.cs"));
            Assert.Equal("~/notes.txt", plain.DisplayInWorkspace("/home/ada/notes.txt"));

            // Typed, "~" and "~/a.cs" would be in the home folder
            Assert.Equal(Path.Combine(".", "~", "a.cs"), plain.DisplayInWorkspace(Path.Combine(project, "~", "a.cs")));

            Assert.Equal(Path.Combine(project, "my.toml"), ConfigurationFiles.Locate("my.toml", "/c", null, project, "/h").UserFile);
            Assert.Equal(Path.Combine(project, ".termde", "settings.toml"), ConfigurationFiles.Locate(null, "/c", "project", root, "/h").WorkspaceFile);
            Assert.Equal(root, ConfigurationFiles.Locate(null, "/c", file, root, "/h").WorkspaceFolder);
            Assert.Equal(root, ConfigurationFiles.Locate(null, "/c", Path.Combine("project", "new.cs"), root, "/h").WorkspaceFolder);
            Assert.Equal(project, ConfigurationFiles.Locate(null, "/c", "notes.txt", project, "/h").WorkspaceFolder);
            Assert.Equal(project, ConfigurationFiles.Locate(null, "/c", file, Path.Combine(root, "elsewhere"), "/h").WorkspaceFolder);
            Assert.Equal(root, ConfigurationFiles.Locate(null, "/c", "/no/such/folder/file", root, "/h").WorkspaceFolder);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /**
    * <summary>
    * A synchronization context that keeps posted work until the test runs it.
    * </summary>
    */
    private sealed class RecordingContext : SynchronizationContext
    {
        /** <summary>The work posted, in order.</summary> */
        public List<(SendOrPostCallback Work, object? State)> Posted { get; } = [];

        /** <inheritdoc/> */
        public override void Post(SendOrPostCallback d, object? state)
        {
            Posted.Add((d, state));
        }

        /**
        * <summary>
        * Runs and forgets the work posted.
        * </summary>
        */
        public void RunAll()
        {
            foreach ((SendOrPostCallback work, object? state) in Posted)
            {
                work(state);
            }

            Posted.Clear();
        }
    }
}
