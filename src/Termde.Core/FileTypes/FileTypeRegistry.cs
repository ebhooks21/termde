/**
* FileTypeRegistry.cs
* Author: Eric Hooks, 2026
* Purpose: Holds the file types termde knows and the user's and workspace's file associations,
* and detects a file's type from them: associations, the exact file name, a file name pattern,
* the extension, the #! line, a modeline, the first line's pattern, then plain text.
*/

using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Termde.Core.Files;
using Termde.Sdk.Configuration;
using Termde.Sdk.FileTypes;

namespace Termde.Core.FileTypes;

/**
* <summary>
* What decided a buffer's file type.
* </summary>
*/
public enum FileTypeSource
{
    /** <summary>Nothing recognized the file, so it is plain text.</summary> */
    None,

    /** <summary>The user chose it for the buffer, which keeps it until they choose again.</summary> */
    Chosen,

    /** <summary>A pattern of files.associations in the user's or the workspace's settings.</summary> */
    Association,

    /** <summary>The file's whole name, or a file name pattern.</summary> */
    FileName,

    /** <summary>The file's extension.</summary> */
    Extension,

    /** <summary>The interpreter its #! line names.</summary> */
    Shebang,

    /** <summary>A Vim or Emacs modeline.</summary> */
    Modeline,

    /** <summary>Its first line, by a file type's pattern.</summary> */
    Content,
}

/**
* <summary>
* A file type found for a file, and what found it.
* </summary>
* <param name="FileType">The file type.</param>
* <param name="Source">What decided it.</param>
*/
public sealed record FileTypeDetection(FileTypeDefinition FileType, FileTypeSource Source);

/**
* <summary>
* One entry of files.associations: files a glob matches are of a file type.
* </summary>
* <param name="Pattern">
* The glob. Without a slash it matches the file's name; with one it matches the end of the
* file's path, or the whole path when it starts with a slash. * stays within a folder, ** goes
* across folders, and ?, [sets], and {alternatives} work as in .editorconfig.
* </param>
* <param name="FileType">The file type's id.</param>
*/
public sealed record FileAssociation(string Pattern, string FileType);

/**
* <summary>
* The file types termde knows, registered by the features that contribute them, and the
* associations of the configuration's layers. Reads may come from any thread; changes come
* from one at a time, and <see cref="Changed"/> is raised on the thread that made them.
* </summary>
*/
public sealed class FileTypeRegistry : IFileTypes
{
    /** <summary>Plain text, which every registry has.</summary> */
    public static readonly FileTypeDefinition PlainTextType = new()
    {
        Id = FileTypeDefinition.PlainTextId,
        Name = "Plain Text",
        Aliases = ["text", "txt", "plain"],
    };

    /** <summary>Serializes changes.</summary> */
    private readonly Lock _gate = new();

    /** <summary>The registered file types, plain text first.</summary> */
    private readonly List<FileTypeDefinition> _definitions = [PlainTextType];

    /** <summary>The associations of each layer that has some.</summary> */
    private readonly Dictionary<ConfigurationLayer, IReadOnlyList<FileAssociation>> _associations = [];

    /** <summary>What detection reads, made again after each change.</summary> */
    private volatile Index _index;

    /**
    * <summary>
    * Creates the registry with the file types of every contributor. A type whose id an
    * earlier contributor gave is left out, so the first contributor's stands, as a file name
    * two types list goes to the first: the built-in types come before those of language
    * packages. One contributor giving an id twice is a mistake.
    * </summary>
    * <param name="contributors">The contributors, in order.</param>
    * <exception cref="ArgumentException">A type is not valid, or one contributor gives an id twice.</exception>
    */
    public FileTypeRegistry(IEnumerable<IFileTypeContributor> contributors)
    {
        ArgumentNullException.ThrowIfNull(contributors);
        HashSet<string> earlier = new(StringComparer.Ordinal);
        foreach (IFileTypeContributor contributor in contributors)
        {
            HashSet<string> own = new(StringComparer.Ordinal);
            foreach (FileTypeDefinition definition in contributor.GetFileTypes())
            {
                Check(definition);
                if (!own.Add(definition.Id))
                {
                    throw new ArgumentException($"The file type '{definition.Id}' is given twice by {contributor.GetType().Name}.", nameof(contributors));
                }

                if (!earlier.Contains(definition.Id))
                {
                    _definitions.Add(definition);
                }
            }

            earlier.UnionWith(own);
        }

        _index = new Index(_definitions, _associations);
    }

    /** <summary>Raised when a file type is registered or removed, or the associations change, so files can be detected again.</summary> */
    public event EventHandler? Changed;

    /** <summary>A registry of termde's built-in file types, for code that is given none.</summary> */
    public static FileTypeRegistry BuiltIn => new([new BuiltInFileTypes()]);

