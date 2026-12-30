/**
* FileTypeRegistryTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for detecting file types in the plan's order (associations, file name,
* extension, #! line, modeline, first line, plain text), associations of the user and the
* workspace, registering and removing file types, and the built-in file types.
*/

using Termde.Core.Editors;
using Termde.Core.Files;
using Termde.Core.FileTypes;
using Termde.Sdk.Configuration;
using Termde.Sdk.FileTypes;

namespace Termde.Core.Tests.FileTypes;

/**
* <summary>
* Tests for <see cref="FileTypeRegistry"/> and <see cref="BuiltInFileTypes"/>.
* </summary>
*/
public sealed class FileTypeRegistryTests
{
    /** <summary>The registry of the built-in file types.</summary> */
    private readonly FileTypeRegistry _registry = FileTypeRegistry.BuiltIn;

    /**
    * <summary>
    * Each rule finds its files, in the order of the rules: the whole name (ignoring case), a
    * name pattern, the extension (the longest, ignoring case), the #! line (with env, and
    * without the version), a modeline (Vim's or Emacs's), the first line, then plain text.
    * </summary>
    * <param name="path">The file's path; null for an untitled buffer.</param>
    * <param name="firstLine">Its first line; null for an empty file.</param>
    * <param name="id">The file type expected.</param>
    * <param name="source">What should decide it.</param>
    */
    [Theory]
    [InlineData("/p/Makefile", null, "makefile", FileTypeSource.FileName)]
    [InlineData("/p/makefile", null, "makefile", FileTypeSource.FileName)]
    [InlineData("/p/CMakeLists.txt", null, "cmake", FileTypeSource.FileName)]
    [InlineData("/p/Dockerfile.dev", null, "dockerfile", FileTypeSource.FileName)]
    [InlineData("/p/tsconfig.base.json", null, "jsonc", FileTypeSource.FileName)]
    [InlineData("/p/src/a.cs", null, "csharp", FileTypeSource.Extension)]
    [InlineData("/p/README.MD", null, "markdown", FileTypeSource.Extension)]
    [InlineData("/p/a.json", null, "json", FileTypeSource.Extension)]
    [InlineData("/p/.eslintrc.json", null, "jsonc", FileTypeSource.Extension)]
    [InlineData("/p/app.csproj", null, "xml", FileTypeSource.Extension)]
    [InlineData("/p/script.py", "#!/bin/bash", "python", FileTypeSource.Extension)]
    [InlineData("/p/deploy", "#!/usr/bin/env bash", "shellscript", FileTypeSource.Shebang)]
    [InlineData("/p/tool", "#!/usr/bin/python3.12", "python", FileTypeSource.Shebang)]
    [InlineData("/p/run", "#!/usr/bin/env -S node --no-warnings", "javascript", FileTypeSource.Shebang)]
    [InlineData(null, "#!/bin/sh", "shellscript", FileTypeSource.Shebang)]
    [InlineData("/p/notes", "# vim: set ft=python :", "python", FileTypeSource.Modeline)]
    [InlineData("/p/conf", "# -*- mode: shell-script -*-", "shellscript", FileTypeSource.Modeline)]
    [InlineData("/p/build", "// vim: ft=cs", "csharp", FileTypeSource.Modeline)]
    [InlineData("/p/feed", "<?xml version=\"1.0\"?>", "xml", FileTypeSource.Content)]
    [InlineData("/p/bom", "﻿<?xml version=\"1.0\"?>", "xml", FileTypeSource.Content)]
    [InlineData("/p/page", "<!doctype html>", "html", FileTypeSource.Content)]
    [InlineData("/p/a.unknown", "hello", "plaintext", FileTypeSource.None)]
    [InlineData("/p/a.txt", null, "plaintext", FileTypeSource.None)]
    [InlineData(null, null, "plaintext", FileTypeSource.None)]
    public void EachRuleFindsItsFilesInOrder(string? path, string? firstLine, string id, FileTypeSource source)
    {
        string[] lines = firstLine is null ? [] : [firstLine];
        FileTypeDetection detection = _registry.Detect(path, lines, lines);
        Assert.Equal((id, source), (detection.FileType.Id, detection.Source));
    }

    /**
    * <summary>
    * A modeline in the last lines counts too, and a #! line naming no known interpreter
    * leaves the next rules to decide.
    * </summary>
    */
    [Fact]
    public void LaterRulesDecideWhenEarlierOnesCannot()
    {
        FileTypeDetection atTheEnd = _registry.Detect("/p/notes", ["some text", "more"], ["more", "# vim: ft=yaml"]);
        Assert.Equal(("yaml", FileTypeSource.Modeline), (atTheEnd.FileType.Id, atTheEnd.Source));

        FileTypeDetection afterShebang = _registry.Detect("/p/build", ["#!/bin/false", "# -*- python -*-"], []);
        Assert.Equal(("python", FileTypeSource.Modeline), (afterShebang.FileType.Id, afterShebang.Source));
    }

