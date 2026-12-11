/**
* FindBar.cs
* Author: Eric Hooks, 2026
* Purpose: The find bar's state: whether it is open and shows the replacement, its two text
* fields, its toggles (match case, whole word, regular expression), the search they make, which
* part the keyboard is on and the order Tab goes through them, and how it lays itself out
* across the bottom of the editor area.
*/

using Termde.Core.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* A part of the find bar the keyboard can be on, in the order Tab goes through them.
* </summary>
*/
public enum FindBarPart
{
    /** <summary>The field for what to find.</summary> */
    Query,

    /** <summary>The toggle that finds only text in the same case.</summary> */
    MatchCase,

    /** <summary>The toggle that finds only whole words.</summary> */
    WholeWord,

    /** <summary>The toggle that makes the query a regular expression.</summary> */
    Regex,

    /** <summary>The field for the replacement, while replacing.</summary> */
    Replacement,

    /** <summary>The button that replaces the selected match, while replacing.</summary> */
    Replace,

    /** <summary>The button that replaces every match, while replacing.</summary> */
    ReplaceAll,
}

/**
* <summary>
* The find bar's state, kept by the workbench for the editor area: one bar, which finds in
* whichever editor the area shows. Not thread-safe.
* </summary>
*/
public sealed class FindBar
{
    /** <summary>The context and snapshot name of each part.</summary> */
    public static readonly IReadOnlyDictionary<FindBarPart, string> PartIds = new Dictionary<FindBarPart, string>
    {
        [FindBarPart.Query] = "query",
        [FindBarPart.MatchCase] = "matchCase",
        [FindBarPart.WholeWord] = "wholeWord",
        [FindBarPart.Regex] = "regex",
        [FindBarPart.Replacement] = "replacement",
        [FindBarPart.Replace] = "replace",
        [FindBarPart.ReplaceAll] = "replaceAll",
    };

    /** <summary>The snapshot name of the close button.</summary> */
    public const string CloseId = "close";

    /** <summary>The cells before a field in a bar wide enough for labels: a space, the longest label, and a space.</summary> */
    public const int LabelWidth = 9;

    /** <summary>The narrowest bar that shows the labels.</summary> */
    public const int LabelMinWidth = 40;

    /** <summary>The toggles and buttons, with the text each shows.</summary> */
    private static readonly (FindBarPart Part, string Text)[] Toggles =
    [
        (FindBarPart.MatchCase, " Aa "),
        (FindBarPart.WholeWord, " ab "),
        (FindBarPart.Regex, " .* "),
    ];

    /** <summary>The replacing buttons, with the text each shows.</summary> */
    private static readonly (FindBarPart Part, string Text)[] ReplaceButtons =
    [
        (FindBarPart.Replace, " Replace "),
        (FindBarPart.ReplaceAll, " All "),
    ];

    /** <summary>The cells right of a field: a space, the toggles, and the close button with a space either side, and one at the edge.</summary> */
    private const int RightWidth = 1 + (3 * 4) + 3 + 1;

    /** <summary>Whether the bar is open.</summary> */
    public bool IsOpen { get; private set; }

    /** <summary>Whether it shows the replacement's row.</summary> */
    public bool ShowsReplace { get; private set; }

    /** <summary>Whether the keyboard is in the bar rather than in the editor's text; the editor area must have the focus too.</summary> */
    public bool HasFocus { get; set; }

    /** <summary>The part the keyboard is on while it is in the bar.</summary> */
    public FindBarPart Part { get; private set; }

    /** <summary>The field for what to find.</summary> */
    public TextField Query { get; } = new();

    /** <summary>The field for the replacement.</summary> */
    public TextField Replacement { get; } = new();

    /** <summary>Whether only text in the same case is found.</summary> */
    public bool MatchCase { get; private set; }

    /** <summary>Whether only whole words are found.</summary> */
    public bool WholeWord { get; private set; }

    /** <summary>Whether the query is a regular expression.</summary> */
    public bool IsRegex { get; private set; }

