/**
* IconBar.cs
* Author: Eric Hooks, 2026
* Purpose: The icon bar's contracts: the styles icons are drawn in, an icon in each style, the
* entries features contribute (each shows a view in the side panel, while its condition
* holds), and what a snapshot of the icon bar holds.
*/

namespace Termde.Sdk.Views;

/**
* <summary>
* How icons are drawn: the setting <c>workbench.icon-style</c>.
* </summary>
*/
public enum IconStyle
{
    /** <summary>Plain Unicode symbols, which every terminal font has.</summary> */
    Unicode,

    /** <summary>Nerd Font glyphs, which need a Nerd Font as the terminal's font or its fallback.</summary> */
    NerdFont,

    /** <summary>ASCII letters, for terminals and fonts with neither.</summary> */
    Ascii,
}

/**
* <summary>
* An icon in every <see cref="IconStyle"/>. Each glyph is one character one cell wide, drawn
* in a two-cell slot: the icon, then a space.
* </summary>
* <param name="NerdFont">The Nerd Font glyph, such as U+F07B for a folder.</param>
* <param name="Unicode">The plain Unicode symbol, such as "≡"; one that most monospaced fonts have, since a symbol the terminal's font lacks is drawn from a fallback font, often smaller.</param>
* <param name="Ascii">The ASCII character, such as "F".</param>
*/
public sealed record Icon(string NerdFont, string Unicode, string Ascii)
{
    /**
    * <summary>
    * The glyph for a style.
    * </summary>
    * <param name="style">The style.</param>
    * <returns>The glyph.</returns>
    */
    public string Get(IconStyle style)
    {
        return style switch
        {
            IconStyle.NerdFont => NerdFont,
            IconStyle.Ascii => Ascii,
            _ => Unicode,
        };
    }
}

/**
* <summary>
* An entry in the icon bar: a button that shows a view in the side panel. Features
* contribute entries through <see cref="IIconBarContributor"/>.
* </summary>
*/
public sealed record IconBarEntry
{
    /**
    * <summary>
    * Identifies the entry, and the side panel view it shows: camelCase words, dot-separated
    * when they need a feature's name, such as "explorer" or "nuget.packages".
    * </summary>
    */
    public required string Id { get; init; }

    /** <summary>What the entry shows, such as "Explorer": shown while the entry is selected.</summary> */
    public required string Title { get; init; }

    /** <summary>The icon.</summary> */
    public required Icon Icon { get; init; }

    /**
    * <summary>
    * Opens the entry's view in the side panel, with
    * <see cref="IWorkbench.OpenTextView(WorkbenchRegion, string, string, IReadOnlyList{StyledLine})"/>
    * and the entry's <see cref="Id"/>. Called on the editor's loop thread when the entry is
    * activated and its view is not open yet.
    * </summary>
    */
    public required Action Open { get; init; }

    /**
    * <summary>
    * When the entry is in the icon bar: a condition over context keys, such as
    * "projectType == dotnet"; empty for always.
    * </summary>
    */
    public string When { get; init; } = string.Empty;

    /** <summary>Where the entry goes: entries are in ascending order, and those with the same order in the order they were added.</summary> */
    public int Order { get; init; }
}

/**
* <summary>
* A feature that adds entries to the icon bar. The host adds every contributor's entries
* when it starts.
* </summary>
*/
public interface IIconBarContributor
{
    /**
    * <summary>
    * The entries to add.
    * </summary>
    * <returns>The entries.</returns>
    */
    IEnumerable<IconBarEntry> GetIconBarEntries();
}

/**
* <summary>
* An icon bar entry as the frontend sees it.
* </summary>
* <param name="Id">Identifies the entry.</param>
* <param name="Title">What the entry shows.</param>
* <param name="Icon">The glyph to draw, in the style in effect.</param>
* <param name="IsActive">Whether the side panel is on screen and shows the entry's view.</param>
*/
public sealed record IconBarItem(string Id, string Title, string Icon, bool IsActive);

/**
* <summary>
* What the icon bar shows: its entries whose conditions hold, from the top, one every
* <see cref="RowsPerItem"/> rows, drawn while the icon bar is on screen.
* </summary>
* <param name="Items">The entries, from the top.</param>
* <param name="Selected">The index of the entry the keyboard selection is on while the icon bar has the focus; -1 otherwise.</param>
*/
public sealed record IconBarView(IReadOnlyList<IconBarItem> Items, int Selected)
{
    /** <summary>The rows each entry takes: its icon's row, and a row of space below it.</summary> */
    public const int RowsPerItem = 2;

    /** <summary>An icon bar with no entries.</summary> */
    public static IconBarView Empty { get; } = new([], -1);
}
