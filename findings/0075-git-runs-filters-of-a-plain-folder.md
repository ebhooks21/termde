# 0075: Telling what changed runs more of a repository's configuration than its file monitor

- **Date:** 2026-12-31
- **Status:** Resolved
- **Found in:** Phase 10, `vcs-provider-git`

## Context
`findings/0039` has termde turn off `core.fsmonitor`, which a repository's own configuration can set to a program, when it asks git what is ignored. The branch and the changed files come from `git status`, also in a folder that is no workspace, which termde does not ask the user to trust.

## Symptoms
With only `core.fsmonitor` off, `git status` in a repository with `filter.NAME.clean` in `.git/config` and a matching line in `.gitattributes` still ran that program. So opening an unpacked folder could have run its author's commands.

## Cause
To tell whether a file changed whose time differs from the index's, git reads it, through the clean filter its attributes name. It also runs the `post-index-change` hook when it writes the index, and reads the files of a submodule in the submodule's own configuration, with that one's monitor and filters. Filters have any name, so no fixed list of settings turns them off, and a name may contain `=`, which `git -c` cannot express.

## Resolution
For a repository that is not trusted, termde first lists the names of the settings (`git config --list --name-only --show-scope --includes -z`, which runs nothing). Each filter that the `local` or `worktree` configuration names is set to an empty command, which is none, along with no monitor and no hooks. The overrides go in `GIT_CONFIG_COUNT`, `GIT_CONFIG_KEY_n`, and `GIT_CONFIG_VALUE_n`, which allow any name. Submodules' files are left alone with `--ignore-submodules=dirty`. Filters of the user's own configuration still run. In a workspace that is not trusted, git is not asked at all.

## References
- `src/Termde.Vcs.Git/GitRunner.cs` (`GetGuardAsync`)
- `tests/Termde.Vcs.Git.Tests/GitProviderTests.cs` (`AnUntrustedRepositoryRunsNothing`)
- `findings/0039`
- <https://git-scm.com/docs/gitattributes#_filter>
