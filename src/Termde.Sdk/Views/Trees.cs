/**
* Trees.cs
* Author: Eric Hooks, 2026
* Purpose: The tree views' contracts: an item of a tree as a feature gives it, the provider
* that gives a tree's items, loading an item's children each time it is expanded and told
* when an item is opened or its children go out of sight, and what a snapshot of a tree view
* holds, its rows laid out for the frontend to draw.
*/

namespace Termde.Sdk.Views;

/**
* <summary>
* An item of a tree, as its provider gives it, such as a file or a folder in the Explorer.
* </summary>
* <param name="Id">Identifies the item; unique in its tree, and the same each time the provider gives it, so the tree keeps its expansion and selection when its children are loaded again.</param>
* <param name="Label">The text its row shows.</param>
*/
public sealed record TreeItem(string Id, string Label)
{
    /** <summary>Whether the item has children to show: a folder, even an empty one, but not a file.</summary> */
    public bool IsExpandable { get; init; }

    /**
    * <summary>
    * The icon before its label, in the style the setting workbench.icon-style chooses; none
    * when null, or when the glyph of that style is empty, as when only Nerd Font glyphs have
    * one per file type.
    * </summary>
    */
    public Icon? Icon { get; init; }

    /** <summary>The icon while the item is expanded, such as an open folder; <see cref="Icon"/> when null.</summary> */
    public Icon? ExpandedIcon { get; init; }

    /** <summary>The token its label is drawn in, and its icon too without <see cref="IconToken"/>, such as a folder's.</summary> */
    public string LabelToken { get; init; } = StyleTokens.Tree;

    /** <summary>The token its icon is drawn in, such as an error's; <see cref="LabelToken"/> when null.</summary> */
    public string? IconToken { get; init; }
}

/**
* <summary>
* How an item looks for the time being, such as a changed file.
* </summary>
* <param name="LabelToken">The token its label is drawn in, and its icon too unless it has a token of its own.</param>
* <param name="Mark">A letter at the row's right end; empty for none.</param>
*/
public sealed record TreeItemDecoration(string LabelToken, string Mark = "");

/**
* <summary>
* Gives a tree view its items. The tree asks for an item's children each time the item is
* expanded, so it shows them as they are now, and keeps what it was given until then. Every
* method is called on the editor's loop thread.
* </summary>
*/
public interface ITreeDataProvider
{
    /**
    * <summary>
    * Gives the children of an item, or the tree's top-level items, in the order to show
    * them. It may await I/O; it should not throw, since a failure leaves the children shown
    * as they were.
    * </summary>
    * <param name="parentId">The item's id; null for the top-level items.</param>
    * <param name="cancellationToken">Canceled when the view is closed.</param>
    * <returns>The items.</returns>
    */
    Task<IReadOnlyList<TreeItem>> GetChildrenAsync(string? parentId, CancellationToken cancellationToken);

    /**
    * <summary>
    * Says how an item looks now, over what it was given with. Asked each time the item is
    * drawn, so it must only look up what is known.
    * </summary>
    * <param name="item">The item.</param>
    * <returns>How it looks; null for as it was given.</returns>
    */
    TreeItemDecoration? Decorate(TreeItem item)
    {
        return null;
    }

    /**
    * <summary>
    * Opens an item that cannot be expanded, such as a file: chosen with Enter, which gives
    * the focus to what opens, or with Space or a click, which keep it in the tree.
    * </summary>
    * <param name="item">The item.</param>
    * <param name="keepFocus">True when the focus stays in the tree.</param>
    */
    void Open(TreeItem item, bool keepFocus);

    /**
    * <summary>
    * Says that an item's children, and everything below them, are out of sight: it was
    * collapsed, or removed while expanded, so the provider can stop watching them. They are
    * asked for again when it is expanded.
    * </summary>
    * <param name="id">The item's id.</param>
    */
    void Collapsed(string id);
}

/**
* <summary>
* A tree view as the frontend sees it: the rows that fit in its region, each item indented by
* its depth with its expansion mark, icon, and label, and the selected row marked.
* </summary>
* <param name="Id">Identifies the view, such as "explorer".</param>
* <param name="Title">Its title, above it in a panel.</param>
* <param name="LineCount">The number of rows the whole tree takes as expanded now.</param>
* <param name="TopLine">The zero-based row shown at the top.</param>
* <param name="Rows">The visible rows, from <paramref name="TopLine"/> on; a tree without items shows its empty text instead.</param>
* <param name="SelectedLine">The zero-based row of the selected item in the whole tree; -1 when no item is selected.</param>
*/
public sealed record TreeView(string Id, string Title, int LineCount, int TopLine, IReadOnlyList<TreeRow> Rows, int SelectedLine)
    : ContentView(Id, Title, LineCount, TopLine);

/**
* <summary>
* A row of a tree view, laid out.
* </summary>
* <param name="Text">The row's cells from the left edge of the region: the indent, the expansion mark, the icon, and the label, cut to fit.</param>
* <param name="Highlight">The token laid under the whole row, across the region, such as <see cref="StyleTokens.TreeSelected"/> for the selected item; empty for none.</param>
*/
public sealed record TreeRow(StyledLine Text, string Highlight);
