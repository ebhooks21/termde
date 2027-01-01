# Version control
In a git repository termde shows the branch in the status bar, the changed files in the Explorer, and the changed lines beside the text, without configuration. It needs `git` on the `PATH`; without it, nothing of this shows. Committing, the history, and branches come with the next features of Phase 10 ([plan.md](../plan.md)).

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

## Passwords
The git commands termde runs have no terminal, so git and ssh ask through termde: for a user name, a password, a passphrase, or whether to trust a host. What you type is shown as `*`, except a user name and the answer to a question. Escape answers nothing, and the command fails. Credential helpers you have configured are asked first, as always. Nothing termde does so far needs a password; the commands that reach other computers, and signed commits, will use this.

termde keeps no password and writes none to its log.

## Settings
| Setting | Values | Default | Meaning |
|---|---|---|---|
| `vcs.enabled` | `true` or `false` | `true` | Whether the branch, the changed files, and the changed lines are shown; off, git is not asked about them |
| `editor.change-marks` | `true` or `false` | `true` | Whether changed lines are marked; can differ by file type |

Both apply at once. The colors are in [themes.md](themes.md).

## How it is built
Nothing but `Termde.Vcs.Git` knows git. The rest is written against the contracts in `Termde.Sdk/VersionControl`, so another system can be added beside it.

- `IVersionControlProvider` finds the repository of a folder, reads its `RepositoryStatus` (the branch, the changed files, and the folders to watch), and gives a file as it was before the changes. It is told whether the repository is trusted, and must run nothing of one that is not.
- `VersionControlService` (`Termde.Core/VersionControl`) follows the repositories of the workspace's folders, on the loop thread, one reading at a time. A feature asks it with `Find(path)`, and a `FollowedRepository` says what happened to a file (`GetChange`) and whether something did below a folder (`HasChangesBelow`). `Changed` is raised after each reading.
- `LineChangeService` compares the file shown with its base, off the loop thread and 150 ms after the last edit, with `LineDiff` (`Termde.Core/Text`, Myers' algorithm). `LineChanges`, on the buffer, holds the marks and moves them with edits in between.
- `VersionControlView` shows the branch and has the command.
- `GitProvider` runs `git status --porcelain=v2 --branch -z`, which `GitStatusReader` reads, and `git cat-file --filters :0:path`. `GitRunner` runs git without the variables that would point it to another repository, with `GIT_OPTIONAL_LOCKS=0` so it writes nothing, and, for a repository that is not trusted, with the overrides of `GetGuardAsync` (`findings/0075`).
- `GitAskpass` answers git's and ssh's questions. `GetEnvironment()` gives the variables for a command that may ask: `GIT_ASKPASS` and `SSH_ASKPASS` name `termde-askpass`, beside the `termde` executable, which runs `termde --askpass QUESTION`. That sends the question through a Unix socket in a folder only the user can enter, and prints the answer. The question goes away when the program that asks does.
