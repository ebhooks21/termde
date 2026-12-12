# 0040: One oddly named file would have stopped the check of what git ignores

- **Date:** 2026-12-12
- **Status:** Resolved
- **Found in:** Phase 5, `file-tree`

## Context
The Explorer gives `git check-ignore -z --stdin` the names of a folder's entries, each ending in a NUL, so that names with spaces, quotes, or line breaks need no quoting.

## Symptoms
Found while checking the command by hand, before it was merged. With a file named `:(x)b.log` among the names:

```
fatal: Invalid pathspec magic 'x' in ':(x)b.log'
```

Git exits with 128, the code it also uses outside a repository, so the checker would have taken the folder for one outside a repository, and shown nothing in it as ignored.

## Cause
`check-ignore` reads the names as pathspecs, not as plain paths, and one that starts with `:` can carry options ("magic"). `--literal-pathspecs`, which turns that off elsewhere, is refused by this command (`pathspec magic not supported by this command: 'literal'`).

## Resolution
`GitIgnoreChecker` puts `./` before every name and takes it off the names git gives back; a pathspec that starts with `./` has no options (`src/Termde.Core/Explorer/GitIgnoreChecker.cs`). `GitIgnoreCheckerTests.NamesAreNotPatterns` checks names that start with `:(`, `:!`, `-`, and `*`.

## References
- https://git-scm.com/docs/gitglossary (pathspec)
- https://git-scm.com/docs/git-check-ignore
