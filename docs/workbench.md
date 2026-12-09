# The workbench
The workbench is what termde shows: the editor area, the status bar, and notifications. The core keeps it as a model (`IWorkbench`, implemented by `Workbench` in `Termde.Core/Views`) and hands the frontend immutable snapshots of it; the terminal frontend (`Termde.Tui`) only draws them and reports back how much room each region has. Nothing in the model knows about terminals, colors, or Spectre.Tui, so in Phase 18 the same snapshots can cross a connection to a frontend in another process.

## Snapshots
`IWorkbench.Current` is a `WorkbenchView`, a record that never changes once made:

| Part | What it holds |
|---|---|
| `Version` | Goes up by one with every change; `WorkbenchChanged` is published with it |
| `Focus` | The region with the keyboard focus (`Editor` for now; Phase 3 adds the side panel, bottom panel, and others) |
| `Editor` | The editor area: the text view on top (`ActiveView`), or, when no view is open, the hints: termde's name and version and the keys of a few commands (Show Key Bindings, Quit), taken from the bindings in effect |
| `Status` | The status bar's segments, each left or right aligned |
| `Notifications` | The notifications on screen, newest last |

A `TextView` carries its id, title, total line count, the first visible line, and only the lines that fit: the frontend tells the model each region's size with `SetViewportSize`, so a snapshot never copies a whole document.

Text is made of `StyledLine`s, each a list of `StyledSpan`s: text with a **style token** rather than a color. Each frontend decides how a token looks; in the terminal:

| Token | Constant | Drawn as |
|---|---|---|
| `""` | `StyleTokens.Default` | the terminal's own colors |
| `text.heading` | `Heading` | bold |
| `text.muted` | `Muted` | grey |
| `text.keys` | `Keys` | bold |
| `text.error` | `Error` | red |
| `text.warning` | `Warning` | yellow |
| `statusbar` | `StatusBar` | reverse video |
| `statusbar.pending-keys`, `statusbar.message` | `StatusBarPendingKeys`, `StatusBarMessage` | reverse video, bold |

Unknown tokens draw in the default style. Phase 3 (`theme-tokens`) moves these choices into the theme.

## Drawing
The terminal frontend draws a frame after each batch of events (keys, a resize, posted work, a timer), and only when the snapshot's version or the terminal's size changed, so an idle termde writes nothing. Spectre.Tui's renderer then writes only the cells that differ from the last frame. After a resize or a resume the screen is cleared and painted in full, because the renderer assumes the screen still shows its last frame (`findings/0021`).

The layout is the editor area above a one-row status bar. A text view uses the editor area's first row for its title and, at the right, the lines shown (`3-24 of 140`). Notifications are boxes at the bottom right of the editor area, at most 60 columns wide and six lines of wrapped text, the newest lowest; on a screen narrower than 18 columns they are not drawn.

## Text views
A feature shows read-only text with `OpenTextView(id, title, lines)`. Views stack: opening one puts it on top, and opening an id that is already open moves it to the top where it was scrolled to. The key bindings view (`keys.showBindings`, Ctrl+K Ctrl+S) is the first: it shows what `termde --list-keys` prints, with headings and problems styled, and refreshes when the bindings change while it is on top. The editor's own views replace the hints in Phase 3 (`editor-view`).

| Command | Default keys |
|---|---|
| `view.scrollUp`, `view.scrollDown` | `up`, `down` |
| `view.pageUp`, `view.pageDown` | `pageup`, `pagedown` |
| `view.scrollToTop` | `home`, `ctrl+home` |
| `view.scrollToBottom` | `end`, `ctrl+end` |
| `view.close` | `escape` |

All of them apply only while a text view is open (the condition `textViewFocus`).

## Context keys
| Key | True when |
|---|---|
| `editorFocus` | the editor area has the focus |
| `textViewFocus` | the editor area has the focus and shows a text view |

## Status bar
`SetStatus` adds or replaces a segment by id, and `RemoveStatus` takes it away. Segments are drawn in the order they were added: left ones from the left edge, right ones ending at the right edge. The workbench keeps two itself:

- the key sequence in progress (`keys.pending`, at the right), from `PendingKeysChanged`;
- a message (`workbench.message`, at the left) set with `ShowStatusMessage(text, duration)`. A sequence that was dropped, such as Ctrl+K followed by an unbound key, shows `ctrl+k x is not bound to a command` for five seconds.

## Notifications
Every notification (`NotificationPosted`, and those posted before the frontend started) is shown, at most three at a time, for 5 seconds (information), 10 seconds (warnings), or 15 seconds (errors). All of them stay in the log and in `INotificationService.Recent`.

## Threads
`Current` can be read from any thread. Everything else, like the rest of the editor's state, belongs to the loop thread: code on another thread hands its change to the loop with `IEditorLoop.Post` ([commands.md](commands.md#threads)). The workbench does so itself for the events it follows, so they may be published from any thread.

## What comes later
The cursor, menus, and dialogs join the model with the Phase 3 features that produce them (`editor-view`, `menu-bar`, `dialog-framework`), and so do the other regions (`application-layout`).
