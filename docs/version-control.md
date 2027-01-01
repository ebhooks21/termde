# Version control
In a git repository termde shows the branch in the status bar, the changed files in the Explorer, and the changed lines beside the text, without configuration. The Source Control view lists what changed, shows how, stages, and commits. It needs `git` on the `PATH`; without it, nothing of this shows. The history and branches come with the next features of Phase 10 ([plan.md](../plan.md)).

## What it shows
**The branch** is at the left of the status bar, before the file:

```
 ⎇ main* ↑2 ↓1 │ src/app.cs ●
```

- `*` says that files changed, are staged, or are not known to git.
- `↑2` is how many commits the branch has that its upstream has not, and `↓1` the other way round, as of the last fetch: termde does not fetch.
- With a commit checked out and no branch, its first seven digits show; before the first commit without a branch, `no commit`.
- It is the branch of the repository the file shown is in, or else of the first workspace folder that has one.

**The Explorer** draws changed files in color, with git's letter at the row's right end:

| Letter | The file | Token |
|---|---|---|
| `M` | changed | `explorer.modified` |
| `A`, `R` | is staged as new, or under another name | `explorer.added` |
| `U` | is not known to git | `explorer.untracked` |
| `D` | is deleted, but still there, as after `git rm --cached` | `explorer.deleted` |
| `!` | has a conflict to resolve | `explorer.conflicted` |

A folder with a change somewhere below it is in the color of a changed file, without a letter. What git ignores is dimmed, as before ([explorer.md](explorer.md)).

**The editor** marks changed lines between the line number and the text:

| Mark | ASCII style | The line | Token |
|---|---|---|---|
| `▎` | `+` | is new | `editor.change.added` |
| `▎` | `~` | was another | `editor.change.modified` |
| `▁` | `_` | had lines after it that are gone | `editor.change.deleted` |
| `▔` | `^` | is the first, and had lines before it that are gone | `editor.change.deleted` |

Lines are compared with the file as it is staged, as in VS Code: staging a change takes its marks away. They follow what you type, without saving. Lines changed together with others added or removed beside them all count as changed. With `editor.line-numbers = "off"` the marks are in the sign column, where no problem has its sign. A file git does not know has no marks, and neither has one in more than about 2000 changes, which shows as changed in one piece.

## The Source Control view
`ctrl+k g` shows it in the side panel, as do its icon and **VCS > Show Source Control**:

```
▾ Staged (1)
   app.cs  src          M
▾ Changes (2)
   app.cs  src          M
   notes.txt            U
```

- **Staged** is what the next commit has, and **Changes** what it has not. A file can be in both. Files with a conflict are under **Conflicts**, above them.
- A file's name comes first and its folder after it; one renamed says what it was. The letters are those of the Explorer.
- A folder with nothing but files git does not know is one item, which opens to the files in it.
- With more than one repository, each with changes is an item at the top.

