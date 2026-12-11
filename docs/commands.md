# Commands, conditions, and events
Everything the user can do in termde is a command: key bindings, menu items, the command palette, Vim command-line commands, mouse actions, and plugins all run commands by id. This guide is for developers adding commands to a built-in feature; the plugin guide (Phase 17) builds on it.

The contracts are in `Termde.Sdk` (`Commands/`, `Context/`, `Events/`, `Notifications/`) and the implementations in `Termde.Core`.

## Defining a command
A command is a `CommandDefinition`:

```csharp
new CommandDefinition
{
    Id = "editor.goToLine",                 // unique; referenced by key bindings and configuration
    Title = "Go to Line",                   // the palette shows "Category: Title"
    Category = "Go",
    Enablement = "editorFocus",             // when it applies; null or empty means always
    Parameters =
    [
        new CommandParameter("line", CommandParameterKind.WholeNumber, "the line to go to", IsRequired: true),
        new CommandParameter("select", CommandParameterKind.Boolean, "select the line"),
    ],
    Handler = CommandDefinition.Run(invocation =>
    {
        long line = invocation.Arguments.GetWholeNumber("line")!.Value;
        bool select = invocation.Arguments.GetBoolean("select") ?? false;
        // ...
    }),
}
```

- **Ids** are two or more dot-separated words, each starting with a lowercase letter and continuing with letters and digits: `file.save`, `buffer.next`, `view.toggleVimMode`. Plugins prefix their own name: `myPlugin.doThing`.
- **Handlers** are `ValueTask`-returning delegates; `CommandDefinition.Run` wraps code that finishes at once. Asynchronous handlers take a `CancellationToken`, which is canceled when the user cancels the command.
- **Dialogs** hold every command back while one is open, except those marked `AvailableInDialogs`, which are the dialogs' own (`dialog.accept`, `dialog.cancel`, and the rest; [workbench.md](workbench.md#dialogs)).
- **Parameters** have a name (a lowercase letter followed by letters and digits), a type (`Text`, `WholeNumber`, `Boolean`), a description, and whether they are required. The command palette asks for the required ones in prompts, showing the description, and leaves the others to their defaults ([workbench.md](workbench.md#command-palette)). Arguments are passed by name; before the handler runs, they are checked against the parameters and converted (text `"42"` becomes 42, `"true"` becomes true, numbers become text for a text parameter), so a handler can rely on the types. Unknown, missing, and badly typed arguments are refused with one message that lists every problem.

A feature provides its commands through an `ICommandContributor` registered in the service container (`TermdeHost.AddCommandSystem`). They are registered when the host starts, and an invalid id, parameter, or condition, or a duplicate id, stops termde at startup with a message that names the command.

## Running a command
```csharp
CommandResult result = await dispatcher.ExecuteAsync("editor.goToLine", CommandArguments.Empty.With("line", 42), CommandSource.Palette);
```

`ICommandDispatcher.ExecuteAsync` never throws. Each outcome is reported to the user through a notification, and the result says what happened:

| Outcome | When | Notification |
|---|---|---|
| `Succeeded` | the handler finished | none |
| `NotFound` | no command has the id | error |
| `Disabled` | the enablement condition is false, or a dialog is open and the command is not one of its own (unless the source is `CommandSource.Program`) | information |
| `InvalidArguments` | an argument is unknown, missing, or of the wrong type | error, listing every problem |
| `Failed` | the handler threw a `CommandException` | warning with the exception's message, as it is |
| `Failed` | the handler threw any other exception | error "Title failed: message (details are in the log)", with the stack trace in the log |
| `Canceled` | the caller's token was canceled | none |

Throw `CommandException` for an expected failure the user should simply read ("Nothing to save."). `ICommandDispatcher.IsEnabled` tells menus and the command palette whether a command applies right now: its condition holds, and no dialog is open unless the command is available in dialogs. Every run is announced as a `CommandExecuted` event.

## Conditions
Enablement conditions and the `when` conditions of key bindings ([keymaps.md](keymaps.md)) are written in a small language over **context keys**: named values that the part of termde owning a piece of state keeps up to date through `IContextKeys` (for example `editorFocus`, `vimMode`, `projectType`).

| Condition | True when |
|---|---|
| `editorFocus` | the key is true, a non-empty string, or a non-zero number (a missing key is false) |
| `projectType == dotnet` | the key's value, as text, is `dotnet` (true and false compare as `true` and `false`) |
| `language != 'c#'` | the value differs, or the key is missing; quote values with spaces or operator characters, `\` escapes a quote |
| `!vimMode` | not |
| `editorFocus && !vimMode` | both (`&&` binds tighter than `\|\|`) |
| `vimMode \|\| (editorFocus && readOnly)` | either; parentheses group |
| `true`, `false`, empty | constants; an empty condition is always true |

Keys are a letter or underscore followed by letters, digits, underscores, and dots (`git.hasChanges`). Context values are booleans, strings, or whole numbers. Conditions are parsed once, when a command is registered, and a mistake is reported with its column: `Expected '&&' (a single '&' is not an operator) at column 13 of "editorFocus & vimMode".`

## Events
`IEventBus` connects termde's parts without them knowing about each other. An event is any object, usually a record named for what happened; each feature defines its events next to the state they describe. Subscribers receive events of their type and of derived types (a subscriber of `object` receives all of them).

```csharp
using IDisposable subscription = events.Subscribe<QuitRequested>(_ => ...);
events.Publish(new QuitRequested());
```

Delivery is synchronous, in subscription order, on the publishing thread, so subscribers must be quick. A subscriber that throws is logged and skipped. The events so far: `CommandExecuted`, `ConfigurationChanged`, `ContextKeyChanged`, `KeymapChanged`, `KeysNotBound`, `NotificationPosted`, `PendingKeysChanged`, `QuitRequested`, `TerminalFocusChanged`, `TextPasted`, and `WorkbenchChanged`. The context keys so far are `editorFocus` and `textViewFocus` ([workbench.md](workbench.md#context-keys)).

## Threads
The editor's state belongs to the frontend's loop thread. Commands started from the loop (by a key, the mouse, or a menu) run on it, and because the loop installs a synchronization context and the dispatcher keeps it, an asynchronous command continues on the loop thread after each `await`. Code in a command should therefore not use `ConfigureAwait(false)` before touching editor state. Library code that only does I/O, such as the process runner, may. Code running on another thread, such as a file watcher or a timer, hands its work to the loop with `IEditorLoop.Post` ([configuration.md](configuration.md#threads)).
