/**
* EditorFindTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for finding and replacing in an editor: the matches counted up to the limit
* and found again only when the text or the search changes, the nearest, next, and previous
* match selected and brought into view, going around at the ends and past empty matches,
* replacing the selected match and going on, replacing every match as one undo step, and the
* matches marked in the rows.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Buffers;
using Termde.Core.Configuration;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.Notifications;
using Termde.Core.Text;
using Termde.Sdk.Configuration;
using Termde.Sdk.Text;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Editors;

/**
* <summary>
* Tests for the find part of <see cref="Editor"/>.
* </summary>
*/
public sealed class EditorFindTests : IDisposable
{
    /** <summary>The settings, with the file, buffer, and editor settings registered.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The editors the test made, disposed at its end.</summary> */
    private readonly List<Editor> _editors = [];

    /**
    * <summary>
    * Registers the settings and creates the buffer manager.
    * </summary>
    */
    public EditorFindTests()
    {
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()).Concat(new EditorSettings().GetSettings()))
        {
            _settings.Register(setting);
        }

        EventBus events = new(NullLogger<EventBus>.Instance);
        NotificationService notifications = new(events, TimeProvider.System, NullLogger<NotificationService>.Instance);
        _buffers = new BufferManager(_settings, notifications, events, new ImmediateLoop(), TimeProvider.System, NullLogger<BufferManager>.Instance);
    }

    /**
    * <summary>
    * The matches are counted once for each version of the text and each search, up to the
    * limit, which says there are more; a search that cannot match finds none.
    * </summary>
    */
    [Fact]
    public void MatchesAreCountedOnceUpToTheLimit()
    {
        Editor editor = Create("ab ab ab", 0);
        TextSearch search = Search("ab");

        FindMatches matches = editor.FindAll(search);
        Assert.Equal([new TextSpan(0, 2), new TextSpan(3, 2), new TextSpan(6, 2)], matches.Spans);
        Assert.False(matches.More);
        Assert.Same(matches, editor.FindAll(search));
        Assert.Equal(1, matches.IndexOf(new TextSpan(3, 2)));
        Assert.Null(matches.IndexOf(new TextSpan(3, 1)));

        editor.Type("x");
        Assert.Equal([new TextSpan(1, 2), new TextSpan(4, 2), new TextSpan(7, 2)], editor.FindAll(search).Spans);
        Assert.NotSame(matches, editor.FindAll(Search("ab")));
        Assert.Same(FindMatches.None, editor.FindAll(Search(string.Empty)));
        Assert.Same(FindMatches.None, editor.FindAll(Search("(", isRegex: true)));

        editor = Create(string.Concat(Enumerable.Repeat("a ", Editor.MatchLimit + 1)), 0);
        matches = editor.FindAll(Search("a"));
        Assert.Equal(Editor.MatchLimit, matches.Spans.Count);
        Assert.True(matches.More);
    }

    /**
    * <summary>
    * Finding selects a match from its start to its end, as the only selection; the next and
    * the previous go around at the text's ends, and say which match is selected.
    * </summary>
    */
    [Fact]
    public void FindingSelectsTheMatchAndGoesAround()
    {
        Editor editor = Create("ab ab ab", 4);
        editor.SetSelections(SelectionSet.Caret(4).Add(Selection.Caret(1), makePrimary: false));
        TextSearch search = Search("ab");

        Assert.True(editor.FindNext(search));
        Assert.Equal(SelectionSet.Of(new Selection(6, 8)), editor.Selections);
        Assert.Equal(2, editor.CurrentMatch(search));
        Assert.True(editor.FindNext(search));
        Assert.Equal(new Selection(0, 2), editor.Selections.Primary);
        Assert.True(editor.FindPrevious(search));
        Assert.Equal(new Selection(6, 8), editor.Selections.Primary);
        Assert.True(editor.FindPrevious(search));
        Assert.Equal(new Selection(3, 5), editor.Selections.Primary);

        editor.SetSelections(SelectionSet.Caret(1));
        Assert.Null(editor.CurrentMatch(search));
        Assert.False(editor.FindNext(Search("x")));
        Assert.False(editor.FindPrevious(Search(string.Empty)));
        Assert.Equal(SelectionSet.Caret(1), editor.Selections);
    }

    /**
    * <summary>
    * Finding the nearest match starts where the selection starts, so a match selected
    * stays selected while the query grows and still matches it; when nothing matches, the
    * selection stays.
    * </summary>
    */
    [Fact]
    public void TheNearestMatchGrowsWithTheQuery()
    {
        Editor editor = Create("fox foo food", 1);

        Assert.True(editor.FindNearest(Search("fo")));
        Assert.Equal(new Selection(4, 6), editor.Selections.Primary);
        Assert.True(editor.FindNearest(Search("foo")));
        Assert.Equal(new Selection(4, 7), editor.Selections.Primary);
        Assert.True(editor.FindNearest(Search("food")));
        Assert.Equal(new Selection(8, 12), editor.Selections.Primary);
        Assert.False(editor.FindNearest(Search("foods")));
        Assert.Equal(new Selection(8, 12), editor.Selections.Primary);

        // Past the last match, it goes around to the first
        editor.SetSelections(SelectionSet.Caret(11));
        Assert.True(editor.FindNearest(Search("fo")));
        Assert.Equal(new Selection(0, 2), editor.Selections.Primary);
    }

    /**
    * <summary>
    * The next match after an empty one is the next place it matches, not the same place
    * again.
    * </summary>
    */
    [Fact]
    public void FindingPassesOverAnEmptyMatchSelected()
    {
        Editor editor = Create("a\nb\nc", 0);
        TextSearch search = Search("^", isRegex: true);

        Assert.True(editor.FindNearest(search));
        Assert.Equal(Selection.Caret(0), editor.Selections.Primary);
        Assert.True(editor.FindNext(search));
        Assert.Equal(Selection.Caret(2), editor.Selections.Primary);
        Assert.True(editor.FindNext(search));
        Assert.Equal(Selection.Caret(4), editor.Selections.Primary);
        Assert.True(editor.FindNext(search));
        Assert.Equal(Selection.Caret(0), editor.Selections.Primary);
        Assert.True(editor.FindPrevious(search));
        Assert.Equal(Selection.Caret(4), editor.Selections.Primary);
    }

    /**
    * <summary>
    * A match out of view comes to the middle of the editor; one in view does not scroll it.
    * </summary>
    */
    [Fact]
    public void AMatchOutOfViewComesToTheMiddle()
    {
        Editor editor = Create(string.Concat(Enumerable.Range(0, 100).Select(line => line == 60 ? "target\n" : line == 3 ? "near\n" : "line\n")), 0);

        Assert.True(editor.FindNext(Search("target")));
        Assert.Equal(56, editor.TopLine);
        Assert.True(editor.FindNext(Search("line")));
        Assert.Equal(56, editor.TopLine);
        Assert.True(editor.FindNext(Search("near")));
        Assert.Equal(0, editor.TopLine);
    }

    /**
    * <summary>
    * Replace replaces the selected match and selects the next after the replacement; when
    * the selection is not a match, it only selects the next. Each replacement is an undo
    * step, and a regular expression's groups are put in.
    * </summary>
    */
    [Fact]
    public void ReplaceReplacesTheSelectedMatchThenSelectsTheNext()
    {
        Editor editor = Create("a.b a.b axb", 0);
        TextSearch search = Search("a.b");

        Assert.False(editor.Replace(search, "x"));
        Assert.Equal(("a.b a.b axb", new Selection(0, 3)), (editor.Text.GetText(), editor.Selections.Primary));
        Assert.True(editor.Replace(search, "a.b.a.b"));
        Assert.Equal(("a.b.a.b a.b axb", new Selection(8, 11)), (editor.Text.GetText(), editor.Selections.Primary));
        Assert.True(editor.Replace(search, "y"));
        Assert.Equal(("a.b.a.b y axb", new Selection(0, 3)), (editor.Text.GetText(), editor.Selections.Primary));

        Assert.True(editor.Undo());
        Assert.Equal(("a.b.a.b a.b axb", new Selection(8, 11)), (editor.Text.GetText(), editor.Selections.Primary));
        Assert.True(editor.Undo());
        Assert.Equal(("a.b a.b axb", new Selection(0, 3)), (editor.Text.GetText(), editor.Selections.Primary));

        editor = Create("key=value", 0);
        search = Search("(\\w+)=(\\w+)", isRegex: true);
        Assert.True(editor.FindNext(search));
        Assert.True(editor.Replace(search, "$2: $1"));
        Assert.Equal(("value: key", Selection.Caret(10)), (editor.Text.GetText(), editor.Selections.Primary));
    }

    /**
    * <summary>
    * Replace All replaces every match as one undo step, and the selections follow the edits;
    * a regular expression that takes too long partway through replaces nothing.
    * </summary>
    */
    [Fact]
    public void ReplaceAllIsOneUndoStep()
    {
        Editor editor = Create("one two one\none", 8);

        Assert.Equal(3, editor.ReplaceAll(Search("one"), "1"));
        Assert.Equal(("1 two 1\n1", Selection.Caret(6)), (editor.Text.GetText(), editor.Selections.Primary));
        Assert.Equal(0, editor.ReplaceAll(Search("one"), "1"));

        Assert.True(editor.Undo());
        Assert.Equal(("one two one\none", Selection.Caret(8)), (editor.Text.GetText(), editor.Selections.Primary));

        // The x is found before the a's take too long
        string text = "x" + new string('a', 40) + "!";
        Editor slow = Create(text, 0);
        TextSearch search = Search("x|(a+)+$", isRegex: true);
        Assert.Equal(0, slow.ReplaceAll(search, "y"));
        Assert.Equal(text, slow.Text.GetText());
        Assert.NotNull(search.Error);
    }

    /**
    * <summary>
    * With a search, the rows mark its matches, and the selected match as a selection; empty
    * matches mark nothing, and without a search nothing is marked.
    * </summary>
    */
    [Fact]
    public void TheRowsMarkTheMatches()
    {
        Editor editor = Create("ab ab\nab", 0);
        TextSearch search = Search("ab");
        Assert.True(editor.FindNext(search));

        EditorView view = editor.Build(search);
        Assert.Equal(
            [new StyledSpan("ab", StyleTokens.EditorSelection), new StyledSpan(" "), new StyledSpan("ab", StyleTokens.EditorFindMatch)],
            view.Rows[0].Text.Spans);
        Assert.Equal([new StyledSpan("ab", StyleTokens.EditorFindMatch)], view.Rows[1].Text.Spans);

        Assert.DoesNotContain(editor.Build().Rows.SelectMany(row => row.Text.Spans), span => span.Style == StyleTokens.EditorFindMatch);
        Assert.DoesNotContain(editor.Build(Search("^", isRegex: true)).Rows.SelectMany(row => row.Text.Spans), span => span.Style == StyleTokens.EditorFindMatch);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        foreach (Editor editor in _editors)
        {
            editor.Dispose();
        }

        _buffers.Dispose();
    }

    /**
    * <summary>
    * Makes a search.
    * </summary>
    * <param name="text">What to find.</param>
    * <param name="isRegex">Whether it is a regular expression.</param>
    * <returns>The search.</returns>
    */
    private static TextSearch Search(string text, bool isRegex = false)
    {
        return TextSearch.Create(new SearchQuery(text, IsRegex: isRegex));
    }

    /**
    * <summary>
    * Creates an editor of an untitled buffer with some text and the cursor at an offset.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="caret">The cursor's offset.</param>
    * <returns>The editor.</returns>
    */
    private Editor Create(string text, int caret)
    {
        EditorBuffer buffer = _buffers.CreateUntitled();
        buffer.Text.Insert(0, text);
        Editor editor = new(buffer, _settings);
        _editors.Add(editor);
        editor.SetSize(40, 10);
        editor.SetSelections(SelectionSet.Caret(caret));
        return editor;
    }

    /**
    * <summary>
    * A loop that runs posted work at once, on the caller's thread.
    * </summary>
    */
    private sealed class ImmediateLoop : IEditorLoop
    {
        /** <inheritdoc/> */
        public void Post(Action work)
        {
            work();
        }
    }
}
