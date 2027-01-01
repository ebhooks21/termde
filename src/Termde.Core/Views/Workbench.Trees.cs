/**
* Workbench.Trees.cs
* Author: Eric Hooks, 2026
* Purpose: The workbench's tree views: trees open in the panels, each item's children asked of
* the tree's provider each time the item is expanded and kept until then, the rows the tree
* takes as expanded, the selection that the keys and the mouse move and the tree commands
* open, expand, and collapse, revealing an item, and laying out the rows that fit for the
* snapshot.
*/

using Termde.Sdk.Views;

namespace Termde.Core.Views;

public sealed partial class Workbench
{
    /** <summary>The cells each level of a tree indents its items.</summary> */
    private const int TreeIndent = 2;

    /** <summary>The mark before an expandable item that is collapsed: a chevron, a triangle, or a plus.</summary> */
    private static readonly Icon CollapsedMark = new("\uF460", "▸", "+");

    /** <summary>The mark before an expanded item: a chevron, a triangle, or a minus.</summary> */
    private static readonly Icon ExpandedMark = new("\uF47C", "▾", "-");

    /** <inheritdoc/> */
    public void OpenTreeView(WorkbenchRegion region, string id, string title, ITreeDataProvider provider, string emptyText)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(emptyText);
        if (region is not (WorkbenchRegion.SidePanel or WorkbenchRegion.BottomPanel))
        {
            throw new ArgumentException($"Trees are shown in the panels, not the {region}.", nameof(region));
        }

        // The same tree comes to the top as it was
        List<OpenView> views = _views[region];
        int index = views.FindIndex(view => view.Id == id);
        if (index >= 0 && views[index] is TreeOpenView open && ReferenceEquals(open.Provider, provider))
        {
            views.RemoveAt(index);
            open.Title = title;
            open.EmptyText = emptyText;
            views.Add(open);
            Publish();
            return;
        }

        if (index >= 0)
        {
            Remove(views, index);
        }

