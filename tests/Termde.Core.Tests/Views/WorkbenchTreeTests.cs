/**
* WorkbenchTreeTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the tree views of the workbench and the tree commands: the rows a tree
* takes, laid out with their indent, marks, icons, and labels, the selection the keys move
* and keep in view, expanding and collapsing, opening items, children asked for each time
* an item is expanded with only the latest answer kept, refreshing, revealing an item, the
* mouse, and the context key.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Commands;
using Termde.Core.Configuration;
using Termde.Core.Context;
using Termde.Core.Events;
using Termde.Core.Keymaps;
using Termde.Core.Notifications;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Input;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Views;

/**
* <summary>
* Tests for the tree views of <see cref="Workbench"/> and <see cref="TreeCommands"/>.
* </summary>
*/
public sealed class WorkbenchTreeTests : IDisposable
{
    /** <summary>The tree's id in the tests.</summary> */
    private const string TreeId = "files";

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The context keys.</summary> */
    private readonly ContextKeys _context;

    /** <summary>The settings, for the icon style.</summary> */
    private readonly Settings _settings = new();

    /** <summary>Presses keys.</summary> */
    private readonly KeyInput _keys;

    /** <summary>The loop and the synchronization context the workbench's awaits come back to.</summary> */
    private readonly TestEditorLoop _loop = new();

    /** <summary>The workbench under test, in an 80 by 24 window.</summary> */
    private readonly Workbench _workbench;

    /** <summary>The tree's items.</summary> */
    private readonly FakeProvider _provider = new();

