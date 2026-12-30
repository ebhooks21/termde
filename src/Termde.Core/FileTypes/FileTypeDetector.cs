/**
* FileTypeDetector.cs
* Author: Eric Hooks, 2026
* Purpose: Reads what a file's text says about its type: the interpreter its #! line runs it
* with, and the file type a Vim or Emacs modeline names; and matches file name patterns.
*/

using System.Text;
using System.Text.RegularExpressions;

namespace Termde.Core.FileTypes;

/**
* <summary>
* The parts of detection that read text: the interpreter of a <c>#!</c> line, the name in a
* modeline, and file name globs.
* </summary>
*/
internal static partial class FileTypeDetector
{
    /** <summary>How many lines at each end of a file Vim looks in for a modeline, as its 'modelines' option's default.</summary> */
    public const int ModelineLines = 5;

    /** <summary>The most characters of a line read: a minified file can be one enormous line.</summary> */
    public const int MaxLineLength = 1000;

    /** <summary>How long a regular expression may take on a line, so a slow pattern cannot hold up opening a file.</summary> */
    public static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(100);

    /**
    * <summary>
    * Finds the program a <c>#!</c> line runs the file with: the command's own name, or after
    * <c>env</c>, the first word that is not an option or a variable, as in
    * <c>#!/usr/bin/env -S python3 -u</c>.
    * </summary>
    * <param name="firstLine">The file's first line.</param>
    * <returns>The program's name, such as "python3"; null when the line is not a #! line or names none.</returns>
    */
    public static string? ReadInterpreter(string? firstLine)
    {
        if (firstLine is null || !firstLine.StartsWith("#!", StringComparison.Ordinal))
        {
            return null;
        }

        string[] words = firstLine[2..].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return null;
        }

        string command = Path.GetFileName(words[0]);
        if (command != "env")
        {
            return command.Length > 0 ? command : null;
        }