        TreeOpenView tree = new(region, id, title, provider, emptyText);
        views.Add(tree);
        Publish();
        _ = LoadChildrenAsync(tree, tree.Root);
    }

    /** <inheritdoc/> */
    public bool RefreshTree(WorkbenchRegion region, string id, string? itemId)
    {
        if (FindTree(region, id) is not { } tree)
        {
            return false;
        }

        TreeNode? node = itemId is null ? tree.Root : tree.Nodes.GetValueOrDefault(itemId);
        if (node is null)
        {
            return false;
        }

        // One out of sight is asked when it is next expanded. One still being asked for the first
        // time is asked again: the answer under way may be older than what changed
        if (node == tree.Root || (node.Expanded && IsShown(tree, node)))
        {
            _ = LoadChildrenAsync(tree, node);
        }

        return true;
    }

    /**
    * <summary>
    * Draws a tree again, as how its items look (<see cref="ITreeDataProvider.Decorate"/>) changed.
    * </summary>
    * <param name="region">The panel it is in.</param>
    * <param name="id">Its id.</param>
    */
    public void RedrawTree(WorkbenchRegion region, string id)
    {
        if (FindTree(region, id) is not null)
        {
            Publish();
        }
    }

    /**
    * <summary>
    * Changes what a tree says while it has no items.
    * </summary>
    * <param name="region">The panel it is in.</param>
    * <param name="id">Its id.</param>
    * <param name="text">What it says.</param>
    */
    public void SetTreeEmptyText(WorkbenchRegion region, string id, string text)
    {
        if (FindTree(region, id) is { } tree && tree.EmptyText != text)
        {
            tree.EmptyText = text;
            Publish();
        }
    }

    /** <inheritdoc/> */
    public async Task<bool> RevealTreeItemAsync(WorkbenchRegion region, string id, IReadOnlyList<string> path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.Count == 0 || FindTree(region, id) is not { } tree)
        {
            return false;
        }

        TreeNode parent = tree.Root;
        Task? expanding = null;
        for (int index = 0; index < path.Count; index++)
        {
            // An item just expanded has its children asked for already
            if (expanding is not null && (parent.Children is null || Child(parent, path[index]) is null))
            {
                await expanding;
            }

            // Children the tree has may be older than the item: asked once more before giving up
            if (!tree.IsClosed && (parent.Children is null || Child(parent, path[index]) is null))
            {
                await LoadChildrenAsync(tree, parent);
            }

            if (cancellationToken.IsCancellationRequested || tree.IsClosed || !tree.Contains(parent) || Child(parent, path[index]) is not { } node)
            {
                return false;
            }

            if (index < path.Count - 1)
            {
                if (node.Item?.IsExpandable != true)
                {
                    return false;
                }

                expanding = node.Expanded ? null : ExpandNode(tree, node);
            }

            parent = node;
        }

        UpdateTreeRows(tree);
        SelectTreeRow(tree, parent.Row, center: true);
        Publish();
        return true;
    }

    /** <inheritdoc/> */
    public string? GetTreeSelection(WorkbenchRegion region, string id)
    {
        return FindTree(region, id)?.Selected?.Id;
    }

    /** <inheritdoc/> */
    public IReadOnlyList<string> GetExpandedTreeItems(WorkbenchRegion region, string id)
    {
        return FindTree(region, id) is { } tree
            ? [.. tree.Rows.Where(node => node.Expanded).Select(node => node.Id!).Concat(tree.WaitingToExpand)]
            : [];
    }

    /** <inheritdoc/> */
    public bool ExpandTreeItems(WorkbenchRegion region, string id, IEnumerable<string> itemIds)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (FindTree(region, id) is not { } tree)
        {
            return false;
        }

        bool expanded = false;
        foreach (string itemId in itemIds)
        {
            if (string.IsNullOrEmpty(itemId))
            {
                continue;
            }

            if (!tree.Nodes.TryGetValue(itemId, out TreeNode? node))
            {
                if (!tree.WaitingToExpand.Contains(itemId))
                {
                    tree.WaitingToExpand.Add(itemId);
                }
            }
            else if (node.Item?.IsExpandable == true && !node.Expanded)
            {
                // One out of sight is asked for its children when it comes into sight
                if (IsShown(tree, node))
                {
                    _ = ExpandNode(tree, node);
                }
                else
                {
                    node.Expanded = true;
                }

                expanded = true;
            }
        }

        if (expanded)
        {
            UpdateTreeRows(tree);
            Publish();
        }

        return true;
    }

    /** <inheritdoc/> */
    public bool MoveTreeSelection(ScrollUnit unit, int count)
    {
        if (FocusedTree() is not { } tree)
        {
            return false;
        }

        if (tree.Rows.Count == 0)
        {
            return true;
        }

        int last = tree.Rows.Count - 1;
        int current = tree.Selected?.Row ?? -1;
        int page = Math.Max(1, VisibleRows(tree.Region) - 1);
        long target = current < 0
            ? (unit == ScrollUnit.Document && count > 0 ? last : 0)
            : unit switch
            {
                ScrollUnit.Line => current + (long)count,
                ScrollUnit.Page => current + ((long)count * page),
                _ => count < 0 ? 0 : count > 0 ? last : current,
            };
        SelectTreeRow(tree, (int)Math.Clamp(target, 0, last), center: false);
        Publish();
        return true;
    }

    /** <inheritdoc/> */
    public bool ExpandTreeItem()
    {
        if (FocusedTree() is not { } tree)
        {
            return false;
        }

        if (tree.Selected is { Item.IsExpandable: true } node)
        {
            if (!node.Expanded)
            {
                _ = ExpandNode(tree, node);
                Publish();
            }
            else if (node.Children is [TreeNode first, ..])
            {
                SelectTreeRow(tree, first.Row, center: false);
                Publish();
            }
        }

        return true;
    }

    /** <inheritdoc/> */
    public bool CollapseTreeItem()
    {
        if (FocusedTree() is not { } tree)
        {
            return false;
        }

        if (tree.Selected is { } node)
        {
            if (node.Expanded)
            {
                CollapseNode(tree, node);
                Publish();
            }
            else if (node.Parent is { } parent && parent != tree.Root)
            {
                SelectTreeRow(tree, parent.Row, center: false);
                Publish();
            }
        }

        return true;
    }

    /** <inheritdoc/> */
    public bool OpenTreeItem(bool keepFocus)
    {
        if (FocusedTree() is not { } tree)
        {
            return false;
        }

        if (tree.Selected is { } node)
        {
            ActivateTreeNode(tree, node, keepFocus);
        }

        return true;
    }

    /** <inheritdoc/> */
    public bool CollapseTree()
    {
        if (FocusedTree() is not { } tree)
        {
            return false;
        }

        // The provider hears of each top-level item, which covers everything below it
        foreach (TreeNode top in tree.Root.Children ?? [])
        {
            if (top.Expanded)
            {
                tree.Provider.Collapsed(top.Id!);
            }
        }

        foreach (TreeNode node in tree.Nodes.Values)
        {
            node.Expanded = false;
        }

        tree.WaitingToExpand.Clear();

        TreeNode? selected = tree.Selected;
        while (selected?.Parent is { } parent && parent != tree.Root)
        {
            selected = parent;
        }

        tree.Selected = selected;
        UpdateTreeRows(tree);
        if (selected is not null)
        {
            SelectTreeRow(tree, selected.Row, center: false);
        }

        Publish();
        return true;
    }

    /**
    * <summary>
    * Handles a click in a panel that shows a tree: a click on an item selects it, and
    * expands or collapses it, or opens it keeping the focus in the tree.
    * </summary>
    * <param name="region">The panel clicked, which has the focus.</param>
    * <param name="column">The column clicked.</param>
    * <param name="row">The row clicked.</param>
    * <returns>True when the panel shows a tree and the click was on its rows' area.</returns>
    */
    private bool PressTree(WorkbenchRegion region, int column, int row)
    {
        CellRectangle content = _layout.Get(region).Content;
        if (_views[region] is not [.., TreeOpenView tree] || !content.Contains(column, row))
        {
            return false;
        }

        int index = tree.TopLine + row - content.Y;
        if (index < tree.Rows.Count)
        {
            TreeNode node = tree.Rows[index];
            tree.Selected = node;
            Publish();
            ActivateTreeNode(tree, node, keepFocus: true);
        }

        return true;
    }

    /**
    * <summary>
    * Handles a right click in a panel that shows a tree: the panel takes the focus, the item
    * clicked is selected, or none below the last, and the tree's context menu opens there.
    * </summary>
    * <param name="region">The panel clicked.</param>
    * <param name="column">The column clicked.</param>
    * <param name="row">The row clicked.</param>
    */
    private void PressTreeMenu(WorkbenchRegion region, int column, int row)
    {
        CellRectangle content = _layout.Get(region).Content;
        if (_views[region] is not [.., TreeOpenView tree] || !content.Contains(column, row))
        {
            return;
        }

        Focus(region);
        tree.Selected = tree.Rows.ElementAtOrDefault(tree.TopLine + row - content.Y);

        // Published first: the context keys say what the items' commands apply to
        Publish();
        OpenContextMenu(tree.Id, column, row);
    }

    /**
    * <summary>
    * Expands or collapses an item that can be expanded, or has the provider open one that
    * cannot, and publishes.
    * </summary>
    * <param name="tree">The tree.</param>
    * <param name="node">The item.</param>
    * <param name="keepFocus">Whether the focus stays in the tree when the item opens.</param>
    */
    private void ActivateTreeNode(TreeOpenView tree, TreeNode node, bool keepFocus)
    {
        if (node.Item is not { } item)
        {
            return;
        }

        if (!item.IsExpandable)
        {
            tree.Provider.Open(item, keepFocus);
            return;
        }

        if (node.Expanded)
        {
            CollapseNode(tree, node);
        }
        else
        {
            _ = ExpandNode(tree, node);
        }

        Publish();
    }

    /**
    * <summary>
    * Expands an item, showing the children it has, and asks the provider for them again, and
    * for the children of every expanded item below it that comes into sight, which may have
    * changed while they were out of it, or never been asked for: an item expanded while out
    * of sight (see <see cref="ExpandTreeItems"/>). The caller publishes.
    * </summary>
    * <param name="tree">The tree.</param>
    * <param name="node">The item.</param>
    * <returns>A task that completes when the item's own children are in the tree.</returns>
    */
    private Task ExpandNode(TreeOpenView tree, TreeNode node)
    {
        node.Expanded = true;
        UpdateTreeRows(tree);
        Task loading = LoadChildrenAsync(tree, node);
        Stack<TreeNode> below = new(node.Children ?? []);
        while (below.TryPop(out TreeNode? child))
        {
            if (child.Expanded)
            {
                _ = LoadChildrenAsync(tree, child);
                foreach (TreeNode grandchild in child.Children ?? [])
                {
                    below.Push(grandchild);
                }
            }
        }

        return loading;
    }

    /**
    * <summary>
    * Collapses an item and tells the provider its children are out of sight. The caller
    * publishes.
    * </summary>
    * <param name="tree">The tree.</param>
    * <param name="node">The item.</param>
    */
    private void CollapseNode(TreeOpenView tree, TreeNode node)
    {
        node.Expanded = false;
        tree.Provider.Collapsed(node.Id!);
        UpdateTreeRows(tree);
    }

    /**
    * <summary>
    * Asks the provider for an item's children, or the top-level items, and puts them in the
    * tree when they come, unless the answer to a later request came first, the item was
    * removed, or the view was closed. Then it publishes, and asks for the children of the
    * new items that were waiting to expand. An answer counts even when a later request is
    * under way, so an item asked about faster than its provider answers still changes.
    * </summary>
    * <param name="tree">The tree.</param>
    * <param name="node">The item, or the tree's root for the top-level items.</param>
    * <returns>A task that completes when the children are in the tree, or were dropped.</returns>
    */
    private async Task LoadChildrenAsync(TreeOpenView tree, TreeNode node)
    {
        if (tree.IsClosed)
        {
            return;
        }

        int load = ++node.Loads;
        IReadOnlyList<TreeItem>? items;
        try
        {
            items = await tree.Provider.GetChildrenAsync(node.Id, tree.Cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (load < node.Loaded || tree.IsClosed || !tree.Contains(node))
        {
            return;
        }

        node.Loaded = load;
        List<TreeNode> expanded = SetChildren(tree, node, items ?? []);
        UpdateTreeRows(tree);
        Publish();

        // Items that waited to expand: one out of sight is asked when it comes into sight
        foreach (TreeNode child in expanded)
        {
            if (IsShown(tree, child))
            {
                _ = LoadChildrenAsync(tree, child);
            }
        }
    }

    /**
    * <summary>
    * Puts an item's children in the tree, in the order given. An item it had already, by its
    * id, keeps its expansion and its own children; one no longer given is removed with
    * everything below it, the provider told when it was expanded. An item whose id is in the
    * tree already elsewhere is left out. A new item waiting to expand is expanded.
    * </summary>
    * <param name="tree">The tree.</param>
    * <param name="node">The item, or the tree's root.</param>
    * <param name="items">The children.</param>
    * <returns>The new items expanded because they were waiting to be, whose children nobody asked for yet.</returns>
    */
    private static List<TreeNode> SetChildren(TreeOpenView tree, TreeNode node, IReadOnlyList<TreeItem> items)
    {
        List<TreeNode> expanded = [];
        Dictionary<string, TreeNode> previous = new(StringComparer.Ordinal);
        foreach (TreeNode child in node.Children ?? [])
        {
            previous[child.Id!] = child;
        }

        List<TreeNode> children = new(items.Count);
        foreach (TreeItem item in items)
        {
            if (item is null || string.IsNullOrEmpty(item.Id))
            {
                continue;
            }

            if (previous.Remove(item.Id, out TreeNode? kept))
            {
                kept.Item = item;

                // A folder that became a file loses what was below it
                if (!item.IsExpandable && kept.Children is not null)
                {
                    Forget(tree, kept, includingNode: false);
                }

                children.Add(kept);
            }
            else if (!tree.Nodes.ContainsKey(item.Id))
            {
                TreeNode added = new(item, node);
                tree.Nodes[item.Id] = added;
                children.Add(added);

                // A waiting id is used up even by an item that cannot expand
                if (tree.WaitingToExpand.Remove(item.Id) && item.IsExpandable)
                {
                    added.Expanded = true;
                    expanded.Add(added);
                }
            }
        }

        foreach (TreeNode gone in previous.Values)
        {
            Forget(tree, gone, includingNode: true);
        }

        node.Children = children;
        return expanded;
    }

    /**
    * <summary>
    * Removes what is below an item from the tree, and the item too when asked, telling the
    * provider when it was expanded.
    * </summary>
    * <param name="tree">The tree.</param>
    * <param name="node">The item.</param>
    * <param name="includingNode">Whether the item itself goes.</param>
    */
    private static void Forget(TreeOpenView tree, TreeNode node, bool includingNode)
    {
        if (node.Expanded)
        {
            tree.Provider.Collapsed(node.Id!);
            node.Expanded = false;
        }

        Stack<TreeNode> below = new(node.Children ?? []);
        while (below.TryPop(out TreeNode? child))
        {
            tree.Nodes.Remove(child.Id!);
            foreach (TreeNode grandchild in child.Children ?? [])
            {
                below.Push(grandchild);
            }
        }

        node.Children = null;
        if (includingNode)
        {
            tree.Nodes.Remove(node.Id!);
        }
    }

    /**
    * <summary>
    * Works out the rows the tree takes as expanded, and keeps the selection on one: when the
    * selected item went out of sight, the item above it that is in sight is selected, and
    * when it was removed, the item now in its row. The top row stays where it was, as far as
    * the rows allow.
    * </summary>
    * <param name="tree">The tree.</param>
    */
    private void UpdateTreeRows(TreeOpenView tree)
    {
        int previous = tree.Selected?.Row ?? -1;
        tree.Rows.Clear();
        Stack<TreeNode> pending = new((tree.Root.Children ?? []).AsEnumerable().Reverse());
        while (pending.TryPop(out TreeNode? node))
        {
            node.Row = tree.Rows.Count;
            tree.Rows.Add(node);
            if (node.Expanded && node.Children is not null)
            {
                for (int index = node.Children.Count - 1; index >= 0; index--)
                {
                    pending.Push(node.Children[index]);
                }
            }
        }

        if (tree.Selected is { } selected)
        {
            if (!tree.Contains(selected))
            {
                tree.Selected = previous < 0 || tree.Rows.Count == 0 ? null : tree.Rows[Math.Min(previous, tree.Rows.Count - 1)];
            }
            else
            {
                while (!IsShown(tree, selected) && selected.Parent is { } parent && parent != tree.Root)
                {
                    selected = parent;
                }

                tree.Selected = selected;
            }
        }

        tree.TopLine = ClampTop(tree.TopLine, tree.Rows.Count, VisibleRows(tree.Region));
    }

    /**
    * <summary>
    * Selects a row of a tree and scrolls it into view: by as little as it takes, or to the
    * middle of the region.
    * </summary>
    * <param name="tree">The tree.</param>
    * <param name="row">The row, one of the tree's.</param>
    * <param name="center">True to put a row out of view in the middle.</param>
    */
    private void SelectTreeRow(TreeOpenView tree, int row, bool center)
    {
        tree.Selected = tree.Rows[row];
        int rows = Math.Max(1, VisibleRows(tree.Region));
        if (row < tree.TopLine || row >= tree.TopLine + rows)
        {
            int top = center ? row - (rows / 2) : row < tree.TopLine ? row : row - rows + 1;
            tree.TopLine = ClampTop(top, tree.Rows.Count, rows);
        }
    }

    /**
    * <summary>
    * Keeps a view's top row between the first and the one that puts its last row at the
    * bottom of the region.
    * </summary>
    * <param name="top">The top row wanted.</param>
    * <param name="count">The view's rows.</param>
    * <param name="rows">The rows the region shows.</param>
    * <returns>The top row allowed.</returns>
    */
    private static int ClampTop(int top, int count, int rows)
    {
        return Math.Clamp(top, 0, Math.Max(0, count - Math.Max(1, rows)));
    }

    /**
    * <summary>
    * Whether an item of a tree is in its rows: it is in the tree and every item above it is
    * expanded.
    * </summary>
    * <param name="tree">The tree.</param>
    * <param name="node">The item.</param>
    * <returns>True when it is.</returns>
    */
    private static bool IsShown(TreeOpenView tree, TreeNode node)
    {
        if (node == tree.Root || !tree.Contains(node))
        {
            return false;
        }

        for (TreeNode? parent = node.Parent; parent is not null && parent != tree.Root; parent = parent.Parent)
        {
            if (!parent.Expanded)
            {
                return false;
            }
        }

        return true;
    }

    /**
    * <summary>
    * Finds a child of an item by its id.
    * </summary>
    * <param name="parent">The item.</param>
    * <param name="id">The child's id.</param>
    * <returns>The child; null when the item has no such child.</returns>
    */
    private static TreeNode? Child(TreeNode parent, string id)
    {
        return parent.Children?.Find(child => child.Id == id);
    }

    /**
    * <summary>
    * Finds a tree open in a region, whether it is on top or not.
    * </summary>
    * <param name="region">The region.</param>
    * <param name="id">The view's id.</param>
    * <returns>The tree; null when none with that id is open there.</returns>
    */
    private TreeOpenView? FindTree(WorkbenchRegion region, string id)
    {
        return _views.TryGetValue(region, out List<OpenView>? views) ? views.Find(view => view.Id == id) as TreeOpenView : null;
    }

    /**
    * <summary>
    * The tree on top of the region with the focus, while no menu or dialog has the keyboard.
    * </summary>
    * <returns>The tree; null when that region does not show one.</returns>
    */
    private TreeOpenView? FocusedTree()
    {
        return !IsMenuOpen && !IsDialogOpen && _views.TryGetValue(_focus, out List<OpenView>? views) && views is [.., TreeOpenView tree] ? tree : null;
    }

    /**
    * <summary>
    * Lays out the rows of a tree that fit in its region, the selected one highlighted, or its
    * empty text when it has no items.
    * </summary>
    * <param name="tree">The tree.</param>
    * <param name="region">Its region.</param>
    * <returns>The snapshot of the view.</returns>
    */
    private TreeView BuildTree(TreeOpenView tree, WorkbenchRegion region)
    {
        CellRectangle content = _layout.Get(region).Content;
        IconStyle style = CurrentIconStyle();
        string selection = _focus == region ? StyleTokens.TreeSelected : StyleTokens.TreeSelectedInactive;
        List<TreeRow> rows = [];
        int end = Math.Min(tree.Rows.Count, tree.TopLine + content.Height);
        for (int index = tree.TopLine; index < end; index++)
        {
            TreeNode node = tree.Rows[index];
            rows.Add(new TreeRow(TreeRowText(node, tree.Provider.Decorate(node.Item!), style, content.Width), node == tree.Selected ? selection : StyleTokens.Default));
        }

        if (tree.Rows.Count == 0 && tree.Root.Children is not null && tree.EmptyText.Length > 0 && content.Height > 0)
        {
            rows.Add(new TreeRow(StyledLine.Plain(Cut(Printable(tree.EmptyText), content.Width), StyleTokens.Muted), StyleTokens.Default));
        }

        return new TreeView(tree.Id, tree.Title, tree.Rows.Count, tree.TopLine, rows, tree.Selected?.Row ?? -1);
    }

    /**
    * <summary>
    * Makes an item's row: its indent, its expansion mark (a space for an item that cannot
    * be expanded, so the labels line up), its icon when it has one in the style, and its
    * label, cut to fit.
    * </summary>
    * <param name="node">The item.</param>
    * <param name="decoration">How it looks for the time being; null for as it was given.</param>
    * <param name="style">The icon style.</param>
    * <param name="width">The cells of the row.</param>
    * <returns>The row's text.</returns>
    */
    private static StyledLine TreeRowText(TreeNode node, TreeItemDecoration? decoration, IconStyle style, int width)
    {
        TreeItem item = node.Item!;
        string mark = item.IsExpandable ? (node.Expanded ? ExpandedMark : CollapsedMark).Get(style) : " ";
        string prefix = new string(' ', TreeIndent * node.Depth) + mark + " ";
        Icon? icon = node.Expanded && item.ExpandedIcon is not null ? item.ExpandedIcon : item.Icon;
        string glyph = icon?.Get(style) ?? string.Empty;
        string iconText = glyph.Length > 0 ? glyph + " " : string.Empty;
        string token = decoration?.LabelToken ?? item.LabelToken;
        string end = decoration?.Mark is { Length: > 0 } letter && width > Measure(prefix) + Measure(iconText) + Measure(letter) + 1 ? letter : string.Empty;
        int room = width - Measure(prefix) - Measure(iconText) - (end.Length > 0 ? Measure(end) + 1 : 0);
        string label = Cut(Printable(item.Label), room);
        List<StyledSpan> spans = [new StyledSpan(prefix, StyleTokens.Tree)];
        if (iconText.Length > 0)
        {
            spans.Add(new StyledSpan(iconText, item.IconToken ?? token));
        }

        if (label.Length > 0)
        {
            spans.Add(new StyledSpan(label, token));
        }

        if (end.Length > 0)
        {
            spans.Add(new StyledSpan(new string(' ', room - Measure(label) + 1), StyleTokens.Tree));
            spans.Add(new StyledSpan(end, token));
        }

        return new StyledLine(spans);
    }

    /**
    * <summary>
    * A tree open in a panel: its items as far as they were asked for, which are expanded,
    * the rows they take, the selection, and the top row.
    * </summary>
    * <param name="region">The panel.</param>
    * <param name="id">Identifies the view.</param>
    * <param name="title">Its title.</param>
    * <param name="provider">Gives its items.</param>
    * <param name="emptyText">Shown when it has no items.</param>
    */
    private sealed class TreeOpenView(WorkbenchRegion region, string id, string title, ITreeDataProvider provider, string emptyText) : OpenView, IDisposable
    {
        /** <inheritdoc/> */
        public override string Id { get; } = id;

        /** <summary>The panel it is open in.</summary> */
        public WorkbenchRegion Region { get; } = region;

        /** <summary>Its title.</summary> */
        public string Title { get; set; } = title;

        /** <summary>Gives its items.</summary> */
        public ITreeDataProvider Provider { get; } = provider;

        /** <summary>Shown when it has no items.</summary> */
        public string EmptyText { get; set; } = emptyText;

        /** <summary>Holds the top-level items as its children; always expanded, and never a row.</summary> */
        public TreeNode Root { get; } = new(null, null) { Expanded = true };

        /** <summary>Every item asked for and still in the tree, by id.</summary> */
        public Dictionary<string, TreeNode> Nodes { get; } = new(StringComparer.Ordinal);

        /** <summary>The items in sight, in the order of their rows.</summary> */
        public List<TreeNode> Rows { get; } = [];

        /** <summary>The ids of items to expand when the provider gives them, in the order asked.</summary> */
        public List<string> WaitingToExpand { get; } = [];

        /** <summary>The selected item, always one in sight; null when none is.</summary> */
        public TreeNode? Selected { get; set; }

        /** <summary>The zero-based row shown at the top.</summary> */
        public int TopLine { get; set; }

        /** <summary>Canceled when the view closes, which stops the provider's requests.</summary> */
        public CancellationTokenSource Cancellation { get; } = new();

        /** <summary>Whether the view was closed.</summary> */
        public bool IsClosed { get; private set; }

        /**
        * <summary>
        * Whether an item is still in the tree: the root, or an item that was not removed.
        * </summary>
        * <param name="node">The item.</param>
        * <returns>True when it is.</returns>
        */
        public bool Contains(TreeNode node)
        {
            return node == Root || (node.Id is { } nodeId && Nodes.TryGetValue(nodeId, out TreeNode? found) && found == node);
        }

        /** <summary>Closes the view, canceling the provider's requests.</summary> */
        public void Dispose()
        {
            if (!IsClosed)
            {
                IsClosed = true;
                Cancellation.Cancel();
                Cancellation.Dispose();
            }
        }
    }

    /**
    * <summary>
    * An item of a tree as the tree keeps it.
    * </summary>
    * <param name="item">The provider's item; null for the root.</param>
    * <param name="parent">The item it is a child of; null for the root.</param>
    */
    private sealed class TreeNode(TreeItem? item, TreeNode? parent)
    {
        /** <summary>The provider's item, as last given; null for the root.</summary> */
        public TreeItem? Item { get; set; } = item;

        /** <summary>The item's id; null for the root.</summary> */
        public string? Id => Item?.Id;

        /** <summary>The item it is a child of; null for the root.</summary> */
        public TreeNode? Parent { get; } = parent;

        /** <summary>How deep it is: 0 for a top-level item, -1 for the root.</summary> */
        public int Depth { get; } = parent is null ? -1 : parent.Depth + 1;

        /** <summary>Its children as last given; null until they are.</summary> */
        public List<TreeNode>? Children { get; set; }

        /** <summary>Whether it is expanded.</summary> */
        public bool Expanded { get; set; }

        /** <summary>Its row among the tree's rows, while it is in sight.</summary> */
        public int Row { get; set; } = -1;

        /** <summary>Counts the requests for its children, to tell a later one's answer from an earlier one's.</summary> */
        public int Loads { get; set; }

        /** <summary>The request whose answer its children are; an answer to an earlier one is dropped.</summary> */
        public int Loaded { get; set; }
    }
}