| Key | Command | What it does |
|---|---|---|
| `enter`, `space` | | Shows how the file changed ([below](#how-a-file-changed)); `space` and a click keep the focus in the view. A file with a conflict opens itself, as that is where the conflict is resolved |
| `s` | `vcs.stage` | Stages the file, or all files of the group selected |
| `u` | `vcs.unstage` | Takes what is staged of it back, leaving the file as it is |
| `delete` | `vcs.discard` | Discards the changes, after asking |
| `o` | `vcs.openFile` | Opens the file |
| `c` | `vcs.commit` | Commits ([below](#committing)) |

They are in the view's context menu too (right click, or `shift+f10`). The VCS menu has **Stage All** (`vcs.stageAll`) and **Unstage All** (`vcs.unstageAll`), which are for the repository of the item selected, or else of the file shown, or else the first.

**Staging** takes the file as it is on disk; termde says so when it has unsaved changes. Staging a file with a conflict tells git that it is resolved, so termde asks first when the marks of the conflict are still in it. Stage All leaves files with conflicts out.

**Discarding** puts a file back as it is staged, or as it was last committed when nothing of it is. What is lost cannot be brought back, so the question has Cancel selected. Files git does not know go to the trash instead. What is staged is not discarded: unstage it first.

## How a file changed
The diff opens in a tab, one file at a time: under **Staged**, what is staged compared with the last commit; under **Changes**, the file on disk compared with what is staged. **VCS > Open Changes** (`vcs.openChanges`) shows it for the file in the editor.

```
On disk, compared with what is staged: +1 -1

@@ -17,7 +17,7 @@
 17  17   line 17
 18  18   line 18
 19  19   line 19
 20     - line 20
     20 + line twenty
 21  21   line 21
```

Changes come with three lines around them. Lines that are gone have `-`, and new ones `+`; where a line took the place of another, the part that differs is marked in both. Long lines go on in the next row. The diff follows the file as it is saved or staged. Saved means saved: what is only typed is not in it.

| Key | Command | What it does |
|---|---|---|
| `n`, `p`; `] c`, `[ c` with the Vim preset | `diff.nextChange`, `diff.previousChange` | Goes to the next or previous change |
| `t` | `diff.toggleSideBySide` | Puts the two versions beside each other, or in one column again. `vcs.diff-layout` is how a diff begins |
| `enter` | `diff.openFile` | Opens the file at the change |
| `s`, `u`, `delete`, `c` | | As in the Source Control view, for the file shown |

A binary file, one over 5 MiB, and one of which only the line endings or the encoding changed say so instead. Files are compared as text in the new version's encoding.

## Committing
`c` in the view or a diff, or **VCS > Commit**, asks for a title and a message:

```
┌─ Commit on main ──────────────────────────────────────────┐
│ 2 files go into the commit.                               │
│ Title                                                     │
│ > Keep the cursor in sight                                │
│ Message                                                   │
│ > It was lost when the window got lower.                  │
│                                                           │
│                 [ Commit ]  [ Cancel ]                    │
└───────────────────────────────────────────────────────────┘
```

- Enter goes from the title to the message, and makes a new line there. **Ctrl+S** commits from either; so does the button, which Tab reaches.
- An empty line goes between the title and the message. Lines are not broken for you, and a line that starts with `#` stays.
- With nothing staged, termde offers to stage everything and commit it. The files are staged when you commit, not before.
- A file with a conflict has to be resolved and staged first. A merge's commit begins with the message git proposes.
- Escape closes the dialog and keeps what you typed until you commit, or termde ends.

**VCS > Amend Last Commit** (`vcs.amend`) makes the last commit again, with what is staged added and its message to change. When the upstream has the commit already, the dialog says so: the branches then differ.

**When a commit fails**, as when a hook refuses it, a notification says why, and all that git and the hook printed is in the tab **Git Output**. What you typed is there the next time.

Hooks run as they do in a shell, one thing at a time. A hook that does not end is stopped with **VCS > Stop Running Operation** (`vcs.cancel`).

## Staying current
termde reads a repository again shortly after:

- something in its `.git` folder changed: a commit, a checkout, a fetch, or a change staged, by any program;
- a file is saved in termde, an open file changed on disk, or something in a folder shown in the Explorer changed;
- the terminal gets the focus again, where it says so;
- **Git: Refresh** (`vcs.refresh`) in the command palette.

So a file that another program changes in a folder that is out of sight shows at the next of these. In a big repository readings are spaced out, so git is never busy for more than about a quarter of the time. Reading writes nothing to the repository, and never makes a git command of yours wait.

A repository is looked for from each workspace folder upward. Repositories inside a folder, submodules included, are not looked for: add one as a folder of the workspace to follow it. `status.showUntrackedFiles` in your git configuration is respected.

## Trust
A repository's own configuration can name programs that git runs, even to tell what changed: a file monitor, filters, and hooks. So:

- **In a workspace you do not trust**, git is not asked at all, and nothing of this shows ([workspaces.md](workspaces.md#trust)). Trusting the workspace shows it at once.
- **In a workspace you trust**, git runs as it does in your shell.
- **In a folder that is no workspace**, which termde does not ask about, git runs with everything off that the repository's own configuration names, and does not look into submodules. Filters of your own configuration, such as Git LFS's, still run. A file with a filter of the repository's own can show as changed there when it is not.

**Changing a repository is different:** a commit without its hooks, or a file staged without its filter, would be a wrong one. So in a folder that is no workspace, when the repository names programs, termde says which before the first change, such as `the hook pre-commit`, and asks whether they may run. The answer is for that repository until termde ends; without leave nothing is done. Nothing is asked when the repository names none.

## Passwords
The git commands termde runs have no terminal, so git and ssh ask through termde: for a user name, a password, a passphrase, or whether to trust a host. What you type is shown as `*`, except a user name and the answer to a question. Escape answers nothing, and the command fails. Credential helpers you have configured are asked first, as always. Signed commits use this, as will the commands that reach other computers.

termde keeps no password and writes none to its log.

## Settings
| Setting | Values | Default | Meaning |
|---|---|---|---|
| `vcs.enabled` | `true` or `false` | `true` | Whether the branch, the changed files, and the changed lines are shown; off, git is not asked about them, and nothing can be committed |
| `vcs.diff-layout` | `unified` or `side-by-side` | `unified` | Whether a diff shows the two versions in one column or beside each other |
| `editor.change-marks` | `true` or `false` | `true` | Whether changed lines are marked; can differ by file type |

All apply at once. The colors are in [themes.md](themes.md).

## How it is built
Nothing but `Termde.Vcs.Git` knows git. The rest is written against the contracts in `Termde.Sdk/VersionControl`, so another system can be added beside it.

- `IVersionControlProvider` finds the repository of a folder, reads its `RepositoryStatus` (the branch, the changed files, and the folders to watch), gives a file as it is staged or committed, and stages, restores, and commits. It is told whether the repository is trusted. Reading must run nothing of one that is not; `GetProgramsAsync` names what changing it would run, and `VersionControlActions` asks the user.
- `VersionControlService` (`Termde.Core/VersionControl`) follows the repositories of the workspace's folders, on the loop thread, one reading at a time. A feature asks it with `Find(path)`, and a `FollowedRepository` says what happened to a file (`GetChange`) and whether something did below a folder (`HasChangesBelow`). `Changed` is raised after each reading.
- `LineChangeService` compares the file shown with its base, off the loop thread and 150 ms after the last edit, with `LineDiff` (`Termde.Core/Text`, Myers' algorithm). `LineChanges`, on the buffer, holds the marks and moves them with edits in between.
- `VersionControlView` shows the branch and has the command.
- `SourceControlView` lists the changes, as a tree provider, and knows which are selected (`GetSelectionAsync`). `VersionControlActions` does things to them, one at a time, with the questions; the repositories are read again after each. `VersionControlCommands` has the commands, keys, and menu items.
- `DiffView` reads the two versions off the loop thread, and `FileDiff` compares them with `LineDiff` and lays the rows out for the width of the tab, which the workbench asks for again when that changes (`Workbench.ShowTextView`).
- The commit dialog is a `Form` ([workbench.md](workbench.md#dialogs)).
- `GitProvider` runs `git status --porcelain=v2 --branch -z`, which `GitStatusReader` reads, and `git cat-file --filters :0:path` (`HEAD:path` for the last commit's). Files to change are given to `git add`, `reset`, and `restore` on the standard input, with `--pathspec-from-file`, so there can be any number with any name; the message too, with `commit --file=-`. `GitRunner` runs git without the variables that would point it to another repository, with `GIT_OPTIONAL_LOCKS=0` so it writes nothing, and, for a repository that is not trusted, with the overrides of `GetGuardAsync` (`findings/0075`).
- `GitAskpass` answers git's and ssh's questions. `GetEnvironment()` gives the variables for a command that may ask: `GIT_ASKPASS` and `SSH_ASKPASS` name `termde-askpass`, beside the `termde` executable, which runs `termde --askpass QUESTION`. That sends the question through a Unix socket in a folder only the user can enter, and prints the answer. The question goes away when the program that asks does.
