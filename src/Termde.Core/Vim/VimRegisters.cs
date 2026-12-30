/**
* VimRegisters.cs
* Author: Eric Hooks, 2026
* Purpose: Vim's registers: what y, d, c, and x write to which, and what p and @ read. The
* registers + and * are the clipboard and the primary selection, whose text is handed in and
* out by the engine, as reaching them takes a while.
*/

using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* The registers, for every editor. A name is null, or a quote, for the unnamed register: the
* one last written.
* </summary>
*/
internal sealed class VimRegisters
{
    /** <summary>The register that keeps the text of the last y.</summary> */
    public const char Yanked = '0';

    /** <summary>The register that keeps the last text deleted within a line.</summary> */
    public const char SmallDelete = '-';

    /** <summary>The register that keeps nothing.</summary> */
    public const char BlackHole = '_';

    /** <summary>The register that is the clipboard.</summary> */
    public const char Clipboard = '+';

    /** <summary>The register that is the primary selection.</summary> */
    public const char PrimarySelection = '*';

    /** <summary>The unnamed register's own name.</summary> */
    private const char Unnamed = '"';

    /** <summary>What the registers hold; those that hold nothing are left out.</summary> */
    private readonly Dictionary<char, VimText> _texts = [];

    /** <summary>The register last written, which the unnamed one is.</summary> */
    private char _last = Yanked;

    /**
    * <summary>
    * Whether a character names a register. The ones of the last command line and the last
    * search have nothing to say yet, and the one for an expression is not there.
    * </summary>
    * <param name="name">The character.</param>
    * <returns>True when it does.</returns>
    */
    public static bool IsName(char name)
    {
        return CanWrite(name) || name is '.' or '%' or '#' or ':' or '/';
    }

    /**
    * <summary>
    * Whether a register can be written, unlike those that say something, such as the file's
    * name.
    * </summary>
    * <param name="name">Its name; null for the unnamed one.</param>
    * <returns>True when it can.</returns>
    */
    public static bool CanWrite(char? name)
    {
        return name is null or Unnamed or SmallDelete or BlackHole || IsShared(name) || char.IsAsciiLetterOrDigit(name.Value);
    }

    /**
    * <summary>
    * Whether other programs share a register, so it has to be read before it is used.
    * </summary>
    * <param name="name">Its name; null for the unnamed one.</param>
    * <returns>True for the clipboard and the primary selection.</returns>
    */
    public static bool IsShared(char? name)
    {
        return name is Clipboard or PrimarySelection;
    }

    /**
    * <summary>
    * Reads a register.
    * </summary>
    * <param name="name">Its name; null for the unnamed one.</param>
    * <returns>What it holds; null for nothing.</returns>
    */
    public VimText? Get(char? name)
    {
        return _texts.GetValueOrDefault(name is null or Unnamed ? _last : char.ToLowerInvariant(name.Value));
    }

    /**
    * <summary>
    * Sets a register, leaving alone which one the unnamed register is.
    * </summary>
    * <param name="name">Its name; a capital letter adds to the one of the small letter.</param>
    * <param name="text">The text; null to empty it.</param>
    */
    public void Set(char name, VimText? text)
    {
        if (text is null)
        {
            _texts.Remove(name);
        }
        else if (name != BlackHole)
        {
            // Written to by its own name, the unnamed one is the one of the last y
            char written = name == Unnamed ? Yanked : char.ToLowerInvariant(name);
            _texts[written] = char.IsAsciiLetterUpper(name) && _texts.TryGetValue(written, out VimText? before) ? Joined(before, text) : text;
        }
    }

    /**
    * <summary>
    * Keeps text that was copied.
    * </summary>
    * <param name="name">The register named; null for none.</param>
    * <param name="text">The text.</param>
    */
    public void Yank(char? name, VimText text)
    {
        if (name != BlackHole)
        {
            Write(name ?? Yanked, text);
        }
    }

    /**
    * <summary>
    * Keeps text that was deleted: in the register named; in 1, whose text and those after it
    * move on by one up to 9, when it is more than part of a line; and otherwise, with none
    * named, in the one for small deletions.
    * </summary>
    * <param name="name">The register named; null for none.</param>
    * <param name="text">The text.</param>
    * <param name="numbered">Whether it goes to 1 however short it is, as after d with %, a brace, or a mark.</param>
    */
    public void Delete(char? name, VimText text, bool numbered)
    {
        if (name == BlackHole)
        {
            return;
        }

        bool isPartOfLine = text.Kind != SelectionKind.Line && text.Lines.Count == 1;
        if (name is { } named)
        {
            Write(named, text);
        }

        if (!isPartOfLine || numbered)
        {
            for (char number = '9'; number > '1'; number--)
            {
                Set(number, Get((char)(number - 1)));
            }

            Set('1', text);

            // What was added to a register is what p puts, not only the addition
            _last = name is { } capital && char.IsAsciiLetterUpper(capital) ? _last : '1';
        }

        if (name is null && isPartOfLine)
        {
            Write(SmallDelete, text);
        }
    }

    /**
    * <summary>
    * Writes a register, which the unnamed one then is.
    * </summary>
    * <param name="name">Its name.</param>
    * <param name="text">The text.</param>
    */
    private void Write(char name, VimText text)
    {
        Set(name, text);
        _last = name == Unnamed ? Yanked : char.ToLowerInvariant(name);
    }

    /**
    * <summary>
    * Adds text to a register's: as lines when either is lines, and otherwise right after it.
    * </summary>
    * <param name="before">The register's text.</param>
    * <param name="added">The text added.</param>
    * <returns>Both.</returns>
    */
    private static VimText Joined(VimText before, VimText added)
    {
        return before.Kind == SelectionKind.Character && added.Kind != SelectionKind.Line
            ? before with { Lines = [.. before.Lines.SkipLast(1), before.Lines[^1] + added.Lines[0], .. added.Lines.Skip(1)] }
            : new VimText(added.Kind == SelectionKind.Line ? SelectionKind.Line : before.Kind, [.. before.Lines, .. added.Lines]);
    }
}