    /**
    * <summary>
    * Associations come before every other rule: the workspace's before the user's, the
    * longest pattern first within each; a pattern with a slash matches the end of the path,
    * or the whole path when it starts with one; an association to an unknown file type is
    * passed over. Changing them raises Changed, and setting the same ones does not.
    * </summary>
    */
    [Fact]
    public void AssociationsComeFirst()
    {
        int changes = 0;
        _registry.Changed += (_, _) => changes++;
        _registry.SetAssociations(ConfigurationLayer.User,
        [
            new FileAssociation("*.h", "c"),
            new FileAssociation("*.txt", "ini"),
            new FileAssociation("notes*.txt", "markdown"),
            new FileAssociation("docs/*.md", "plaintext"),
            new FileAssociation("/etc/nginx/*.conf", "ini"),
            new FileAssociation("Makefile", "nothing"),
        ]);
        _registry.SetAssociations(ConfigurationLayer.Workspace, [new FileAssociation("*.h", "cpp")]);
        Assert.Equal(2, changes);
        _registry.SetAssociations(ConfigurationLayer.Workspace, [new FileAssociation("*.h", "cpp")]);
        Assert.Equal(2, changes);

        Assert.Equal("cpp", Detect("/p/a.h"));
        Assert.Equal("ini", Detect("/p/a.txt"));
        Assert.Equal("markdown", Detect("/p/notes1.txt"));
        Assert.Equal("plaintext", Detect("/p/docs/a.md"));
        Assert.Equal("markdown", Detect("/p/other/a.md"));
        Assert.Equal("ini", Detect("/etc/nginx/a.conf"));
        Assert.Equal("properties", Detect("/home/etc/nginx/a.conf"));
        Assert.Equal("makefile", Detect("/p/Makefile"));
        Assert.Equal(FileTypeSource.Association, _registry.Detect("/p/a.h", [], []).Source);
        Assert.Equal("*.h", _registry.Associations[0].Pattern);
        Assert.Equal("cpp", _registry.Associations[0].FileType);
    }

    /**
    * <summary>
    * A file type registered later is found, listed by name, and raises Changed; removing it
    * takes it away again. Ids, names, extensions, and patterns are checked.
    * </summary>
    */
    [Fact]
    public void FileTypesCanBeRegisteredAndRemoved()
    {
        int changes = 0;
        _registry.Changed += (_, _) => changes++;
        IDisposable registration = _registry.Register(new FileTypeDefinition { Id = "zig", Name = "Zig", Extensions = [".zig"] });
        Assert.Equal(1, changes);
        Assert.Equal("zig", Detect("/p/main.zig"));
        Assert.True(_registry.TryGet("zig", out FileTypeDefinition? zig));
        Assert.Equal("Zig", zig.Name);
        Assert.Equal(_registry.All.OrderBy(type => type.Name, StringComparer.CurrentCultureIgnoreCase), _registry.All);

        registration.Dispose();
        registration.Dispose();
        Assert.Equal(2, changes);
        Assert.Equal("plaintext", Detect("/p/main.zig"));
        Assert.False(_registry.TryGet("zig", out _));

        Assert.Throws<InvalidOperationException>(() => _registry.Register(new FileTypeDefinition { Id = "csharp", Name = "C# again" }));
        Assert.Throws<ArgumentException>(() => _registry.Register(new FileTypeDefinition { Id = "Zig", Name = "Zig" }));
        Assert.Throws<ArgumentException>(() => _registry.Register(new FileTypeDefinition { Id = "plaintext", Name = "Text" }));
        Assert.Throws<ArgumentException>(() => _registry.Register(new FileTypeDefinition { Id = "zig", Name = " " }));
        Assert.Throws<ArgumentException>(() => _registry.Register(new FileTypeDefinition { Id = "zig", Name = "Zig", Extensions = ["zig"] }));
        Assert.Throws<ArgumentException>(() => _registry.Register(new FileTypeDefinition { Id = "zig", Name = "Zig", FirstLine = "(" }));
        Assert.Equal(2, changes);
    }

    /**
    * <summary>
    * A later contributor's file type with an id an earlier contributor gave is left out, so
    * the earlier one's rules decide; one contributor giving an id twice is a mistake.
    * </summary>
    */
    [Fact]
    public void TheFirstContributorsFileTypeStands()
    {
        FileTypeDefinition later = new() { Id = "csharp", Name = "C Sharp", Extensions = [".csharp"] };
        FileTypeDefinition added = new() { Id = "zig", Name = "Zig", Extensions = [".zig"] };

        FileTypeRegistry registry = new([new BuiltInFileTypes(), new ListContributor([later, added])]);

        Assert.True(registry.TryGet("csharp", out FileTypeDefinition? csharp));
        Assert.Equal("C#", csharp.Name);
        Assert.Equal("plaintext", registry.Detect("/p/a.csharp", [], []).FileType.Id);
        Assert.Equal("zig", registry.Detect("/p/a.zig", [], []).FileType.Id);
        Assert.Throws<ArgumentException>(() => new FileTypeRegistry([new ListContributor([added, added])]));
    }

