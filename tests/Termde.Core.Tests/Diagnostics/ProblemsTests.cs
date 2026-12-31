/**
* ProblemsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the problems found in files: how they move with edits, how the editor
* shows them, the list in the bottom panel, going from one to the next, and the status bar.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Buffers;
using Termde.Core.Commands;
using Termde.Core.Configuration;
using Termde.Core.Context;
using Termde.Core.Diagnostics;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.Keymaps;
using Termde.Core.Navigation;
using Termde.Core.Notifications;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Diagnostics;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Diagnostics;

/**
* <summary>
* Tests for <see cref="DiagnosticsService"/>, <see cref="ProblemsList"/>, and the problems part of <see cref="Editor"/>.
* </summary>
*/
public sealed class ProblemsTests : IDisposable
{
    /** <summary>The workspace's folder.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-problems-").FullName;

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The editor's loop, run by the test.</summary> */
    private readonly TestEditorLoop _loop = new();

    /** <summary>The settings.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The workbench.</summary> */
    private readonly Workbench _workbench;

    /** <summary>Opens files.</summary> */
    private readonly FileActions _files;

    /** <summary>Runs commands.</summary> */
    private readonly CommandDispatcher _dispatcher;

    /** <summary>The problems.</summary> */
    private readonly DiagnosticsService _diagnostics;

    /** <summary>The list.</summary> */
    private readonly ProblemsList _list;

    /** <summary>How often the problems were said to have changed.</summary> */
    private int _changes;

