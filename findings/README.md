# Findings
Errors and issues found during development, one file per finding, so they can be looked up later instead of rediscovered. Spike results are recorded here too, as a summary finding that links the issues the spike found.

## Adding a finding
1. Copy `TEMPLATE.md` to `NNNN-short-title.md`, using the next number.
2. Fill in every section, including the exact error text.
3. Add a row to the index below, and update its status when it changes.

## Index
| # | Title | Status |
|---|---|---|
| [0001](0001-file-header-doc-comment-warning.md) | `/** */` file headers fail the build with CS1587 | Resolved |
| [0002](0002-dotnet-test-requires-testing-platform.md) | `dotnet test` fails with xUnit v3 4.x under the VSTest runner | Resolved |
| [0003](0003-spectre-tui-spike-results.md) | Spectre.Tui spike results | Resolved |
| [0004](0004-spectre-tui-app-input-not-enough.md) | Spectre.Tui.App's built-in input cannot support an IDE | Resolved |
| [0005](0005-spectre-tui-app-idle-cpu.md) | Spectre.Tui.App uses about 40% of a CPU core while idle | Resolved |
| [0006](0006-dotnet-sigcont-turns-raw-mode-off.md) | .NET turns raw mode off when the process is resumed (SIGCONT) | Resolved |
| [0007](0007-termination-signals-leave-terminal-broken.md) | SIGTERM and SIGHUP leave the terminal on the alternate screen with mouse reporting on | Resolved |
| [0008](0008-setstring-replaces-cell-style.md) | Spectre.Tui's `SetString` replaces the whole cell style | Resolved |
| [0009](0009-scrolling-rewrites-whole-screen.md) | Scrolling rewrites the whole screen, about 12 KB per frame | Open |
| [0010](0010-libraryimport-char-field-not-blittable.md) | `LibraryImport` rejects a struct with a `char` field (SYSLIB1051) | Resolved |
| [0011](0011-chords-taken-before-termde.md) | Some key chords never reach termde: the window manager and the terminal take them first | Resolved |
| [0012](0012-nerd-font-icons-depend-on-terminal-font.md) | Nerd Font icons drawn small and unevenly: they depend on the terminal's fonts | Resolved |
| [0013](0013-hang-up-write-crashes-termde.md) | Closing the terminal crashed termde: writes to a hung-up terminal fail | Resolved |
| [0014](0014-generic-host-startup-cost.md) | The .NET Generic Host adds about 90 ms to startup | Open |
| [0015](0015-child-processes-open-the-terminal.md) | External programs can open termde's terminal even with every stream redirected | Resolved |
| [0016](0016-clipboard-tools-keep-output-open.md) | Clipboard tools keep running after copying and hold the output pipes open | Resolved |
| [0017](0017-no-trash-on-tmpfs.md) | Files on /tmp and other internal mounts cannot be moved to the trash | Resolved |
| [0018](0018-ampersand-in-file-header.md) | An `&` in a `/** */` file header fails the build (CS1570) | Resolved |
| [0019](0019-tomlyn-deserializer-accepts-duplicate-keys.md) | Tomlyn's deserializer accepts keys and tables defined twice | Resolved |
| [0020](0020-escape-x-is-alt-not-a-control-string.md) | Escape followed by X or ^ is an Alt chord, not a control string | Resolved |
| [0021](0021-spectre-tui-renderer-assumes-its-last-frame.md) | Spectre.Tui's renderer writes only what changed, starting from a blank screen | Resolved |
| [0022](0022-ansi-terminal-flushes-from-its-constructor.md) | Spectre.Tui's `AnsiTerminal` flushes from its constructor | Resolved |
| [0023](0023-first-keystroke-allocated-96-kb.md) | A buffer's first typed character allocated 96 KB | Resolved |
| [0024](0024-default-encodings-replace-silently.md) | .NET's default encodings replace what they cannot convert, silently | Resolved |
| [0025](0025-atomic-save-bypasses-read-only.md) | Saving by renaming a temporary file gets around a read-only file's permissions | Resolved |
| [0026](0026-platform-analyzer-ignores-xunit-skips.md) | The platform compatibility analyzer does not count xUnit skips as guards | Resolved |
| [0027](0027-filesystemwatcher-inotify-instance-each.md) | Each FileSystemWatcher takes an inotify instance of its own on Linux | Resolved |
| [0028](0028-unicode-icons-from-fallback-fonts.md) | The first Unicode icons were drawn from fallback fonts and looked small | Resolved |
| [0029](0029-spectre-tui-shows-cursor-before-moving-it.md) | Spectre.Tui shows the cursor before moving it, and leaves it on while drawing | Resolved |
| [0030](0030-layered-tokens-bring-their-parents-styles.md) | A token drawn over another brings its parents' styles, which win over the layer | Resolved |
| [0031](0031-reload-reported-modified-then-saved.md) | Reloading an unmodified buffer reported it modified, then saved | Resolved |
| [0032](0032-bindings-differing-by-arguments-read-alike.md) | Bindings of one command that differ only in their arguments read alike in the key bindings report | Resolved |
| [0033](0033-ctrl-q-fallback-quits-from-a-dialog.md) | Ctrl+Q's fallback quit termde while a dialog was open | Resolved |
| [0034](0034-ctrl-digits-arrive-as-other-keys.md) | Ctrl+2 to Ctrl+8 arrive as other keys, not as nothing | Resolved |
| [0035](0035-pty-checks-reached-the-desktop-clipboard.md) | The pseudo-terminal checks ran with the desktop's display, so copies would reach its clipboard | Resolved |
| [0036](0036-typing-over-a-bracket-split-the-undo-step.md) | Typing over a closing bracket split the typing's undo step | Resolved |
| [0037](0037-ctrl-q-fallback-skipped-the-unsaved-question.md) | Ctrl+Q's fallback would have quit past the question about unsaved changes | Resolved |
| [0038](0038-failed-quit-from-the-menu-left-no-way-out.md) | A quit command that failed from the menu or the palette would have left no way out | Resolved |
| [0039](0039-asking-git-ran-the-repositorys-hook.md) | Asking git what it ignores ran a command the repository names | Resolved |
| [0040](0040-one-file-name-stopped-the-ignore-check.md) | One oddly named file would have stopped the check of what git ignores | Resolved |
| [0041](0041-opening-a-pipe-froze-termde.md) | Opening a named pipe froze termde | Resolved |
| [0042](0042-two-tests-depended-on-the-thread-pool.md) | Two tests failed when the thread pool was busy, or very quick | Resolved |
| [0043](0043-fuzzy-filter-traced-every-match.md) | The pick list's filter was too slow for a workspace's files | Resolved |
| [0044](0044-explorer-test-selected-a-file-a-listing-removed.md) | An Explorer test selected a file that an older listing then removed | Resolved |
| [0045](0045-startup-awaits-resumed-off-the-loop.md) | What the startup awaited resumed on the thread pool, beside the startup | Resolved |
| [0046](0046-reveals-expanded-folders-of-editors-shown-in-passing.md) | Restoring a session expanded the folders of editors that were on top only in passing | Resolved |
| [0047](0047-status-messages-cut-short-beside-more-segments.md) | Status messages were cut short once the status bar had more segments | Resolved |
| [0048](0048-first-lines-of-a-language-ran-out-of-time.md) | A language's first lines ran out of time on a busy machine | Resolved |
| [0049](0049-loading-a-grammar-held-the-editor-up.md) | Loading a grammar held the editor up | Resolved |
| [0050](0050-explorer-test-checked-the-selection-too-early.md) | An Explorer test checked the selection before the command made it | Resolved |
| [0051](0051-sixteen-color-terminals-were-sent-256-colors.md) | Terminals with 16 colors were sent 256-color codes | Resolved |
| [0052](0052-replayed-keys-were-resolved-too-early.md) | Replayed keys were resolved before the command ahead of them ran | Resolved |
| [0053](0053-vim-without-a-screen-has-no-view.md) | Vim without a screen has no view to compare with | Resolved |
| [0054](0054-indenting-again-flattened-makefiles.md) | Indenting lines again flattened files it knew nothing about | Resolved |
| [0055](0055-text-objects-counted-brackets-in-strings.md) | Text objects counted brackets in strings just typed | Resolved |
| [0056](0056-tests-passed-commands-that-threw.md) | Vim's tests passed commands that threw | Resolved |
| [0057](0057-comparing-with-vim-carried-state.md) | Comparing with Vim carried state from case to case | Resolved |
| [0058](0058-word-motions-did-not-end-macros.md) | Word motions at the text's end did not end a macro | Resolved |
| [0059](0059-pty-waits-hid-escape-read-as-alt.md) | A terminal check hid that Escape was read as Alt | Resolved |
| [0060](0060-settings-went-on-before-they-applied.md) | A changed setting could be used before it applied | Resolved |
| [0061](0061-new-lists-in-views-published-forever.md) | A list made anew in the editor input's view published forever | Resolved |
| [0062](0062-vim-comparison-ran-in-ex-mode.md) | The comparison with Vim ran in Ex mode, where lines mean something else | Resolved |
| [0063](0063-checks-depended-on-the-machines-speed.md) | Two checks failed on a busy machine | Resolved |
| [0064](0064-undo-groups-slowed-with-each-edit.md) | An undo group took longer with each edit | Resolved |
| [0065](0065-vim-comparison-waited-for-a-key.md) | The comparison with Vim ended without results | Resolved |
| [0066](0066-menu-edits-lost-selected-characters.md) | Copy and Cut from a menu left out characters selected in Visual mode | Resolved |
| [0067](0067-circular-services-hung-at-start.md) | termde hung as it started, with services that needed each other | Resolved |
| [0068](0068-speed-test-beside-others.md) | A speed test failed now and then in the whole suite | Resolved |
| [0069](0069-empty-parameters-refused.md) | rust-analyzer was killed on exit, as it refused to shut down | Resolved |
| [0070](0070-no-underline-color-in-spectre.md) | Spectre.Tui has no color for underlines | Resolved |
| [0071](0071-starting-server-counted-as-unable.md) | A server asked while it started never completed | Resolved |
| [0072](0072-test-counted-messages-of-edits.md) | A test counted on two edits going in one message | Resolved |
| [0073](0073-outline-waited-for-nothing.md) | The outline waited for files it did not have to read | Resolved |
| [0074](0074-session-check-fails-rarely.md) | The check that a workspace reopens as it was fails rarely | Resolved |
| [0075](0075-git-runs-filters-of-a-plain-folder.md) | Telling what changed runs more of a repository's configuration than its file monitor | Resolved |
