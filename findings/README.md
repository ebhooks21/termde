# Findings
Errors and issues found during development, one file per finding, so they can be looked up later instead of rediscovered.

## Adding a finding
1. Copy `TEMPLATE.md` to `NNNN-short-title.md`, using the next number.
2. Fill in every section, including the exact error text.
3. Add a row to the index below, and update its status when it changes.

## Index
| # | Title | Status |
|---|---|---|
| [0001](0001-file-header-doc-comment-warning.md) | `/** */` file headers fail the build with CS1587 | Resolved |
| [0002](0002-dotnet-test-requires-testing-platform.md) | `dotnet test` fails with xUnit v3 4.x under the VSTest runner | Resolved |
