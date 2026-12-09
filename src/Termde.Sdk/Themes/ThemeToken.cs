/**
* ThemeToken.cs
* Author: Eric Hooks, 2026
* Purpose: Defines a theme token: a named part of the interface (editor, statusbar,
* statusbar.pending-keys), what it is, and how the default theme draws it. A token inherits
* from the token its name extends, so a theme sets only what differs.
*/

using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Termde.Sdk.Themes;

/**
* <summary>
* A theme token's definition. Names are lowercase words joined by '-', in parts separated by
* '.', from the general to the particular; a token inherits from the one its name extends
* (<c>statusbar.message</c> from <c>statusbar</c>), and a top-level token from the
* terminal's defaults.
* </summary>
*/
public sealed partial class ThemeToken
{
    /**
    * <summary>
    * Defines a token.
    * </summary>
    * <param name="name">The name, such as "statusbar.pending-keys".</param>
    * <param name="description">What it is, for the theme author.</param>
    * <param name="defaultStyle">How the default theme draws it, over the token it inherits from.</param>
    * <exception cref="ArgumentException">The name is not a token name.</exception>
    */
    public ThemeToken(string name, string description, ThemeStyle defaultStyle)
    {
        if (!IsValidName(name))
        {
            throw new ArgumentException($"'{name}' is not a theme token name: use lowercase words joined by '-', in parts separated by '.', such as 'statusbar.pending-keys'.", nameof(name));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentNullException.ThrowIfNull(defaultStyle);
        Name = name;
        Description = description;
        DefaultStyle = defaultStyle;
    }

    /** <summary>The name.</summary> */
    public string Name { get; }

    /** <summary>What it is.</summary> */
    public string Description { get; }

    /** <summary>How the default theme draws it, over the token it inherits from.</summary> */
    public ThemeStyle DefaultStyle { get; }

    /** <summary>The token it inherits from, or empty for a top-level token.</summary> */
    public string Parent => ParentOf(Name);

    /**
    * <summary>
    * Whether a name is a token name.
    * </summary>
    * <param name="name">The name.</param>
    * <returns>True when it is.</returns>
    */
    public static bool IsValidName([NotNullWhen(true)] string? name)
    {
        return name is not null && NamePattern().IsMatch(name);
    }

    /**
    * <summary>
    * The token a token inherits from: its name without the last part.
    * </summary>
    * <param name="token">The token's name.</param>
    * <returns>The parent's name, or empty for a top-level token (and for the empty token).</returns>
    */
    public static string ParentOf(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        int dot = token.LastIndexOf('.');
        return dot < 0 ? string.Empty : token[..dot];
    }

    /** <inheritdoc/> */
    public override string ToString()
    {
        return Name;
    }

    /**
    * <summary>
    * A token name.
    * </summary>
    * <returns>The pattern.</returns>
    */
    [GeneratedRegex(@"^[a-z][a-z0-9]*(-[a-z0-9]+)*(\.[a-z][a-z0-9]*(-[a-z0-9]+)*)*$", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();
}

/**
* <summary>
* Contributes theme tokens: each feature defines the tokens of what it draws.
* </summary>
*/
public interface IThemeTokenContributor
{
    /**
    * <summary>
    * The feature's tokens.
    * </summary>
    * <returns>The tokens.</returns>
    */
    IEnumerable<ThemeToken> GetTokens();
}
