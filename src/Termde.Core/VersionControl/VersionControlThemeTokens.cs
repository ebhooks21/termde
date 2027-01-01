/**
* VersionControlThemeTokens.cs
* Author: Eric Hooks, 2026
* Purpose: The theme tokens of version control: the branch, the marks beside changed lines, and
* the changed files in the Explorer.
*/

using Termde.Sdk.Themes;

namespace Termde.Core.VersionControl;

/**
* <summary>
* Registers the theme tokens of version control.
* </summary>
*/
public sealed class VersionControlThemeTokens : IThemeTokenContributor
{
    /** <summary>The branch of the file's repository, in the status bar: * when files changed, and how many commits it is ahead of and behind the one it follows.</summary> */
    public const string BranchToken = "statusbar.branch";

    /** <summary>The marks beside an editor's changed lines.</summary> */
    public const string LineToken = "editor.change";

    /** <summary>The mark beside an editor's line that version control does not have.</summary> */
    public const string LineAddedToken = "editor.change.added";

    /** <summary>The mark beside an editor's line that version control has otherwise.</summary> */
    public const string LineModifiedToken = "editor.change.modified";

    /** <summary>The mark where lines that version control has are gone from an editor.</summary> */
    public const string LineDeletedToken = "editor.change.deleted";

    /** <summary>The Explorer's files new to version control, and those renamed, in place of explorer.</summary> */
    public const string AddedToken = "explorer.added";

    /** <summary>The Explorer's files that changed, and the folders with one that did.</summary> */
    public const string ModifiedToken = "explorer.modified";

    /** <summary>The Explorer's files that version control no longer has after the next commit.</summary> */
    public const string DeletedToken = "explorer.deleted";

    /** <summary>The Explorer's files and folders that version control does not know.</summary> */
    public const string UntrackedToken = "explorer.untracked";

    /** <summary>The Explorer's files with two changes to choose from, as in a merge.</summary> */
    public const string ConflictedToken = "explorer.conflicted";

    /** <summary>A diff, over the editor area.</summary> */
    public const string DiffToken = "diff";

    /** <summary>A diff's lines that are new.</summary> */
    public const string DiffAddedToken = "diff.added";

    /** <summary>The part of a new line that differs from the line it took the place of.</summary> */
    public const string DiffAddedTextToken = "diff.added.text";

    /** <summary>A diff's lines that are gone.</summary> */
    public const string DiffDeletedToken = "diff.deleted";

    /** <summary>The part of a line that is gone that differs from the one in its place.</summary> */
    public const string DiffDeletedTextToken = "diff.deleted.text";

    /** <summary>The lines of a diff that say where in the file the next ones are.</summary> */
    public const string DiffPlaceToken = "diff.place";

    /** <inheritdoc/> */
    public IEnumerable<ThemeToken> GetTokens()
    {
        yield return new ThemeToken(BranchToken, "The branch of the file's repository, in the status bar: * when files changed, and how many commits it is ahead of and behind the one it follows.", ThemeStyle.Empty);
        yield return new ThemeToken(LineToken, "The marks beside an editor's changed lines, over its gutter.", ThemeStyle.Empty);
        yield return new ThemeToken(LineAddedToken, "The mark beside an editor's line that version control does not have.", new ThemeStyle { Foreground = ThemeColor.Green });
        yield return new ThemeToken(LineModifiedToken, "The mark beside an editor's line that version control has otherwise.", new ThemeStyle { Foreground = ThemeColor.Blue });
        yield return new ThemeToken(LineDeletedToken, "The mark where lines that version control has are gone from an editor.", new ThemeStyle { Foreground = ThemeColor.Red });
        yield return new ThemeToken(AddedToken, "The Explorer's files new to version control, and those renamed, in place of explorer.", new ThemeStyle { Foreground = ThemeColor.Green });
        yield return new ThemeToken(ModifiedToken, "The Explorer's files that changed, and the folders with one that did.", new ThemeStyle { Foreground = ThemeColor.Yellow });
        yield return new ThemeToken(DeletedToken, "The Explorer's files that version control no longer has after the next commit.", new ThemeStyle { Foreground = ThemeColor.Red });
        yield return new ThemeToken(UntrackedToken, "The Explorer's files and folders that version control does not know.", new ThemeStyle { Foreground = ThemeColor.Green });
        yield return new ThemeToken(ConflictedToken, "The Explorer's files with two changes to choose from, as in a merge.", new ThemeStyle { Foreground = ThemeColor.Red, Bold = true });
        yield return new ThemeToken(DiffToken, "A diff's text, over the editor area.", ThemeStyle.Empty);
        yield return new ThemeToken(DiffAddedToken, "A diff's lines that are new.", new ThemeStyle { Foreground = ThemeColor.Green });
        yield return new ThemeToken(DiffAddedTextToken, "The part of a new line that differs from the line it took the place of.", new ThemeStyle { Bold = true, Underline = true });
        yield return new ThemeToken(DiffDeletedToken, "A diff's lines that are gone.", new ThemeStyle { Foreground = ThemeColor.Red });
        yield return new ThemeToken(DiffDeletedTextToken, "The part of a line that is gone that differs from the one in its place.", new ThemeStyle { Bold = true, Underline = true });
        yield return new ThemeToken(DiffPlaceToken, "The lines of a diff that say where in the file the next ones are.", new ThemeStyle { Foreground = ThemeColor.Cyan });
    }
}
