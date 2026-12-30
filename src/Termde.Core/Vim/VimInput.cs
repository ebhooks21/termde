/**
* VimInput.cs
* Author: Eric Hooks, 2026
* Purpose: What is typed of a Vim command before the key that completes it: counts, a
* register, and an operator, [count]["register]operator[count]motion.
*/

using System.Text;
using Termde.Sdk.Keys;

namespace Termde.Core.Vim;

/**
* <summary>
* A command that a character completes, such as f and the text objects.
* </summary>
* <param name="Key">Its key.</param>
* <param name="Take">Runs it with the character.</param>
*/
internal sealed record VimAwaited(char Key, Action<string> Take);

/**
* <summary>
* The command being typed in Normal or a Visual mode. Counts before the register, after it,
* and after the operator multiply, as in Vim: <c>2d3j</c> is <c>d6j</c>.
* </summary>
*/
internal sealed class VimInput
{
    /** <summary>The largest count; larger ones stop there.</summary> */
    public const int LargestCount = 999_999_999;

    /** <summary>The keys typed, as the status bar shows them.</summary> */
    private readonly StringBuilder _text = new();

    /** <summary>The count from before the part typed now; null for none.</summary> */
    private long? _before;

    /** <summary>The count being typed; null for none.</summary> */
    private long? _typed;

    /** <summary>The keys typed so far, such as 2"ad3.</summary> */
    public string Text => _text.ToString();

    /** <summary>Whether nothing is typed.</summary> */
    public bool IsEmpty => _text.Length == 0;

    /** <summary>The operator that waits for a motion; null for none.</summary> */
    public VimOperator? Operator { get; private set; }

    /** <summary>The register named; null for none.</summary> */
    public char? Register { get; private set; }

    /** <summary>Whether the next key names a register.</summary> */
    public bool WaitsForRegister { get; private set; }

    /** <summary>What waits for the next key's character; null when nothing does, or a register's name is waited for.</summary> */
    public VimAwaited? Awaited { get; private set; }

    /** <summary>Whether the next key is a character of the command, not one of its own.</summary> */
    public bool WaitsForCharacter => WaitsForRegister || Awaited is not null;

    /** <summary>Whether a count is being typed, so 0 belongs to it.</summary> */
    public bool IsTypingCount => _typed is not null;

    /** <summary>The counts typed, multiplied; null for none.</summary> */
    public int? Count => _before is null && _typed is null ? null : (int)Math.Min(LargestCount, (_before ?? 1) * (_typed ?? 1));

    /**
    * <summary>
    * Takes a key that belongs to the command without completing it: a digit of a count, or a
    * register.
    * </summary>
    * <param name="chord">The key.</param>
    * <returns>True when it took the key; false when the key does not belong there, and the command is dropped.</returns>
    */
    public bool Take(KeyChord chord)
    {
        char key = chord.Text is { Length: 1 } text ? text[0] : '\0';
        if (WaitsForRegister)
        {
            WaitsForRegister = false;
            if (IsRegister(key))
            {
                Register = key;
                _text.Append(key);
                return true;
            }
        }
        else if (char.IsAsciiDigit(key) && (key != '0' || IsTypingCount))
        {
            _typed = Math.Min(LargestCount, ((_typed ?? 0) * 10) + (key - '0'));
            _text.Append(key);
            return true;
        }
        else if (key == '"')
        {
            EndCount();
            WaitsForRegister = true;
            _text.Append(key);
            return true;
        }

        Clear();
        return false;
    }

    /**
    * <summary>
    * Adds an operator, which waits for a motion.
    * </summary>
    * <param name="pending">The operator.</param>
    */
    public void Begin(VimOperator pending)
    {
        EndCount();
        Operator = pending;
        _text.Append(pending.Shown);
    }

    /**
    * <summary>
    * Waits for a character that completes a command.
    * </summary>
    * <param name="awaited">What waits for it.</param>
    */
    public void Await(VimAwaited awaited)
    {
        Awaited = awaited;
        _text.Append(awaited.Key);
    }

    /**
    * <summary>
    * Drops the command.
    * </summary>
    */
    public void Clear()
    {
        _text.Clear();
        _before = null;
        _typed = null;
        Operator = null;
        Register = null;
        WaitsForRegister = false;
        Awaited = null;
    }

    /**
    * <summary>
    * Ends the count being typed; one typed later multiplies it.
    * </summary>
    */
    private void EndCount()
    {
        _before = Count;
        _typed = null;
    }

    /**
    * <summary>
    * Whether a character names a register: letters and digits, and Vim's others.
    * </summary>
    * <param name="name">The character.</param>
    * <returns>True when it does.</returns>
    */
    private static bool IsRegister(char name)
    {
        return char.IsAsciiLetterOrDigit(name) || "\"-_+*:.%#/=".Contains(name, StringComparison.Ordinal);
    }
}