    /** <inheritdoc/> */
    public IReadOnlyList<FileTypeDefinition> All => _index.All;

    /** <inheritdoc/> */
    public FileTypeDefinition PlainText => PlainTextType;

    /** <summary>The associations in effect, the workspace's first.</summary> */
    public IReadOnlyList<FileAssociation> Associations => [.. _index.Associations.Select(association => association.Association)];

    /** <inheritdoc/> */
    public bool TryGet(string id, [NotNullWhen(true)] out FileTypeDefinition? fileType)
    {
        ArgumentNullException.ThrowIfNull(id);
        return _index.ById.TryGetValue(id, out fileType);
    }

    /**
    * <summary>
    * Registers a file type.
    * </summary>
    * <param name="definition">The file type.</param>
    * <returns>Removes the file type when disposed.</returns>
    */
    public IDisposable Register(FileTypeDefinition definition)
    {
        Check(definition);
        lock (_gate)
        {
            if (_definitions.Exists(existing => existing.Id == definition.Id))
            {
                throw new InvalidOperationException($"A file type with the id '{definition.Id}' is already registered.");
            }

            _definitions.Add(definition);
            _index = new Index(_definitions, _associations);
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return new Registration(this, definition);
    }

    /**
    * <summary>
    * Sets the associations of a configuration layer, replacing those it had.
    * </summary>
    * <param name="layer">The user's or the workspace's layer.</param>
    * <param name="associations">The associations, in the order the file gives them.</param>
    * <returns>True when they differ from those the layer had.</returns>
    */
    public bool SetAssociations(ConfigurationLayer layer, IReadOnlyList<FileAssociation> associations)
    {
        ArgumentNullException.ThrowIfNull(associations);
        if (layer is not (ConfigurationLayer.User or ConfigurationLayer.Workspace))
        {
            throw new ArgumentException("Only the user and workspace layers have associations.", nameof(layer));
        }

        lock (_gate)
        {
            IReadOnlyList<FileAssociation> before = _associations.GetValueOrDefault(layer) ?? [];
            if (before.SequenceEqual(associations))
            {
                return false;
            }

            _associations[layer] = [.. associations];
            _index = new Index(_definitions, _associations);
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /**
    * <summary>
    * Detects a file's type: by the associations, the workspace's before the user's and the
    * longest pattern first; the exact file name; a file name pattern, the longest first; the
    * extension, the longest first; the interpreter of its #! line; a modeline; a file type's
    * pattern for the first line; or plain text.
    * </summary>
    * <param name="path">The file's full path; null for an untitled buffer, which only its text can tell.</param>
    * <param name="head">The file's first lines, each at most <see cref="FileTypeDetector.MaxLineLength"/> characters, as many as <see cref="FileTypeDetector.ModelineLines"/>.</param>
    * <param name="tail">Its last lines, as many.</param>
    * <returns>The file type and what decided it.</returns>
    */
    public FileTypeDetection Detect(string? path, IReadOnlyList<string> head, IReadOnlyList<string> tail)
    {
        ArgumentNullException.ThrowIfNull(head);
        ArgumentNullException.ThrowIfNull(tail);
        Index index = _index;
        if (path is not null && index.DetectByPath(path) is { } byPath)
        {
            return byPath;
        }

        string? firstLine = head.Count > 0 ? head[0].TrimStart('﻿') : null;
        if (FileTypeDetector.ReadInterpreter(firstLine) is { } interpreter
            && (index.ByInterpreter.GetValueOrDefault(interpreter) ?? index.ByInterpreter.GetValueOrDefault(FileTypeDetector.WithoutVersion(interpreter))) is { } scripted)
        {
            return new FileTypeDetection(scripted, FileTypeSource.Shebang);
        }

        if (FileTypeDetector.ReadModeline(head, tail) is { } name && index.ByAlias.GetValueOrDefault(name) is { } named)
        {
            return new FileTypeDetection(named, FileTypeSource.Modeline);
        }

        if (firstLine is not null)
        {
            foreach ((Regex pattern, FileTypeDefinition definition) in index.FirstLines)
            {
                if (IsMatch(pattern, firstLine))
                {
                    return new FileTypeDetection(definition, FileTypeSource.Content);
                }
            }
        }

        return new FileTypeDetection(PlainTextType, FileTypeSource.None);
    }

    /**
    * <summary>
    * Whether a pattern matches a text, a pattern that takes too long matching nothing.
    * </summary>
    * <param name="pattern">The pattern.</param>
    * <param name="text">The text.</param>
    * <returns>True when it matches in time.</returns>
    */
    private static bool IsMatch(Regex pattern, string text)
    {
        try
        {
            return pattern.IsMatch(text);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    /**
    * <summary>
    * Checks that a file type can be registered.
    * </summary>
    * <param name="definition">The file type.</param>
    */
    private static void Check(FileTypeDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (!FileTypeDefinition.IsValidId(definition.Id))
        {
            throw new ArgumentException($"'{definition.Id}' is not a file type id: use lowercase words of letters and digits joined by '-', such as 'csharp' or 'git-commit'.", nameof(definition));
        }

        if (definition.Id == FileTypeDefinition.PlainTextId)
        {
            throw new ArgumentException("Plain text is built in and cannot be registered again.", nameof(definition));
        }

        if (string.IsNullOrWhiteSpace(definition.Name))
        {
            throw new ArgumentException($"The file type '{definition.Id}' needs a name.", nameof(definition));
        }

        if (definition.Extensions.FirstOrDefault(extension => extension is null || extension.Length < 2 || extension[0] != '.') is { } bad)
        {
            throw new ArgumentException($"The file type '{definition.Id}' has the extension '{bad}'; an extension starts with a dot.", nameof(definition));
        }

        if (definition.FileNames.Concat(definition.FileNamePatterns).Concat(definition.Interpreters).Concat(definition.Aliases).Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException($"The file type '{definition.Id}' has an empty file name, pattern, interpreter, or alias.", nameof(definition));
        }

        if (definition.FirstLine is not null)
        {
            try
            {
                _ = new Regex(definition.FirstLine, RegexOptions.CultureInvariant);
            }
            catch (ArgumentException exception)
            {
                throw new ArgumentException($"The first line pattern of the file type '{definition.Id}' is not a regular expression: {exception.Message}", nameof(definition), exception);
            }
        }
    }

    /**
    * <summary>
    * Removes a registered file type.
    * </summary>
    * <param name="definition">The file type.</param>
    */
    private void Unregister(FileTypeDefinition definition)
    {
        lock (_gate)
        {
            if (!_definitions.Remove(definition))
            {
                return;
            }

            _index = new Index(_definitions, _associations);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /**
    * <summary>
    * An association with its glob read.
    * </summary>
    * <param name="Association">The association.</param>
    * <param name="Glob">The glob, matched against the file name or the path without its first slash.</param>
    * <param name="MatchesPath">Whether the pattern has a slash, so it matches the path.</param>
    */
    private sealed record ReadAssociation(FileAssociation Association, EditorConfigGlob Glob, bool MatchesPath);

    /**
    * <summary>
    * The registered file types and associations, looked up as detection needs them; never
    * changed once made.
    * </summary>
    */
    private sealed class Index
    {
        /**
        * <summary>
        * Indexes the file types and associations.
        * </summary>
        * <param name="definitions">The file types, in the order they were registered.</param>
        * <param name="associations">The associations of each layer.</param>
        */
        public Index(IReadOnlyList<FileTypeDefinition> definitions, IReadOnlyDictionary<ConfigurationLayer, IReadOnlyList<FileAssociation>> associations)
        {
            All = [.. definitions.OrderBy(definition => definition.Name, StringComparer.CurrentCultureIgnoreCase)];
            ById = definitions.ToFrozenDictionary(definition => definition.Id, StringComparer.Ordinal);

            // A name listed by two types goes to the one registered first
            Dictionary<string, FileTypeDefinition> byName = new(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, FileTypeDefinition> byExtension = new(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, FileTypeDefinition> byInterpreter = new(StringComparer.Ordinal);
            Dictionary<string, FileTypeDefinition> byAlias = new(StringComparer.OrdinalIgnoreCase);
            List<(string Glob, Regex Pattern, FileTypeDefinition Definition)> namePatterns = [];
            List<(Regex Pattern, FileTypeDefinition Definition)> firstLines = [];
            foreach (FileTypeDefinition definition in definitions)
            {
                definition.FileNames.ToList().ForEach(name => byName.TryAdd(name, definition));
                definition.Extensions.ToList().ForEach(extension => byExtension.TryAdd(extension, definition));
                definition.Interpreters.ToList().ForEach(interpreter => byInterpreter.TryAdd(interpreter, definition));
                byAlias.TryAdd(definition.Id, definition);
                definition.Aliases.ToList().ForEach(alias => byAlias.TryAdd(alias, definition));
                namePatterns.AddRange(definition.FileNamePatterns.Select(glob => (glob, FileTypeDetector.NameGlob(glob), definition)));
                if (definition.FirstLine is not null)
                {
                    firstLines.Add((new Regex(definition.FirstLine, RegexOptions.CultureInvariant, FileTypeDetector.MatchTimeout), definition));
                }
            }

            ByName = byName.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
            ByExtension = byExtension.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
            ByInterpreter = byInterpreter.ToFrozenDictionary(StringComparer.Ordinal);
            ByAlias = byAlias.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
            NamePatterns = [.. namePatterns.OrderByDescending(pattern => pattern.Glob.Length).Select(pattern => (pattern.Pattern, pattern.Definition))];
            FirstLines = firstLines;

            // The workspace's first, then within each layer the longest pattern
            Associations = [.. new[] { ConfigurationLayer.Workspace, ConfigurationLayer.User }
                .SelectMany(layer => (associations.GetValueOrDefault(layer) ?? []).OrderByDescending(association => association.Pattern.Length))
                .Select(Read)];
        }

        /** <summary>The file types, by name.</summary> */
        public IReadOnlyList<FileTypeDefinition> All { get; }

        /** <summary>The file types by id.</summary> */
        public FrozenDictionary<string, FileTypeDefinition> ById { get; }

        /** <summary>The file types by whole file name, ignoring case.</summary> */
        public FrozenDictionary<string, FileTypeDefinition> ByName { get; }

        /** <summary>The file types by extension, ignoring case.</summary> */
        public FrozenDictionary<string, FileTypeDefinition> ByExtension { get; }

        /** <summary>The file types by interpreter.</summary> */
        public FrozenDictionary<string, FileTypeDefinition> ByInterpreter { get; }

        /** <summary>The file types by id and alias, ignoring case, for modelines.</summary> */
        public FrozenDictionary<string, FileTypeDefinition> ByAlias { get; }

        /** <summary>The file name patterns, the longest first.</summary> */
        public IReadOnlyList<(Regex Pattern, FileTypeDefinition Definition)> NamePatterns { get; }

        /** <summary>The first line patterns, in the order the file types were registered.</summary> */
        public IReadOnlyList<(Regex Pattern, FileTypeDefinition Definition)> FirstLines { get; }

        /** <summary>The associations, in the order they are tried.</summary> */
        public IReadOnlyList<ReadAssociation> Associations { get; }

        /**
        * <summary>
        * Detects a file's type from its path alone: associations, its name, a name pattern,
        * then its extension.
        * </summary>
        * <param name="path">The file's full path.</param>
        * <returns>The file type and what decided it; null when the path does not tell.</returns>
        */
        public FileTypeDetection? DetectByPath(string path)
        {
            string name = Path.GetFileName(path);
            string slashed = path.Replace(Path.DirectorySeparatorChar, '/').TrimStart('/');
            foreach (ReadAssociation association in Associations)
            {
                if (association.Glob.IsMatch(association.MatchesPath ? slashed : name) && ById.TryGetValue(association.Association.FileType, out FileTypeDefinition? associated))
                {
                    return new FileTypeDetection(associated, FileTypeSource.Association);
                }
            }

            if (ByName.TryGetValue(name, out FileTypeDefinition? named))
            {
                return new FileTypeDetection(named, FileTypeSource.FileName);
            }

            foreach ((Regex pattern, FileTypeDefinition definition) in NamePatterns)
            {
                if (IsMatch(pattern, name))
                {
                    return new FileTypeDetection(definition, FileTypeSource.FileName);
                }
            }

            // From the first dot, so the longest extension wins: a.d.ts is .d.ts before .ts
            for (int dot = name.IndexOf('.', StringComparison.Ordinal); dot >= 0; dot = name.IndexOf('.', dot + 1))
            {
                if (ByExtension.TryGetValue(name[dot..], out FileTypeDefinition? extended))
                {
                    return new FileTypeDetection(extended, FileTypeSource.Extension);
                }
            }

            return null;
        }

        /**
        * <summary>
        * Reads an association's glob: one with a slash matches the end of a path, unless it
        * starts with a slash.
        * </summary>
        * <param name="association">The association.</param>
        * <returns>The association with its glob.</returns>
        */
        private static ReadAssociation Read(FileAssociation association)
        {
            string pattern = association.Pattern;
            bool matchesPath = pattern.Contains('/', StringComparison.Ordinal);
            if (matchesPath && !pattern.StartsWith('/') && !pattern.StartsWith("**/", StringComparison.Ordinal))
            {
                pattern = "**/" + pattern;
            }

            return new ReadAssociation(association, EditorConfigGlob.Parse(pattern), matchesPath);
        }
    }

    /**
    * <summary>
    * Removes a file type when disposed.
    * </summary>
    * <param name="owner">The registry.</param>
    * <param name="definition">The file type.</param>
    */
    private sealed class Registration(FileTypeRegistry owner, FileTypeDefinition definition) : IDisposable
    {
        /** <summary>1 once disposed.</summary> */
        private int _disposed;

        /** <inheritdoc/> */
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.Unregister(definition);
            }
        }
    }
}