    /** <summary>Creates a workbench of 100 by 30 cells with the list's commands.</summary> */
    public ProblemsTests()
    {
        foreach (SettingDefinition setting in new ISettingContributor[] { new FileSettings(), new BufferSettings(), new EditorSettings(), new WorkbenchSettings() }.SelectMany(contributor => contributor.GetSettings()))
        {
            _settings.Register(setting);
        }

        FakeTimeProvider time = new();
        ContextKeys context = new(_events);
        NotificationService notifications = new(_events, time, NullLogger<NotificationService>.Instance);
        CommandRegistry registry = new();
        Keymap keymap = new(registry, _events, NullLogger<Keymap>.Instance);
        _dispatcher = new CommandDispatcher(registry, context, notifications, _events, NullLogger<CommandDispatcher>.Instance);
        ConfigurationFiles names = new("/config.toml", _folder, "/home/user");
        _workbench = new Workbench(_loop, _events, context, notifications, keymap, registry, _dispatcher, new ThemeService([new WorkbenchThemeTokens()], _events), _settings, names, time);
        _buffers = new BufferManager(_settings, notifications, _events, _loop, time, NullLogger<BufferManager>.Instance);
        _files = new FileActions(_buffers, _workbench, _workbench, notifications, names, _loop);
        _diagnostics = new DiagnosticsService(_buffers, _loop);
        _diagnostics.Changed += (_, _) => _changes++;
        _list = new ProblemsList(_diagnostics, _workbench, new PlaceHistory(_files, _workbench), names, _workbench, _events, _loop);
        foreach (CommandDefinition command in _list.GetCommands().Concat(new TreeCommands(_workbench).GetCommands()))
        {
            registry.Register(command);
        }

        _loop.Run(() => _workbench.SetWindowSize(100, 30));
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _list.Dispose();
        _diagnostics.Dispose();
        _workbench.Dispose();
        _buffers.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /** <summary>Problems move with the text around them, do not take in what is typed at their edges, and go when their text does.</summary> */
    [Fact]
    public void ProblemsMoveWithEdits()
    {
        Editor editor = Open("a.txt", "one two\nthree\n");
        Set("a", "a.txt", Error(0, 4, 0, 7, "two"), Error(1, 0, 1, 5, "three"), Error(1, 5, 1, 5, "end"));

        _loop.Run(() => editor.Buffer.Text.Insert(0, "x\n"));
        Assert.Equal(["1:4-1:7", "2:0-2:5", "2:5-2:5"], Places("a.txt"));

        _loop.Run(() => editor.Buffer.Text.Insert(6, "("));
        _loop.Run(() => editor.Buffer.Text.Insert(10, ")"));
        Assert.Equal("1:5-1:8", Places("a.txt")[0]);

        _loop.Run(() => editor.Buffer.Text.Insert(8, "oo"));
        Assert.Equal("1:5-1:10", Places("a.txt")[0]);

        _loop.Run(() => editor.Buffer.Text.Delete(6, 7));
        Assert.Equal(["end", "three"], _diagnostics.Get(PathOf("a.txt")).Select(problem => problem.Message).Order());
        Assert.Equal(_diagnostics.Get(PathOf("a.txt")), editor.Buffer.Diagnostics.Select(problem => problem.Diagnostic));
    }

    /** <summary>Each finder replaces only what it found; changes made together are told once, and none that changes nothing.</summary> */
    [Fact]
    public void FindersAreApart()
    {
        _loop.Run(() =>
        {
            _diagnostics.Replace("a", PathOf("a.txt"), [Error(0, 0, 0, 1, "a")]);
            _diagnostics.Replace("b", PathOf("a.txt"), [Error(0, 0, 0, 1, "b")]);
            _diagnostics.Replace("b", PathOf("b.txt"), [Warning(0, 0, 0, 1, "c")]);
        });
        Assert.Equal((1, 2, 1), (_changes, _diagnostics.Count(DiagnosticSeverity.Error), _diagnostics.Count(DiagnosticSeverity.Warning)));

        Set("a", "a.txt");
        Assert.Equal(["b"], _diagnostics.Get(PathOf("a.txt")).Select(problem => problem.Message));
        _loop.Run(() => _diagnostics.Clear("b"));
        Assert.Empty(_diagnostics.Files);
        Assert.Equal(3, _changes);

        Set("a", "a.txt");
        _loop.Run(() => _diagnostics.Clear("b"));
        Assert.Equal(3, _changes);
    }

    /** <summary>A file's problems are put where its text has room for them when it opens, and stay where they are when it closes.</summary> */
    [Fact]
    public void AFileKeepsItsProblems()
    {
        Set("a", "a.txt", Error(0, 1, 0, 90, "long"), Error(70, 3, 70, 4, "far"));
        Assert.Equal(["0:1-0:90", "70:3-70:4"], Places("a.txt"));

        Editor editor = Open("a.txt", "one\ntwo");
        Assert.Equal(["0:1-0:3", "1:3-1:3"], Places("a.txt"));
        _loop.Run(() => editor.Buffer.Text.Insert(0, "x"));
        _loop.Run(() => _buffers.Close(editor.Buffer, discardChanges: true));

        Assert.Equal(["0:2-0:4", "1:3-1:3"], Places("a.txt"));
        Assert.Empty(editor.Buffer.Diagnostics);
    }

    /** <summary>A file open through a symbolic link gets the problems found in it under its own name.</summary> */
    [Fact]
    public void ALinkedFileIsTheSame()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Links need rights there.");
        File.WriteAllText(PathOf("real.txt"), "one");
        File.CreateSymbolicLink(PathOf("link.txt"), PathOf("real.txt"));
        Editor? editor = null;
        _loop.Run(() => editor = _files.Open(PathOf("link.txt")));

        Set("a", "real.txt", Error(0, 0, 0, 1, "x"));

        Assert.Single(editor!.Buffer.Diagnostics);
        Assert.Equal([PathOf("link.txt")], _diagnostics.Files);
    }

