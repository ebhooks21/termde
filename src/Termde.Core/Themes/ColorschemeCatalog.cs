/**
* ColorschemeCatalog.cs
* Author: Eric Hooks, 2026
* Purpose: Finds colorschemes by name, the user's files before the bundled ones, and loads
* each with the schemes it extends into the styles of a theme.
*/

using System.Text;
using Termde.Core.Configuration;
using Termde.Core.Views;
using Termde.Sdk.Notifications;
using Termde.Sdk.Themes;

namespace Termde.Core.Themes;

/**
* <summary>
* A colorscheme, loaded with those it extends.
* </summary>
*/
public sealed record Colorscheme
{
    /** <summary>Its name: its file's, without <c>.toml</c>.</summary> */
    public required string Name { get; init; }

    /** <summary>What it is called in lists: <c>meta.name</c>, or its name.</summary> */
    public required string Title { get; init; }

    /** <summary>Whether its own file is one of termde's, not the user's; true for the default.</summary> */
    public required bool IsBundled { get; init; }

    /** <summary>Where it is, for messages: the file's path, or words for a bundled one; null when there is none.</summary> */
    public string? Location { get; init; }

    /**
    * <summary>
    * Whether it can be used: it and every scheme it extends were found, read, and valid TOML.
    * A smaller mistake leaves out only what it is about.
    * </summary>
    */
    public required bool IsUsable { get; init; }

    /** <summary>The styles it sets, by theme token, those it extends included.</summary> */
    public required IReadOnlyDictionary<string, ThemeStyle> Styles { get; init; }

    /** <summary>The 16 terminal colors it sets, by number.</summary> */
    public required IReadOnlyDictionary<int, ThemeColor> AnsiColors { get; init; }

    /** <summary>The problems found, its own first.</summary> */
    public required IReadOnlyList<ConfigurationProblem> Problems { get; init; }

    /**
    * <summary>
    * The user's files that decide it, whether or not they exist: its own, and those of the
    * schemes it extends, bundled ones too, which a file of the same name would replace.
    * </summary>
    */
    public required IReadOnlyList<string> Files { get; init; }

    /** <summary>Everything read, so two loads can be told apart: the same text gives the same scheme.</summary> */
    public required string Source { get; init; }
}

/**
* <summary>
* The colorschemes there are: the default, which has no file, the bundled ones, and the
* user's, the <c>.toml</c> files of the <c>colorschemes</c> folder in termde's configuration
* folder. A user's scheme takes the place of a bundled one with its name, and can extend it.
* It holds nothing it read, so any thread may use it.
* </summary>
*/
public sealed class ColorschemeCatalog
{
    /** <summary>The folder of the user's schemes, in termde's configuration folder.</summary> */
    public const string FolderName = "colorschemes";

    /** <summary>What a scheme's file name ends with.</summary> */
    public const string Extension = ".toml";

    /** <summary>The bundled schemes, in the order lists show them.</summary> */
    public static readonly IReadOnlyList<string> BundledNames = ["default-dark", "default-light", "high-contrast"];

    /** <summary>What a bundled scheme's resource is named, before its file name.</summary> */
    private const string ResourcePrefix = "termde/colorschemes/";

    /** <summary>The user's folder.</summary> */
    private readonly string _folder;

    /** <summary>Names files in messages.</summary> */
    private readonly ConfigurationFiles _files;

    /** <summary>The names of the theme tokens defined.</summary> */
    private readonly HashSet<string> _tokens;