    /** <summary>The search the query and the toggles make; the same instance until either changes, so an editor keeps its matches.</summary> */
    public TextSearch Search { get; private set; } = TextSearch.Create(new SearchQuery(string.Empty));

    /** <summary>The rows the bar takes from the editor area: none while closed, then a line and a row for each field.</summary> */
    public int Rows => !IsOpen ? 0 : ShowsReplace ? 3 : 2;

    /** <summary>The field the keyboard is in, if it is in the bar on a field.</summary> */
    public TextField? FocusedField => !HasFocus ? null : Part switch
    {
        FindBarPart.Query => Query,
        FindBarPart.Replacement => Replacement,
        _ => null,
    };

    /** <summary>The parts Tab goes through, in order: the replacing ones only while the bar shows them.</summary> */
    public IReadOnlyList<FindBarPart> Parts => ShowsReplace
        ? [FindBarPart.Query, FindBarPart.MatchCase, FindBarPart.WholeWord, FindBarPart.Regex, FindBarPart.Replacement, FindBarPart.Replace, FindBarPart.ReplaceAll]
        : [FindBarPart.Query, FindBarPart.MatchCase, FindBarPart.WholeWord, FindBarPart.Regex];

    /** <summary>Where the text cursor goes while the keyboard is in the bar, in window cells, as of the last <see cref="Build"/>; null for none.</summary> */
    public (int Column, int Row)? Cursor { get; private set; }

    /**
    * <summary>
    * Opens the bar, or changes whether it shows the replacement, with the keyboard in it on a
    * part.
    * </summary>
    * <param name="replace">True to show the replacement's row.</param>
    * <param name="part">The part to put the keyboard on.</param>
    */
    public void Open(bool replace, FindBarPart part)
    {
        IsOpen = true;
        ShowsReplace = replace;
        HasFocus = true;
        Focus(part);
    }

    /**
    * <summary>
    * Closes the bar; its query, replacement, and toggles stay for the next time.
    * </summary>
    */
    public void Close()
    {
        IsOpen = false;
        HasFocus = false;
        Cursor = null;
    }

    /**
    * <summary>
    * Puts the keyboard on a part, or on the query when the part is not shown.
    * </summary>
    * <param name="part">The part.</param>
    */
    public void Focus(FindBarPart part)
    {
        Part = Parts.Contains(part) ? part : FindBarPart.Query;
    }

    /**
    * <summary>
    * Moves the keyboard along the parts, going around at either end.
    * </summary>
    * <param name="delta">1 for the next, -1 for the one before.</param>
    */
    public void MoveFocus(int delta)
    {
        List<FindBarPart> parts = [.. Parts];
        int index = Math.Max(0, parts.IndexOf(Part));
        Part = parts[(((index + delta) % parts.Count) + parts.Count) % parts.Count];
    }

    /**
    * <summary>
    * Turns a toggle on or off, and makes the search again.
    * </summary>
    * <param name="toggle">The toggle: <see cref="FindBarPart.MatchCase"/>, <see cref="FindBarPart.WholeWord"/>, or <see cref="FindBarPart.Regex"/>.</param>
    * <exception cref="ArgumentException">The part is not a toggle.</exception>
    */
    public void Toggle(FindBarPart toggle)
    {
        switch (toggle)
        {
            case FindBarPart.MatchCase:
                MatchCase = !MatchCase;
                break;
            case FindBarPart.WholeWord:
                WholeWord = !WholeWord;
                break;
            case FindBarPart.Regex:
                IsRegex = !IsRegex;
                break;
            default:
                throw new ArgumentException($"{toggle} is not a toggle.", nameof(toggle));
        }

        UpdateSearch();
    }

    /**
    * <summary>
    * Makes the search again from the query and the toggles, when either changed.
    * </summary>
    * <returns>True when the search changed.</returns>
    */
    public bool UpdateSearch()
    {
        SearchQuery query = new(Query.Text, MatchCase, WholeWord, IsRegex);
        if (query == Search.Query)
        {
            return false;
        }

        Search = TextSearch.Create(query);
        return true;
    }