        // env's options, and the variables it sets, come before the program
        return words.Skip(1).Where(word => !word.StartsWith('-') && !word.Contains('=', StringComparison.Ordinal)).Select(Path.GetFileName).FirstOrDefault(word => !string.IsNullOrEmpty(word));
    }

    /**
    * <summary>
    * The name of an interpreter without its version: "python3.12" is "python", "pypy3" is
    * "pypy".
    * </summary>
    * <param name="interpreter">The interpreter's name.</param>
    * <returns>The name without the digits and dots that end it; the name as it is when nothing is left.</returns>
    */
    public static string WithoutVersion(string interpreter)
    {
        ArgumentNullException.ThrowIfNull(interpreter);
        string trimmed = interpreter.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', '.');
        return trimmed.Length > 0 ? trimmed : interpreter;
    }

    /**
    * <summary>
    * Finds the file type a modeline names: Vim's <c>vim: set ft=python :</c> (with
    * <c>filetype</c>, <c>syntax</c>, or <c>syn</c> too) in the first or last lines, or
    * Emacs's <c>-*- mode: python -*-</c> or <c>-*- python -*-</c> in the first line, or the
    * second after a <c>#!</c> line.
    * </summary>
    * <param name="head">The file's first lines, at least <see cref="ModelineLines"/> when it has them.</param>
    * <param name="tail">Its last lines, which may repeat some of the first in a short file.</param>
    * <returns>The name, such as "python" or "shell-script"; null when no modeline names one.</returns>
    */
    public static string? ReadModeline(IReadOnlyList<string> head, IReadOnlyList<string> tail)
    {
        ArgumentNullException.ThrowIfNull(head);
        ArgumentNullException.ThrowIfNull(tail);
        int emacsLine = head.Count > 0 && head[0].StartsWith("#!", StringComparison.Ordinal) ? 1 : 0;
        if (emacsLine < head.Count && ReadEmacsMode(head[emacsLine]) is { } mode)
        {
            return mode;
        }

        foreach (string line in head.Take(ModelineLines).Concat(tail.TakeLast(ModelineLines)))
        {
            if (ReadVimFileType(line) is { } fileType)
            {
                return fileType;
            }
        }

        return null;
    }

    /**
    * <summary>
    * Makes a regular expression of a glob that matches a whole file name, ignoring case:
    * <c>*</c> is any text and <c>?</c> one character.
    * </summary>
    * <param name="glob">The glob, such as "Dockerfile.*".</param>
    * <returns>The expression.</returns>
    */
    public static Regex NameGlob(string glob)
    {
        ArgumentNullException.ThrowIfNull(glob);
        StringBuilder pattern = new("^");
        foreach (char character in glob)
        {
            pattern.Append(character switch
            {
                '*' => ".*",
                '?' => ".",
                _ => Regex.Escape(character.ToString()),
            });
        }

        pattern.Append('$');
        return new Regex(pattern.ToString(), RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline, MatchTimeout);
    }

    /**
    * <summary>
    * Reads the file type of a Vim modeline in a line.
    * </summary>
    * <param name="line">The line.</param>
    * <returns>The first name its ft, filetype, syntax, or syn option gives, before any dot; null when it has none.</returns>
    */
    private static string? ReadVimFileType(string line)
    {
        Match modeline = VimModeline().Match(line);
        if (!modeline.Success)
        {
            return null;
        }

        Match option = VimFileTypeOption().Match(modeline.Groups["options"].Value);
        return option.Success ? option.Groups["name"].Value.Split('.')[0] : null;
    }

    /**
    * <summary>
    * Reads the mode of an Emacs mode line in a line.
    * </summary>
    * <param name="line">The line.</param>
    * <returns>The mode without "-mode", such as "python"; null when the line has none.</returns>
    */
    private static string? ReadEmacsMode(string line)
    {
        Match modeLine = EmacsModeLine().Match(line);
        if (!modeLine.Success)
        {
            return null;
        }

        string body = modeLine.Groups["body"].Value.Trim();
        string? mode;
        if (body.Contains(':', StringComparison.Ordinal))
        {
            Match variable = EmacsModeVariable().Match(body);
            mode = variable.Success ? variable.Groups["name"].Value : null;
        }
        else
        {
            // A mode line of one word names the mode alone
            mode = body.Length > 0 && !body.Any(char.IsWhiteSpace) ? body : null;
        }

        if (mode is not null && mode.EndsWith("-mode", StringComparison.OrdinalIgnoreCase))
        {
            mode = mode[..^"-mode".Length];
        }

        return string.IsNullOrEmpty(mode) ? null : mode;
    }

    /** <summary>A Vim modeline: vi:, vim:, Vim:, or ex: after the start or a space, with an optional version, then its options.</summary> */
    [GeneratedRegex(@"(?:^|\s)(?:vi|vim|Vim|ex)(?:[<=>]?\d+)?:\s*(?:set?\s+)?(?<options>.*)$", RegexOptions.CultureInvariant, 100)]
    private static partial Regex VimModeline();

    /** <summary>The option of a Vim modeline that names the file type.</summary> */
    [GeneratedRegex(@"(?:^|[\s:])(?:ft|filetype|syn|syntax)=(?<name>[A-Za-z0-9_.+-]+)", RegexOptions.CultureInvariant, 100)]
    private static partial Regex VimFileTypeOption();

    /** <summary>An Emacs mode line, -*- ... -*-.</summary> */
    [GeneratedRegex(@"-\*-(?<body>.*?)-\*-", RegexOptions.CultureInvariant, 100)]
    private static partial Regex EmacsModeLine();

    /** <summary>The mode variable of an Emacs mode line of variables, mode: python; ...</summary> */
    [GeneratedRegex(@"(?:^|;)\s*mode\s*:\s*(?<name>[^;\s]+)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 100)]
    private static partial Regex EmacsModeVariable();
}