    /**
    * <summary>
    * Creates the workbench with the layout and tree commands and their default bindings, in
    * an 80 by 24 window, and a provider with a folder "src" (holding "a.cs" and a folder
    * "sub" with "deep.txt"), an empty folder "empty", and a file "README.md".
    * </summary>
    */
    public WorkbenchTreeTests()
    {
        FakeTimeProvider time = new();
        _context = new ContextKeys(_events);
        NotificationService notifications = new(_events, time, NullLogger<NotificationService>.Instance);
        CommandRegistry registry = new();
        Keymap keymap = new(registry, _events, NullLogger<Keymap>.Instance);
        CommandDispatcher dispatcher = new(registry, _context, notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(keymap, dispatcher, _context, _events, new Settings(), NullLogger<KeyInput>.Instance);
        _workbench = new Workbench(_loop, _events, _context, notifications, keymap, registry, dispatcher, new ThemeService([new WorkbenchThemeTokens()], _events), _settings, new ConfigurationFiles("/config.toml", "/workspace", "/home"), time);
        LayoutCommands layout = new(_workbench);
        TreeCommands trees = new(_workbench);
        foreach (CommandDefinition command in layout.GetCommands().Concat(trees.GetCommands()))
        {
            registry.Register(command);
        }

        keymap.SetLayer(KeymapLayer.Default, [.. layout.GetKeyBindings(), .. trees.GetKeyBindings()]);
        keymap.SetLayer(KeymapLayer.Preset, trees.GetKeyBindings(KeymapPresets.Vim));
        _provider.Add(null, Folder("src"), Folder("empty"), File("README.md"));
        _provider.Add("src", Folder("src/sub"), File("src/a.cs"));
        _provider.Add("src/sub", File("src/sub/deep.txt"));
        _loop.Run(() => _workbench.SetWindowSize(80, 24));
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _workbench.Dispose();
    }

    /**
    * <summary>
    * A tree shows its top-level items once its provider gives them, folders with a mark, all
    * labels lined up, nothing selected; the context key says when its panel has the focus.
    * Trees go in the panels only.
    * </summary>
    */
    [Fact]
    public void ATreeShowsItsTopLevelItems()
    {
        Open();
        TreeView view = Tree();
        Assert.Equal(TreeId, view.Id);
        Assert.Equal("Files", view.Title);
        Assert.Equal(["▸ src", "▸ empty", "  README.md"], Rows(view));
        Assert.Equal(-1, view.SelectedLine);
        Assert.All(view.Rows, row => Assert.Equal(StyleTokens.Default, row.Highlight));
        Assert.Equal([null], _provider.Asked);
        Assert.Equal(false, _context.GetValue(Workbench.TreeFocusKey));

        _loop.Run(() => _workbench.Focus(WorkbenchRegion.SidePanel));
        Assert.Equal(true, _context.GetValue(Workbench.TreeFocusKey));
        Assert.Throws<ArgumentException>(() => _workbench.OpenTreeView(WorkbenchRegion.Editor, "x", "X", _provider, string.Empty));
    }

    /**
    * <summary>
    * The arrows move the selection, Right expands a folder and then selects its first child,
    * Left selects the parent and then collapses it, telling the provider; each expansion asks
    * for the children again. The selection is in reverse video while the tree has the focus,
    * and bold without it.
    * </summary>
    */
    [Fact]
    public void TheKeysMoveTheSelectionAndExpandAndCollapse()
    {
        Open();
        _loop.Run(() => _workbench.Focus(WorkbenchRegion.SidePanel));
        Press("down");
        Assert.Equal(0, Tree().SelectedLine);
        Assert.Equal(StyleTokens.TreeSelected, Tree().Rows[0].Highlight);
        Assert.Equal("src", _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, TreeId));

        Press("right");
        Assert.Equal(["▾ src", "  ▸ sub", "    a.cs", "▸ empty", "  README.md"], Rows(Tree()));
        Assert.Equal([null, "src"], _provider.Asked);
        Press("right");
        Assert.Equal("src/sub", _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, TreeId));
        Press("right");
        Press("down");
        Assert.Equal(["▾ src", "  ▾ sub", "      deep.txt", "    a.cs", "▸ empty", "  README.md"], Rows(Tree()));
        Assert.Equal("src/sub/deep.txt", _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, TreeId));

        // Left on a file selects its folder, then collapses it
        Press("left");
        Assert.Equal("src/sub", _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, TreeId));
        Press("left");
        Assert.Equal(["src/sub"], _provider.Collapsed);
        Assert.Equal(["▾ src", "  ▸ sub", "    a.cs", "▸ empty", "  README.md"], Rows(Tree()));

        // Collapsing the folder above keeps what was expanded below it, and asks again for it when it comes back into sight
        Press("right");
        Press("up");
        Press("left");
        Assert.Equal(["▸ src", "▸ empty", "  README.md"], Rows(Tree()));
        _provider.Asked.Clear();
        Press("right");
        Assert.Equal(["src", "src/sub"], _provider.Asked);
        Assert.Equal(["▾ src", "  ▾ sub", "      deep.txt", "    a.cs", "▸ empty", "  README.md"], Rows(Tree()));

        _loop.Run(() => _workbench.Focus(WorkbenchRegion.Editor));
        Assert.Equal(StyleTokens.TreeSelectedInactive, Tree().Rows[0].Highlight);
        Assert.Equal(false, _context.GetValue(Workbench.TreeFocusKey));
    }

    /**
    * <summary>
    * In the Vim preset h, j, k, l, g g, and G move in a tree as the arrows, Home, and End do;
    * the standard one has none of them.
    * </summary>
    */
    [Fact]
    public void VimsKeysMoveInATree()
    {
        Assert.Empty(new TreeCommands(_workbench).GetKeyBindings(KeymapPresets.Standard));
        Open();
        _loop.Run(() => _workbench.Focus(WorkbenchRegion.SidePanel));

        Press("j");
        Press("l");
        Press("j");
        Press("j");
        Assert.Equal("src/a.cs", _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, TreeId));
        Press("k");
        Assert.Equal("src/sub", _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, TreeId));
        Press("G");
        Assert.Equal("README.md", _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, TreeId));
        Press("g");
        Press("g");
        Assert.Equal("src", _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, TreeId));
        Press("h");
        Assert.Equal(["▸ src", "▸ empty", "  README.md"], Rows(Tree()));
    }

    /**
    * <summary>
    * Enter and Space open a file through the provider, Enter letting the focus go and Space
    * keeping it; on a folder they expand and collapse it. An empty folder expands to nothing.
    * Collapse All collapses everything, selecting the top-level item the selection was under.
    * </summary>
    */
    [Fact]
    public void EnterAndSpaceOpenItems()
    {
        Open();
        _loop.Run(() => _workbench.Focus(WorkbenchRegion.SidePanel));
        Press("end");
        Press("enter");
        Press("space");
        Assert.Equal([("README.md", false), ("README.md", true)], _provider.Opened);

        Press("home");
        Press("enter");
        Assert.Equal("▾ src", Rows(Tree())[0]);
        Press("space");
        Assert.Equal("▸ src", Rows(Tree())[0]);

        Press("down");
        Press("enter");
        Assert.Equal(["▸ src", "▾ empty", "  README.md"], Rows(Tree()));

        Press("home");
        Press("right");
        Press("right");
        Press("right");
        Press("right");
        Assert.Equal("src/sub/deep.txt", _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, TreeId));
        _loop.Run(() => Assert.True(_workbench.CollapseTree()));
        Assert.Equal(["▸ src", "▸ empty", "  README.md"], Rows(Tree()));
        Assert.Equal("src", _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, TreeId));
        Assert.Contains("src", _provider.Collapsed);
        Assert.Contains("empty", _provider.Collapsed);
    }

    /**
    * <summary>
    * A long tree shows the rows that fit: the selection pages and goes to either end, the
    * tree scrolling to keep it in view, while the wheel scrolls without moving it. A label
    * too long for the panel is cut.
    * </summary>
    */
    [Fact]
    public void ALongTreeScrollsWithTheSelection()
    {
        _provider.Add(null, [.. Enumerable.Range(0, 60).Select(index => File($"file {index:00} with a name too long for the panel"))]);
        Open();
        _loop.Run(() => _workbench.Focus(WorkbenchRegion.SidePanel));
        int rows = _workbench.Current.Layout.SidePanel.Content.Height;
        int width = _workbench.Current.Layout.SidePanel.Content.Width;
        Assert.Equal(rows, Tree().Rows.Count);
        Assert.Equal(60, Tree().LineCount);
        Assert.Equal(width, TextCells(Rows(Tree())[0]));
        Assert.EndsWith("…", Rows(Tree())[0]);

        Press("end");
        Assert.Equal(59, Tree().SelectedLine);
        Assert.Equal(60 - rows, Tree().TopLine);
        Press("home");
        Assert.Equal((0, 0), (Tree().SelectedLine, Tree().TopLine));
        Press("pagedown");
        Assert.Equal(rows - 1, Tree().SelectedLine);
        Assert.Equal(0, Tree().TopLine);
        Press("pagedown");
        Assert.Equal((2 * rows) - 2, Tree().SelectedLine);
        Assert.Equal(rows - 1, Tree().TopLine);
        Press("up");
        Press("pageup");
        Press("pageup");
        Press("pageup");
        Assert.Equal(0, Tree().SelectedLine);

        CellRectangle content = _workbench.Current.Layout.SidePanel.Content;
        _loop.Run(() => _workbench.HandleMouse(new MouseEvent(MouseAction.Press, MouseButton.WheelDown, content.X, content.Y, KeyModifiers.None)));
        Assert.Equal(3, Tree().TopLine);
        Assert.Equal(0, Tree().SelectedLine);
    }

    /**
    * <summary>
    * A click on a folder selects it and expands or collapses it, a click on a file opens it
    * keeping the focus, and a click below the rows only focuses the panel.
    * </summary>
    */
    [Fact]
    public void AClickSelectsAndOpens()
    {
        Open();
        CellRectangle content = _workbench.Current.Layout.SidePanel.Content;
        Click(content.X + 2, content.Y);
        Assert.Equal(WorkbenchRegion.SidePanel, _workbench.Current.Focus);
        Assert.Equal(["▾ src", "  ▸ sub", "    a.cs", "▸ empty", "  README.md"], Rows(Tree()));
        Assert.Equal(0, Tree().SelectedLine);

        Click(content.X + 6, content.Y + 2);
        Assert.Equal([("src/a.cs", true)], _provider.Opened);
        Assert.Equal(2, Tree().SelectedLine);

        Click(content.X + 1, content.Y);
        Assert.Equal(["▸ src", "▸ empty", "  README.md"], Rows(Tree()));
        Click(content.X + 1, content.Y + 10);
        Assert.Equal(0, Tree().SelectedLine);
        Assert.Single(_provider.Opened);
    }

    /**
    * <summary>
    * Children come when the provider gives them; an answer older than the one shown is
    * dropped, and a newer one is shown even while a later request is under way. Refreshing
    * an item asks again, also while it is asked for the first time, keeping what is expanded
    * and selected; an item removed takes the selection's row to the one now in it, and the
    * provider hears that an expanded one went. Refreshing a collapsed item asks nothing.
    * </summary>
    */
    [Fact]
    public void OlderChildrenDoNotReplaceNewerOnes()
    {
        Open();
        _loop.Run(() => _workbench.Focus(WorkbenchRegion.SidePanel));
        _provider.Holding = true;
        Press("down");
        Press("right");
        Assert.Equal(["▾ src", "▸ empty", "  README.md"], Rows(Tree()));
        _loop.Run(() => Assert.True(_workbench.RefreshTree(WorkbenchRegion.SidePanel, TreeId, "empty")));
        Assert.Single(_provider.Pending);

        // Asked again before the first answer, which may be older than what changed
        _loop.Run(() => Assert.True(_workbench.RefreshTree(WorkbenchRegion.SidePanel, TreeId, "src")));
        _loop.Run(() => Assert.True(_workbench.RefreshTree(WorkbenchRegion.SidePanel, TreeId, "src")));
        Assert.Equal(3, _provider.Pending.Count);

        // The second answer is shown while the third is awaited; the first, coming later, is not
        _loop.Run(() => _provider.Answer(1, Folder("src/sub"), File("src/new.cs")));
        Assert.Equal(["▾ src", "  ▸ sub", "    new.cs", "▸ empty", "  README.md"], Rows(Tree()));
        _loop.Run(() => _provider.Answer(0, File("src/old.cs")));
        Assert.Equal(["▾ src", "  ▸ sub", "    new.cs", "▸ empty", "  README.md"], Rows(Tree()));
        _loop.Run(() => _provider.Answer(2, Folder("src/sub"), File("src/newer.cs")));
        Assert.Equal(["▾ src", "  ▸ sub", "    newer.cs", "▸ empty", "  README.md"], Rows(Tree()));

        // The folder "sub" goes while expanded, with the selection on it
        _provider.Holding = false;
        Press("right");
        Press("right");
        Assert.Equal("src/sub", _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, TreeId));
        Assert.Equal(["▾ src", "  ▾ sub", "      deep.txt", "    newer.cs", "▸ empty", "  README.md"], Rows(Tree()));
        _provider.Add("src", File("src/new.cs"));
        _loop.Run(() => Assert.True(_workbench.RefreshTree(WorkbenchRegion.SidePanel, TreeId, "src")));
        Assert.Equal(["▾ src", "    new.cs", "▸ empty", "  README.md"], Rows(Tree()));
        Assert.Equal("src/new.cs", _workbench.GetTreeSelection(WorkbenchRegion.SidePanel, TreeId));
        Assert.Equal(["src/sub"], _provider.Collapsed);

        // The top-level items, with what is expanded kept
        _provider.Add(null, Folder("src"), File("LICENSE"));
        _loop.Run(() => Assert.True(_workbench.RefreshTree(WorkbenchRegion.SidePanel, TreeId, null)));
        Assert.Equal(["▾ src", "    new.cs", "  LICENSE"], Rows(Tree()));

        _loop.Run(() =>
        {
            Assert.False(_workbench.RefreshTree(WorkbenchRegion.SidePanel, TreeId, "src/sub"));
            Assert.False(_workbench.RefreshTree(WorkbenchRegion.SidePanel, "other", null));
        });
    }

    /**
    * <summary>
    * Revealing an item expands the tree down to it, asking for the children it needs, then
    * selects it and puts it in view, in the middle when it was out of view, without moving
    * the focus. A path that leads nowhere gives false.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task RevealingAnItemExpandsDownToIt()
    {
        _provider.Add("src/sub", [.. Enumerable.Range(0, 40).Select(index => File($"src/sub/f{index:00}"))]);
        Open();
        Task<bool> found = null!;
        _loop.Run(() => found = _workbench.RevealTreeItemAsync(WorkbenchRegion.SidePanel, TreeId, ["src", "src/sub", "src/sub/f30"], TestContext.Current.CancellationToken));
        Assert.True(await found);
        TreeView view = Tree();
        Assert.Equal(32, view.SelectedLine);
        Assert.Equal("      f30", view.Rows[view.SelectedLine - view.TopLine].Text.Text);
        Assert.Equal(32 - (_workbench.Current.Layout.SidePanel.Content.Height / 2), view.TopLine);
        Assert.Equal(StyleTokens.TreeSelectedInactive, view.Rows[view.SelectedLine - view.TopLine].Highlight);
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);

        _loop.Run(() => found = _workbench.RevealTreeItemAsync(WorkbenchRegion.SidePanel, TreeId, ["src", "src/none"], TestContext.Current.CancellationToken));
        Assert.False(await found);
        _loop.Run(() => found = _workbench.RevealTreeItemAsync(WorkbenchRegion.SidePanel, TreeId, ["README.md", "x"], TestContext.Current.CancellationToken));
        Assert.False(await found);
    }

    /**
    * <summary>
    * The expanded items in sight are given from the top, then the ids still waiting.
    * Expanding by ids expands an item the tree has at once and one it has not yet when its
    * parent's children come, so a folder and one below it come back in one go, without the
    * selection or the focus moving; a file is not expanded. Collapse All forgets the waiting
    * ids. An item out of sight is expanded without being asked about, and shows expanded,
    * asked about, when its parent is expanded. A tree that is not open gives nothing.
    * </summary>
    */
    [Fact]
    public void ExpandedItemsAreGivenAndExpandedAgain()
    {
        Open();
        Assert.Empty(Expanded());
        _loop.Run(() => Assert.True(_workbench.ExpandTreeItems(WorkbenchRegion.SidePanel, TreeId, ["src/sub", "src", "README.md", "gone"])));
        Assert.Equal(["▾ src", "  ▾ sub", "      deep.txt", "    a.cs", "▸ empty", "  README.md"], Rows(Tree()));
        Assert.Equal(["src", "src/sub", "gone"], Expanded());
        Assert.Equal(-1, Tree().SelectedLine);
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);

        _loop.Run(() =>
        {
            _workbench.Focus(WorkbenchRegion.SidePanel);
            _workbench.CollapseTree();
        });
        Assert.Equal(["▸ src", "▸ empty", "  README.md"], Rows(Tree()));
        Assert.Empty(Expanded());

        // "sub" is out of sight under "src": expanded, but asked about only once in sight
        _provider.Asked.Clear();
        _loop.Run(() => _workbench.ExpandTreeItems(WorkbenchRegion.SidePanel, TreeId, ["src/sub"]));
        Assert.Equal(["▸ src", "▸ empty", "  README.md"], Rows(Tree()));
        Assert.Empty(_provider.Asked);
        _loop.Run(() => _workbench.ExpandTreeItems(WorkbenchRegion.SidePanel, TreeId, ["src"]));
        Assert.Equal(["src", "src/sub"], _provider.Asked);
        Assert.Equal(["▾ src", "  ▾ sub", "      deep.txt", "    a.cs", "▸ empty", "  README.md"], Rows(Tree()));

        _loop.Run(() =>
        {
            Assert.False(_workbench.ExpandTreeItems(WorkbenchRegion.SidePanel, "other", ["src"]));
            Assert.Empty(_workbench.GetExpandedTreeItems(WorkbenchRegion.SidePanel, "other"));
        });
    }

    /**
    * <summary>
    * Ids expanded before the tree has its items wait for them: one that comes as a folder is
    * expanded and asked about, one that comes as a file is forgotten, and the folder's own
    * children show once they come.
    * </summary>
    */
    [Fact]
    public void ItemsWaitToExpandUntilTheyCome()
    {
        _provider.Holding = true;
        Open();
        _loop.Run(() => _workbench.ExpandTreeItems(WorkbenchRegion.SidePanel, TreeId, ["README.md", "src"]));
        Assert.Equal(["README.md", "src"], Expanded());

        _loop.Run(() => _provider.Answer(0, Folder("src"), File("README.md")));
        Assert.Equal([null, "src"], _provider.Asked);
        Assert.Equal(["▾ src", "  README.md"], Rows(Tree()));
        Assert.Equal(["src"], Expanded());

        _loop.Run(() => _provider.Answer(1, File("src/a.cs")));
        Assert.Equal(["▾ src", "    a.cs", "  README.md"], Rows(Tree()));
    }

    /**
    * <summary>
    * Items' icons follow the icon style, an expanded folder's its own; marks are chevrons
    * with Nerd Font glyphs and plus and minus in ASCII; a style without a glyph shows no
    * icon. A tree without items says its empty text. Opening the same tree again keeps it
    * as it was; one with another provider replaces it.
    * </summary>
    */
    [Fact]
    public void IconsMarksAndAnEmptyTree()
    {
        Icon folder = new("\uF07B", "f", "F");
        Icon open = new("\uF07C", "o", "O");
        Icon file = new("\uE64E", string.Empty, string.Empty);
        _provider.Add(null, new TreeItem("src", "src") { IsExpandable = true, Icon = folder, ExpandedIcon = open }, new TreeItem("a", "a") { Icon = file });
        _provider.Add("src", []);
        Open();
        Assert.Equal(["▸ f src", "  a"], Rows(Tree()));

        SetIconStyle("nerd-font");
        Assert.Equal(["\uF460 \uF07B src", "  \uE64E a"], Rows(Tree()));
        _loop.Run(() => _workbench.Focus(WorkbenchRegion.SidePanel));
        Press("down");
        Press("right");
        Assert.Equal(["\uF47C \uF07C src", "  \uE64E a"], Rows(Tree()));
        SetIconStyle("ascii");
        Assert.Equal(["- O src", "  a"], Rows(Tree()));

        _loop.Run(() => _workbench.OpenTreeView(WorkbenchRegion.SidePanel, TreeId, "Again", _provider, "Nothing here."));
        Assert.Equal(["- O src", "  a"], Rows(Tree()));
        Assert.Equal("Again", Tree().Title);

        FakeProvider empty = new();
        _loop.Run(() => _workbench.OpenTreeView(WorkbenchRegion.SidePanel, TreeId, "Empty", empty, "Nothing here."));
        Assert.Equal(["Nothing here."], Rows(Tree()));
        Assert.Equal(StyleTokens.Muted, Assert.Single(Tree().Rows[0].Text.Spans).Style);
        Assert.Equal(0, Tree().LineCount);
    }

    /**
    * <summary>
    * Opens the test tree in the side panel and runs what that posts.
    * </summary>
    */
    private void Open()
    {
        _loop.Run(() => _workbench.OpenTreeView(WorkbenchRegion.SidePanel, TreeId, "Files", _provider, "The folder is empty."));
    }

    /**
    * <summary>
    * The tree the side panel shows.
    * </summary>
    * <returns>The tree.</returns>
    */
    private TreeView Tree()
    {
        return Assert.IsType<TreeView>(_workbench.Current.SidePanel.ActiveView);
    }

    /**
    * <summary>
    * The test tree's expanded items, and those waiting to be.
    * </summary>
    * <returns>Their ids.</returns>
    */
    private IReadOnlyList<string> Expanded()
    {
        return _workbench.GetExpandedTreeItems(WorkbenchRegion.SidePanel, TreeId);
    }

    /**
    * <summary>
    * The text of a tree's rows.
    * </summary>
    * <param name="view">The tree.</param>
    * <returns>Each row's text.</returns>
    */
    private static string[] Rows(TreeView view)
    {
        return [.. view.Rows.Select(row => row.Text.Text)];
    }

    /**
    * <summary>
    * Presses a key, and runs what it posts.
    * </summary>
    * <param name="key">The key, such as "ctrl+s".</param>
    */
    private void Press(string key)
    {
        _loop.Run(() => _keys.Press(KeyChord.Parse(key)));
    }

    /**
    * <summary>
    * Clicks a cell with the left button, and runs what that posts.
    * </summary>
    * <param name="column">The cell's column.</param>
    * <param name="row">The cell's row.</param>
    */
    private void Click(int column, int row)
    {
        _loop.Run(() =>
        {
            _workbench.HandleMouse(new MouseEvent(MouseAction.Press, MouseButton.Left, column, row, KeyModifiers.None));
            _workbench.HandleMouse(new MouseEvent(MouseAction.Release, MouseButton.Left, column, row, KeyModifiers.None));
        });
    }

    /**
    * <summary>
    * Sets the icon style, as a configuration file would.
    * </summary>
    * <param name="value">The setting's value.</param>
    */
    private void SetIconStyle(string value)
    {
        _loop.Run(() =>
        {
            _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [WorkbenchSettings.IconStyleSetting.Key] = value });
            _events.Publish(new ConfigurationChanged([WorkbenchSettings.IconStyleSetting.Key]));
        });
    }

    /**
    * <summary>
    * Measures text in cells.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The cells.</returns>
    */
    private static int TextCells(string text)
    {
        return Termde.Core.Text.TextCells.GetLineWidth(text, 1);
    }

    /**
    * <summary>
    * Makes a folder item, labeled with the last part of its id.
    * </summary>
    * <param name="id">Its id, a path.</param>
    * <returns>The item.</returns>
    */
    private static TreeItem Folder(string id)
    {
        return new TreeItem(id, id[(id.LastIndexOf('/') + 1)..]) { IsExpandable = true };
    }

    /**
    * <summary>
    * Makes a file item, labeled with the last part of its id.
    * </summary>
    * <param name="id">Its id, a path.</param>
    * <returns>The item.</returns>
    */
    private static TreeItem File(string id)
    {
        return new TreeItem(id, id[(id.LastIndexOf('/') + 1)..]);
    }

    /**
    * <summary>
    * A provider whose items the test sets, which records what it is asked and told, and can
    * hold its answers until the test gives them.
    * </summary>
    */
    private sealed class FakeProvider : ITreeDataProvider
    {
        /** <summary>The children of each item, by its id; "" for the top-level items.</summary> */
        private readonly Dictionary<string, List<TreeItem>> _children = [];

        /** <summary>The ids asked for, in order; null for the top-level items.</summary> */
        public List<string?> Asked { get; } = [];

        /** <summary>The items opened, and whether the focus was to stay.</summary> */
        public List<(string Id, bool KeepFocus)> Opened { get; } = [];

        /** <summary>The ids the provider was told are collapsed.</summary> */
        public List<string> Collapsed { get; } = [];

        /** <summary>Whether answers wait for the test.</summary> */
        public bool Holding { get; set; }

        /** <summary>The answers waiting, in the order asked.</summary> */
        public List<TaskCompletionSource<IReadOnlyList<TreeItem>>> Pending { get; } = [];

        /**
        * <summary>
        * Sets an item's children.
        * </summary>
        * <param name="parentId">The item's id; null for the top-level items.</param>
        * <param name="items">The children.</param>
        */
        public void Add(string? parentId, params TreeItem[] items)
        {
            _children[parentId ?? string.Empty] = [.. items];
        }

        /**
        * <summary>
        * Gives a waiting answer.
        * </summary>
        * <param name="index">Which, in the order asked.</param>
        * <param name="items">The children.</param>
        */
        public void Answer(int index, params TreeItem[] items)
        {
            Pending[index].SetResult(items);
        }

        /** <inheritdoc/> */
        public Task<IReadOnlyList<TreeItem>> GetChildrenAsync(string? parentId, CancellationToken cancellationToken)
        {
            Asked.Add(parentId);
            if (Holding)
            {
                TaskCompletionSource<IReadOnlyList<TreeItem>> answer = new();
                Pending.Add(answer);
                return answer.Task;
            }

            return Task.FromResult<IReadOnlyList<TreeItem>>(_children.TryGetValue(parentId ?? string.Empty, out List<TreeItem>? items) ? [.. items] : []);
        }

        /** <inheritdoc/> */
        public void Open(TreeItem item, bool keepFocus)
        {
            Opened.Add((item.Id, keepFocus));
        }

        /** <inheritdoc/> */
        void ITreeDataProvider.Collapsed(string id)
        {
            Collapsed.Add(id);
        }
    }
}