    /**
    * <summary>
    * No two built-in file types claim the same file name, extension, interpreter, or modeline
    * name, so none is decided by the order they were registered in.
    * </summary>
    */
    [Fact]
    public void NoTwoBuiltInFileTypesClaimTheSameFiles()
    {
        FileTypeDefinition[] types = [FileTypeRegistry.PlainTextType, .. new BuiltInFileTypes().GetFileTypes()];
        AssertUnique(types.SelectMany(type => type.FileNames.Select(name => (name, type.Id))), StringComparer.OrdinalIgnoreCase);
        AssertUnique(types.SelectMany(type => type.Extensions.Select(extension => (extension, type.Id))), StringComparer.OrdinalIgnoreCase);
        AssertUnique(types.SelectMany(type => type.Interpreters.Select(interpreter => (interpreter, type.Id))), StringComparer.Ordinal);
        AssertUnique(types.SelectMany(type => type.Aliases.Prepend(type.Id).Select(alias => (alias, type.Id))), StringComparer.OrdinalIgnoreCase);
    }

    /**
    * <summary>
    * The settings built-in file types give their files are settings that can differ by file
    * type, with values those settings accept.
    * </summary>
    */
    [Fact]
    public void TheBuiltInFileTypesSettingsAreValid()
    {
        Dictionary<string, SettingDefinition> settings = new ISettingContributor[] { new EditorSettings(), new FileSettings() }
            .SelectMany(contributor => contributor.GetSettings())
            .ToDictionary(setting => setting.Key);
        foreach (FileTypeDefinition type in new BuiltInFileTypes().GetFileTypes())
        {
            foreach ((string key, object value) in type.Settings)
            {
                Assert.True(settings.TryGetValue(key, out SettingDefinition? setting), $"{type.Id} sets {key}, which is not a setting.");
                Assert.True(setting.PerFileType, $"{type.Id} sets {key}, which cannot differ by file type.");
                Assert.True(setting.TryConvert(value, out _, out string problem), $"{type.Id} sets {key}, which {problem}.");
            }
        }
    }

    /**
    * <summary>
    * The languages Phase 6 is done with are each recognized.
    * </summary>
    * <param name="path">A file of the language.</param>
    * <param name="id">Its file type.</param>
    */
    [Theory]
    [InlineData("/p/Program.cs", "csharp")]
    [InlineData("/p/app.js", "javascript")]
    [InlineData("/p/app.ts", "typescript")]
    [InlineData("/p/data.json", "json")]
    [InlineData("/p/doc.xml", "xml")]
    [InlineData("/p/Directory.Build.props", "xml")]
    [InlineData("/p/main.c", "c")]
    [InlineData("/p/main.cpp", "cpp")]
    [InlineData("/p/build/rules.cmake", "cmake")]
    [InlineData("/p/GNUmakefile", "makefile")]
    [InlineData("/p/README.md", "markdown")]
    [InlineData("/p/install.sh", "shellscript")]
    [InlineData("/p/.bashrc", "shellscript")]
    [InlineData("/p/setup.py", "python")]
    public void ThePhasesLanguagesAreRecognized(string path, string id)
    {
        Assert.Equal(id, Detect(path));
    }

    /**
    * <summary>
    * Detects a file's type by its path alone.
    * </summary>
    * <param name="path">The path.</param>
    * <returns>The file type's id.</returns>
    */
    private string Detect(string path)
    {
        return _registry.Detect(path, [], []).FileType.Id;
    }

    /**
    * <summary>
    * Asserts that no value is claimed by two file types.
    * </summary>
    * <param name="claims">Each value with the file type that claims it.</param>
    * <param name="comparer">How values compare.</param>
    */
    private static void AssertUnique(IEnumerable<(string Value, string Id)> claims, StringComparer comparer)
    {
        string[] shared = [.. claims.GroupBy(claim => claim.Value, comparer)
            .Where(group => group.Select(claim => claim.Id).Distinct().Count() > 1)
            .Select(group => $"{group.Key}: {string.Join(", ", group.Select(claim => claim.Id))}")];
        Assert.Empty(shared);
    }

    /**
    * <summary>
    * A contributor of the file types it is given.
    * </summary>
    * <param name="types">The file types.</param>
    */
    private sealed class ListContributor(IEnumerable<FileTypeDefinition> types) : IFileTypeContributor
    {
        /** <inheritdoc/> */
        public IEnumerable<FileTypeDefinition> GetFileTypes()
        {
            return types;
        }
    }
}