    /**
    * <summary>
    * Creates the catalog.
    * </summary>
    * <param name="configDirectory">termde's configuration folder.</param>
    * <param name="files">Names files in messages.</param>
    * <param name="themes">Has the theme tokens, which schemes are checked against.</param>
    */
    public ColorschemeCatalog(string configDirectory, ConfigurationFiles files, IThemeService themes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configDirectory);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(themes);
        _folder = Path.Combine(configDirectory, FolderName);
        _files = files;
        _tokens = [.. themes.Tokens.Select(token => token.Name)];
    }

    /**
    * <summary>
    * The names of every scheme: the default, the bundled ones, and then the user's others, by
    * name.
    * </summary>
    * <returns>The names.</returns>
    */
    public IReadOnlyList<string> GetNames()
    {
        List<string> users = [];
        try
        {
            if (Directory.Exists(_folder))
            {
                users.AddRange(Directory.EnumerateFiles(_folder, "*" + Extension).Select(file => Path.GetFileNameWithoutExtension(file)).Where(IsFileName));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A folder that cannot be listed has no schemes to offer; one named in the settings is still tried, and says why
            users.Clear();
        }

        return [ThemeService.DefaultThemeName, .. BundledNames, .. users.Except([ThemeService.DefaultThemeName, .. BundledNames], StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase)];
    }

    /**
    * <summary>
    * Loads a scheme and those it extends. Never fails: what is wrong is among the problems.
    * </summary>
    * <param name="name">The scheme's name.</param>
    * <returns>The scheme; one that cannot be used when there is none with that name.</returns>
    */
    public Colorscheme Load(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name == ThemeService.DefaultThemeName)
        {
            return Build(name, [], null, true, [], [], string.Empty, true);
        }

        List<ConfigurationProblem> problems = [];
        List<ColorschemeFile> chain = [];
        List<string> watched = [];
        HashSet<string> visited = new(StringComparer.Ordinal);
        StringBuilder source = new();
        string? location = null;
        bool isOwnBundled = false;
        bool isUsable = true;
        ColorschemeColor? next = new(name, string.Empty);
        bool isBundledOnly = false;
        while (next is not null && next.Text != ThemeService.DefaultThemeName)
        {
            string current = next.Text;
            string? file = isBundledOnly || !IsFileName(current) ? null : Path.Combine(_folder, current + Extension);
            if (file is not null)
            {
                watched.Add(file);
            }

            (string? text, string where, bool isBundled, string? error) = ReadText(current, file);
            source.Append(where).Append('\0').Append(text).Append('\0').Append(error).Append('\0');
            if (text is null)
            {
                problems.Add(error is not null
                    ? new ConfigurationProblem(NotificationSeverity.Error, where, $"The file cannot be read: {ConfigurationReader.Sentence(error)}")
                    : NotFound(next, chain.Count == 0));
                isUsable = false;
                break;
            }

            if (!visited.Add(where))
            {
                problems.Add(new ConfigurationProblem(NotificationSeverity.Error, next.Location, $"Extending {current} leads back to it: a colorscheme cannot extend itself, directly or through others."));
                isUsable = false;
                break;
            }

            if (location is null)
            {
                location = where;
                isOwnBundled = isBundled;
            }

            ColorschemeFile read = ColorschemeReader.Read(text, where, _tokens);
            problems.AddRange(read.Problems);
            if (!read.IsValid)
            {
                isUsable = false;
                break;
            }

            chain.Add(read);

            // A user's scheme that extends its own name builds on the bundled one it takes the place of
            isBundledOnly = !isBundled && read.Extends?.Text == current && BundledNames.Contains(current, StringComparer.Ordinal);
            next = read.Extends;
        }

        return Build(name, chain, location, isOwnBundled, problems, watched, source.ToString(), isUsable);
    }

    /**
    * <summary>
    * Makes a scheme of the files read: the palettes laid over one another, and then each
    * file's styles, with the colors all the palettes give, over those it extends.
    * </summary>
    * <param name="name">The scheme's name.</param>
    * <param name="chain">Its file, then those it extends, in order.</param>
    * <param name="location">Where it is; null for none.</param>
    * <param name="isBundled">Whether its own file is one of termde's.</param>
    * <param name="problems">The problems found so far, to add to.</param>
    * <param name="watched">The user's files that decide it.</param>
    * <param name="source">Everything read.</param>
    * <param name="isUsable">Whether everything was found and valid.</param>
    * <returns>The scheme.</returns>
    */
    private static Colorscheme Build(string name, List<ColorschemeFile> chain, string? location, bool isBundled, List<ConfigurationProblem> problems, List<string> watched, string source, bool isUsable)
    {
        Dictionary<string, ThemeColor> palette = new(StringComparer.Ordinal);
        Dictionary<string, ThemeStyle> styles = new(StringComparer.Ordinal);
        Dictionary<int, ThemeColor> ansiColors = [];
        foreach ((string key, ThemeColor color) in Enumerable.Reverse(chain).SelectMany(file => file.Palette))
        {
            palette[key] = color;
        }

        foreach (ColorschemeFile file in isUsable ? Enumerable.Reverse(chain) : [])
        {
            foreach ((string token, ColorschemeStyle style) in file.Styles)
            {
                styles[token] = style.Attributes with
                {
                    Foreground = Resolve(style.Foreground, palette, problems),
                    Background = Resolve(style.Background, palette, problems),
                    UnderlineColor = Resolve(style.UnderlineColor, palette, problems),
                };
            }

            foreach ((int number, ColorschemeColor written) in file.AnsiColors)
            {
                if (Resolve(written, palette, problems) is { } color)
                {
                    ansiColors[number] = color;
                }
            }
        }

        return new Colorscheme
        {
            Name = name,
            Title = chain.Count > 0 && chain[0].Title is { } title ? title : name,
            IsBundled = isBundled,
            Location = location,
            IsUsable = isUsable,
            Styles = styles,
            AnsiColors = ansiColors,
            Problems = problems,
            Files = watched,
            Source = source,
        };
    }

    /**
    * <summary>
    * Finds the color a file wrote: the palette's name before the terminal's, so a scheme's
    * "blue" is its own.
    * </summary>
    * <param name="written">The color as written; null for none.</param>
    * <param name="palette">The palette, with those of the schemes extended.</param>
    * <param name="problems">Where a color that is neither goes.</param>
    * <returns>The color; null when none was written, or it is none.</returns>
    */
    private static ThemeColor? Resolve(ColorschemeColor? written, Dictionary<string, ThemeColor> palette, List<ConfigurationProblem> problems)
    {
        if (written is null)
        {
            return null;
        }

        if (palette.TryGetValue(written.Text, out ThemeColor named) || ThemeColor.TryParse(written.Text, out named))
        {
            return named;
        }

        string? closest = ConfigurationReader.FindClosest(written.Text, palette.Keys.Concat(ColorschemeReader.AnsiNames).Append("default"));
        problems.Add(new ConfigurationProblem(NotificationSeverity.Error, written.Location, closest is null
            ? $"\"{written.Text}\" is not a color: use a name from [palette], a terminal color such as \"red\" or \"color208\", or an exact one such as \"#61afef\". It was ignored."
            : $"\"{written.Text}\" is not a color; did you mean \"{closest}\"? It was ignored."));
        return null;
    }

    /**
    * <summary>
    * Reads a scheme's file: the user's when there is one, or else the bundled one.
    * </summary>
    * <param name="name">The scheme's name.</param>
    * <param name="file">The user's file for it; null to read only the bundled one.</param>
    * <returns>Its text, null when there is none or it cannot be read; where it is; whether it is bundled; and why it cannot be read, null when it can or there is none.</returns>
    */
    private (string? Text, string Location, bool IsBundled, string? Error) ReadText(string name, string? file)
    {
        if (file is not null)
        {
            string shown = _files.Display(file);
            try
            {
                return (File.ReadAllText(file), shown, false, null);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                // No such file: the bundled scheme, if there is one
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return (null, shown, false, exception.Message);
            }
        }

        string bundled = $"the bundled colorscheme {name}";
        if (!BundledNames.Contains(name, StringComparer.Ordinal))
        {
            return (null, bundled, true, null);
        }

        using Stream stream = typeof(ColorschemeCatalog).Assembly.GetManifestResourceStream(ResourcePrefix + name + Extension)
            ?? throw new InvalidOperationException($"The bundled colorscheme {name} is not in termde's assembly.");
        using StreamReader reader = new(stream);
        return (reader.ReadToEnd(), bundled, true, null);
    }

    /**
    * <summary>
    * Says that there is no scheme with a name, naming the one meant when one is close.
    * </summary>
    * <param name="name">The name, with where a file gives it.</param>
    * <param name="isSetting">Whether the setting gives it, rather than a file that extends it.</param>
    * <returns>The problem.</returns>
    */
    private ConfigurationProblem NotFound(ColorschemeColor name, bool isSetting)
    {
        string? closest = ConfigurationReader.FindClosest(name.Text, GetNames());
        string message = closest is null
            ? $"There is no colorscheme \"{name.Text}\": it is not bundled, and {_files.Display(_folder)} has no {name.Text}{Extension}."
            : $"There is no colorscheme \"{name.Text}\"; did you mean \"{closest}\"?";
        return new ConfigurationProblem(NotificationSeverity.Error, isSetting ? WorkbenchSettings.ColorschemeSetting.Key : name.Location, message);
    }

    /**
    * <summary>
    * Whether a name can be a file's in the folder: one that leaves it, as a path would, cannot.
    * </summary>
    * <param name="name">The name.</param>
    * <returns>True when it can.</returns>
    */
    private static bool IsFileName(string name)
    {
        return name.Length > 0 && !name.StartsWith('.') && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !name.Contains('\\');
    }
}