    /** <summary>The gutter has the sign of the worst that starts on a line, and the text keeps its token under the mark of the worst it is in.</summary> */
    [Fact]
    public void TheEditorMarksProblems()
    {
        Editor editor = Open("a.txt", "one two\nthree\n\nfour");
        Set("a", "a.txt", Warning(0, 0, 0, 7, "w"), Error(0, 4, 0, 5, "e"), Error(0, 7, 1, 2, "over"), new Diagnostic(Range(1, 3, 1, 4), DiagnosticSeverity.Hint, "h") { IsUnnecessary = true }, new Diagnostic(Range(2, 0, 2, 0), DiagnosticSeverity.Information, "i"));

        EditorView view = editor.Build();

        Assert.Equal(["● ", "  ", "■ ", "  "], view.Rows.Select(row => row.Gutter.Spans[0].Text));
        Assert.Equal([StyleTokens.Error, StyleTokens.Default, StyleTokens.Information, StyleTokens.Default], view.Rows.Select(row => row.Gutter.Spans[0].Style));
        Assert.Equal(
            [("one ", StyleTokens.EditorDiagnosticWarning), ("t", StyleTokens.EditorDiagnosticError), ("w", StyleTokens.EditorDiagnosticWarning), ("o", StyleTokens.EditorDiagnosticError)],
            Marks(view, 0));
        Assert.Equal([("th", StyleTokens.EditorDiagnosticError), ("r", ""), ("e", StyleTokens.EditorDiagnosticUnnecessary), ("e", "")], Marks(view, 1));
        Assert.Equal("four", Assert.Single(view.Rows[3].Text.Spans).Text);

        _loop.Run(() => _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [WorkbenchSettings.IconStyleSetting.Key] = WorkbenchSettings.AsciiIcons }));
        Assert.Equal("E ", editor.Build().Rows[0].Gutter.Spans[0].Text);
    }

    /** <summary>The selection is drawn under a mark, and a problem of no length marks the character there, or the one before the line's end.</summary> */
    [Fact]
    public void MarksAreOverTheSelection()
    {
        Editor editor = Open("a.txt", "abc");
        Set("a", "a.txt", Error(0, 1, 0, 1, "here"), Error(0, 3, 0, 3, "end"));
        _loop.Run(() => editor.SelectAll());

        Assert.Equal([("a", ""), ("bc", StyleTokens.EditorDiagnosticError)], Marks(editor.Build(), 0));
        Assert.All(editor.Build().Rows[0].Text.Spans, span => Assert.Equal(StyleTokens.EditorSelection, span.Style));
    }

    /** <summary>The status bar says the problem at the cursor, or else the worst on its line, and counts all of them.</summary> */
    [Fact]
    public void TheStatusBarSaysAndCounts()
    {
        Editor editor = Open("a.txt", "one two\nthree\n");
        Assert.Null(Segment(ProblemsList.ErrorsSegmentId));
        Set("a", "a.txt", new Diagnostic(Range(0, 0, 0, 3), DiagnosticSeverity.Warning, "odd\n  word") { Source = "lint", Code = "W1" }, Error(0, 4, 0, 7, "wrong"), Warning(1, 0, 1, 1, "x"));
        Set("a", "b.txt", Error(0, 0, 0, 1, "b"));

        Assert.Equal("▲ odd word [lint W1]", Segment(Workbench.DiagnosticSegmentId));
        Assert.Equal(("● 2", "▲ 2"), (Segment(ProblemsList.ErrorsSegmentId), Segment(ProblemsList.WarningsSegmentId)));

        _loop.Run(() => editor.GoTo(new TextPosition(0, 5)));
        Assert.Equal("● wrong", Segment(Workbench.DiagnosticSegmentId));
        _loop.Run(() => editor.GoTo(new TextPosition(1, 4)));
        Assert.Equal("▲ x", Segment(Workbench.DiagnosticSegmentId));
        _loop.Run(() => editor.GoTo(new TextPosition(2, 0)));
        Assert.Null(Segment(Workbench.DiagnosticSegmentId));

        _loop.Run(() => _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [WorkbenchSettings.IconStyleSetting.Key] = WorkbenchSettings.AsciiIcons }));
        _loop.Run(() => _events.Publish(new ConfigurationChanged([WorkbenchSettings.IconStyleSetting.Key])));
        Assert.Equal("E 2", Segment(ProblemsList.ErrorsSegmentId));
        _loop.Run(() => _diagnostics.Clear("a"));
        Assert.Null(Segment(ProblemsList.ErrorsSegmentId));
    }

    /** <summary>The list has each file with its problems but hints, follows changes, and keeps what is collapsed and selected.</summary> */
    [Fact]
    public void TheListFollowsTheProblems()
    {
        Set("a", "b.txt", Error(0, 0, 0, 1, "b"));
        _loop.Run(_list.Show);
        Assert.Equal(["▾ b.txt (1)", "    ● 1:1  b"], Rows());

        Editor editor = Open("a.txt", "one\ntwo");
        Set("a", "a.txt", Error(1, 0, 1, 3, "two"), Warning(0, 0, 0, 3, "one"), new Diagnostic(Range(0, 0, 0, 1), DiagnosticSeverity.Hint, "h"));
        Assert.Equal(["▾ a.txt (2)", "    ▲ 1:1  one", "    ● 2:1  two", "▾ b.txt (1)", "    ● 1:1  b"], Rows());
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);

        _loop.Run(_list.Show);
        _loop.Run(() => _workbench.MoveTreeSelection(ScrollUnit.Line, 1));
        _loop.Run(() => _workbench.MoveTreeSelection(ScrollUnit.Line, 2));
        _loop.Run(() => editor.Buffer.Text.Insert(0, "\n"));
        Assert.Equal(["▾ a.txt (2)", "    ▲ 2:1  one", "    ● 3:1  two", "▾ b.txt (1)", "    ● 1:1  b"], Rows());
        Assert.Equal(2, ((TreeView)_workbench.Current.BottomPanel.ActiveView!).SelectedLine);

        _loop.Run(() => _workbench.MoveTreeSelection(ScrollUnit.Document, -1));
        _loop.Run(() => _workbench.CollapseTreeItem());
        Set("a", "a.txt", Error(1, 0, 1, 3, "two"));
        Assert.Equal(["▸ a.txt (1)", "▾ b.txt (1)", "    ● 1:1  b"], Rows());

        _loop.Run(() => _diagnostics.Clear("a"));
        Assert.Equal(["No problems were found"], Rows());
    }

    /** <summary>A problem opens its file with the cursor there, the keyboard following unless it is only looked at; two that say the same are both listed.</summary> */
    [Fact]
    public void AProblemOpensWhereItIs()
    {
        File.WriteAllText(PathOf("a.txt"), "one\n\ttwo two");
        Set("a", "a.txt", Error(1, 1, 1, 4, "same"), Error(1, 5, 1, 8, "same"));
        _loop.Run(_list.Show);
        Assert.Equal(["▾ a.txt (2)", "    ● 2:2  same", "    ● 2:6  same"], Rows());

        _loop.Run(() => _workbench.MoveTreeSelection(ScrollUnit.Document, 1));
        _loop.Run(() => _workbench.OpenTreeItem(keepFocus: true));
        Assert.Equal((WorkbenchRegion.BottomPanel, new TextPosition(1, 5)), (_workbench.Current.Focus, Cursor()));

        _loop.Run(() => _workbench.MoveTreeSelection(ScrollUnit.Line, -1));
        _loop.Run(() => _workbench.OpenTreeItem(keepFocus: false));
        Assert.Equal((WorkbenchRegion.Editor, new TextPosition(1, 1)), (_workbench.Current.Focus, Cursor()));
    }

    /** <summary>Next and previous go through the files in turn, past hints, and around at the ends.</summary> */
    [Fact]
    public void NextAndPreviousGoAround()
    {
        Run(ProblemsList.NextId);
        Assert.Equal("No problems were found", Segment(Workbench.MessageSegmentId));

        File.WriteAllText(PathOf("b.txt"), "b\nb");
        Open("a.txt", "one\ntwo");
        Set("a", "a.txt", Error(1, 0, 1, 3, "two"), new Diagnostic(Range(0, 1, 0, 2), DiagnosticSeverity.Hint, "h"));
        Set("a", "b.txt", Error(1, 0, 1, 1, "b"));

        string[] places = [.. new[] { ProblemsList.NextId, ProblemsList.NextId, ProblemsList.NextId, ProblemsList.PreviousId, ProblemsList.PreviousId, ProblemsList.PreviousId }.Select(id =>
        {
            Run(id);
            return $"{_workbench.ActiveEditor!.Buffer.Name} {Cursor()}";
        })];

        string a = $"a.txt {new TextPosition(1, 0)}";
        string b = $"b.txt {new TextPosition(1, 0)}";
        Assert.Equal([a, b, a, b, a, b], places);
    }

    /** <summary>The whole message is shown of the problem at the cursor, or of the one selected in the list.</summary> */
    [Fact]
    public void TheWholeMessageIsShown()
    {
        Open("a.txt", "one\ntwo");
        Run(ProblemsList.ShowMessageId);
        Assert.Equal("There is no problem here", Segment(Workbench.MessageSegmentId));

        Set("a", "a.txt", new Diagnostic(Range(0, 0, 0, 3), DiagnosticSeverity.Error, "first line\nsecond line") { Code = "C1" }, Warning(1, 0, 1, 3, "two"));
        Run(ProblemsList.ShowMessageId);
        DialogView dialog = _workbench.Current.Dialog!;
        Assert.Equal("Error (C1)", dialog.Title);
        Assert.Equal(["first line", "second line"], dialog.Lines.Select(line => line.Text.Text.Trim()));

        _loop.Run(() => _workbench.CancelDialog());
        _loop.Run(_list.Show);
        _loop.Run(() => _workbench.MoveTreeSelection(ScrollUnit.Document, 1));
        Run(ProblemsList.ShowMessageId);
        Assert.Equal("Warning", _workbench.Current.Dialog!.Title);
    }

    /**
    * <summary>
    * Runs a command.
    * </summary>
    * <param name="id">Its id.</param>
    */
    private void Run(string id)
    {
        _loop.Run(() => _ = _dispatcher.ExecuteAsync(id));
    }

    /**
    * <summary>
    * Writes and opens a file.
    * </summary>
    * <param name="name">Its name.</param>
    * <param name="text">Its text.</param>
    * <returns>Its editor.</returns>
    */
    private Editor Open(string name, string text)
    {
        File.WriteAllText(PathOf(name), text);
        Editor? editor = null;
        _loop.Run(() => editor = _files.Open(PathOf(name)));
        return editor!;
    }

    /**
    * <summary>
    * Replaces what a finder found in a file.
    * </summary>
    * <param name="owner">The finder.</param>
    * <param name="name">The file's name.</param>
    * <param name="diagnostics">The problems.</param>
    */
    private void Set(string owner, string name, params Diagnostic[] diagnostics)
    {
        _loop.Run(() => _diagnostics.Replace(owner, PathOf(name), diagnostics));
    }

    /**
    * <summary>
    * A file's path.
    * </summary>
    * <param name="name">Its name.</param>
    * <returns>The path.</returns>
    */
    private string PathOf(string name)
    {
        return Path.Combine(_folder, name);
    }

    /**
    * <summary>
    * Where the problems of a file are.
    * </summary>
    * <param name="name">The file's name.</param>
    * <returns>Their lines and columns, from zero.</returns>
    */
    private string[] Places(string name)
    {
        return [.. _diagnostics.Get(PathOf(name)).Select(problem => problem.Range).Select(range => $"{range.Start.Line}:{range.Start.Column}-{range.End.Line}:{range.End.Column}")];
    }

    /** <summary>Where the cursor of the editor shown is.</summary> */
    private TextPosition Cursor()
    {
        Editor editor = _workbench.ActiveEditor!;
        return editor.Text.GetPosition(editor.Selections.Primary.Active);
    }

    /** <summary>The rows of the bottom panel's tree.</summary> */
    private string[] Rows()
    {
        return [.. ((TreeView)_workbench.Current.BottomPanel.ActiveView!).Rows.Select(row => row.Text.Text)];
    }

    /**
    * <summary>
    * The text of a status segment.
    * </summary>
    * <param name="id">Its id.</param>
    * <returns>The text; null when it is not shown.</returns>
    */
    private string? Segment(string id)
    {
        return _workbench.Current.StatusBar.Items.FirstOrDefault(item => item.Id == id)?.Text;
    }

    /**
    * <summary>
    * A row's text with the marks over it.
    * </summary>
    * <param name="view">The editor.</param>
    * <param name="row">The row.</param>
    * <returns>The runs of text and their marks.</returns>
    */
    private static (string Text, string Mark)[] Marks(EditorView view, int row)
    {
        return [.. view.Rows[row].Text.Spans.Select(span => (span.Text, span.Mark))];
    }

    /**
    * <summary>
    * A range.
    * </summary>
    * <param name="line">The line it starts on.</param>
    * <param name="column">The column it starts at.</param>
    * <param name="endLine">The line it ends on.</param>
    * <param name="endColumn">The column after its last.</param>
    * <returns>The range.</returns>
    */
    private static TextRange Range(int line, int column, int endLine, int endColumn)
    {
        return new TextRange(new TextPosition(line, column), new TextPosition(endLine, endColumn));
    }

    /**
    * <summary>
    * An error.
    * </summary>
    * <param name="line">The line it starts on.</param>
    * <param name="column">The column it starts at.</param>
    * <param name="endLine">The line it ends on.</param>
    * <param name="endColumn">The column after its last.</param>
    * <param name="message">What it says.</param>
    * <returns>The error.</returns>
    */
    private static Diagnostic Error(int line, int column, int endLine, int endColumn, string message)
    {
        return new Diagnostic(Range(line, column, endLine, endColumn), DiagnosticSeverity.Error, message);
    }

    /**
    * <summary>
    * A warning.
    * </summary>
    * <param name="line">The line it starts on.</param>
    * <param name="column">The column it starts at.</param>
    * <param name="endLine">The line it ends on.</param>
    * <param name="endColumn">The column after its last.</param>
    * <param name="message">What it says.</param>
    * <returns>The warning.</returns>
    */
    private static Diagnostic Warning(int line, int column, int endLine, int endColumn, string message)
    {
        return new Diagnostic(Range(line, column, endLine, endColumn), DiagnosticSeverity.Warning, message);
    }
}
