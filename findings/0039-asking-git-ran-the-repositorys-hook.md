# 0039: Asking git what it ignores ran a command the repository names

- **Date:** 2026-12-12
- **Status:** Resolved
- **Found in:** Phase 5, `file-tree`

## Context
The Explorer asks git which entries of each folder it ignores, with `git check-ignore -z --stdin` run in the folder. It does so as soon as termde opens a folder, before the user does anything.

## Symptoms
Found while checking the command by hand, before it was merged. In a repository with an index and this in its `.git/config`:

```
[core]
	fsmonitor = /path/to/hook.sh
```

`git check-ignore` ran `hook.sh` (git 2.56.1). Opening such a folder in termde, or starting termde in it, would have run its command as the user. `git clone` does not copy `.git/config`, but an unpacked archive or a shared folder can hold one, and a cloned repository can hold a bare repository in one of its folders, with a configuration of its own.

## Cause
`core.fsmonitor` names a command git runs whenever it reads the index, and `check-ignore` reads it to leave out tracked files. Git trusts the configuration of any repository the user owns.

## Resolution
`GitIgnoreChecker` (`src/Termde.Core/Explorer/GitIgnoreChecker.cs`) runs git with `-c core.fsmonitor=false`, which wins over the repository's value, and `-c safe.bareRepository=explicit`, so a bare repository found inside a folder is refused. `GitIgnoreCheckerTests.TheRepositorysHookIsNotRun` sets a hook and checks that it does not run.

Every later use of git on a folder the user has only opened needs the same: Phase 10's `vcs-provider-git` runs commands such as `git status` and `git diff`, which can run more than this one (`diff.external`, filters, text conversion), so it should wait for the workspace trust that Phase 5's `workspaces` adds.

## References
- https://git-scm.com/docs/git-config (`core.fsmonitor`, `safe.bareRepository`)
- https://git-scm.com/docs/git-check-ignore
- `docs/explorer.md`