    /**
    * <summary>
    * Lays the bar out across the bottom of an area: its line, the query's row (label, field,
    * toggles, close button), and while replacing the replacement's row (label, field,
    * buttons under the toggles). A bar narrower than <see cref="LabelMinWidth"/> leaves the
    * labels out. Also works out where the text cursor goes.
    * </summary>
    * <param name="bounds">The bar's cells, <see cref="Rows"/> high.</param>
    * <param name="status">What its line says.</param>
    * <param name="closeGlyph">The close button's glyph, as the tabs show it.</param>
    * <returns>The bar's snapshot.</returns>
    */
    public FindBarView Build(CellRectangle bounds, StyledLine status, string closeGlyph)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(closeGlyph);
        bool labels = bounds.Width >= LabelMinWidth;
        int labelWidth = labels ? LabelWidth : 1;
        int fieldColumn = bounds.X + labelWidth;
        int fieldWidth = Math.Max(1, bounds.Width - labelWidth - RightWidth);
        int right = fieldColumn + fieldWidth + 1;
        Cursor = null;

        List<FindFieldView> fields = [];
        List<FindButtonView> buttons = [];
        int row = bounds.Y + 1;
        fields.Add(Field(FindBarPart.Query, labels ? "Find" : string.Empty, bounds.X + 1, fieldColumn, row, fieldWidth));
        int column = right;
        foreach ((FindBarPart part, string text) in Toggles)
        {
            buttons.Add(Button(part, text, column, row, part switch
            {
                FindBarPart.MatchCase => MatchCase,
                FindBarPart.WholeWord => WholeWord,
                _ => IsRegex,
            }));
            column += text.Length;
        }

        buttons.Add(new FindButtonView(CloseId, $" {closeGlyph} ", column, row, null, false));
        if (ShowsReplace)
        {
            row++;
            fields.Add(Field(FindBarPart.Replacement, labels ? "Replace" : string.Empty, bounds.X + 1, fieldColumn, row, fieldWidth));
            column = right;
            foreach ((FindBarPart part, string text) in ReplaceButtons)
            {
                buttons.Add(Button(part, text, column, row, null));
                column += text.Length;
            }
        }

        return new FindBarView(bounds, status, fields, buttons);
    }

    /**
    * <summary>
    * Lays out a field, and puts the cursor in it when the keyboard is there.
    * </summary>
    * <param name="part">The field.</param>
    * <param name="label">Its label.</param>
    * <param name="labelColumn">The label's column.</param>
    * <param name="column">The field's column.</param>
    * <param name="row">Its row.</param>
    * <param name="width">Its width.</param>
    * <returns>The field's snapshot.</returns>
    */
    private FindFieldView Field(FindBarPart part, string label, int labelColumn, int column, int row, int width)
    {
        TextField field = part == FindBarPart.Query ? Query : Replacement;
        (string text, int cursorCell) = field.Show(width);
        if (HasFocus && Part == part)
        {
            Cursor = (column + cursorCell, row);
        }

        return new FindFieldView(PartIds[part], label, labelColumn, column, row, width, text, field.IsAllSelected);
    }

    /**
    * <summary>
    * Lays out a toggle or a button, and puts the cursor on its first character when the
    * keyboard is there.
    * </summary>
    * <param name="part">The part.</param>
    * <param name="text">What it shows.</param>
    * <param name="column">Its column.</param>
    * <param name="row">Its row.</param>
    * <param name="isOn">For a toggle, whether it is on; null for a button.</param>
    * <returns>The part's snapshot.</returns>
    */
    private FindButtonView Button(FindBarPart part, string text, int column, int row, bool? isOn)
    {
        bool selected = HasFocus && Part == part;
        if (selected)
        {
            Cursor = (column + 1, row);
        }

        return new FindButtonView(PartIds[part], text, column, row, isOn, selected);
    }
}
