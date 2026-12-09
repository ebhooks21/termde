/**
* IContextKeys.cs
* Author: Eric Hooks, 2026
* Purpose: Declares the context keys: named values that describe termde's current state
* (which part has focus, whether Vim mode is on, the project type), which command
* enablement conditions and key binding conditions are evaluated against.
*/

namespace Termde.Sdk.Context;

/**
* <summary>
* The current context as named values, such as editorFocus = true, vimMode = false, or
* projectType = "dotnet". The part of termde that owns a piece of state keeps its key up to
* date; conditions such as "editorFocus &amp;&amp; !vimMode" read them. A key that was never set
* reads as missing, which a condition treats as false. Safe to use from any thread.
* </summary>
*/
public interface IContextKeys
{
    /**
    * <summary>
    * Sets a key, or removes it when <paramref name="value"/> is null. A
    * <see cref="ContextKeyChanged"/> event is published when the value changes.
    * </summary>
    * <param name="key">The key: a letter or underscore followed by letters, digits, underscores, and dots, such as "editorFocus" or "git.hasChanges".</param>
    * <param name="value">The value: a boolean, a string, or a whole number (stored as a 64-bit integer); null removes the key.</param>
    * <exception cref="ArgumentException">The key is not valid, or the value has another type.</exception>
    */
    void SetValue(string key, object? value);

    /**
    * <summary>
    * Reads a key.
    * </summary>
    * <param name="key">The key.</param>
    * <returns>The value (a boolean, a string, or a 64-bit integer), or null when the key is not set.</returns>
    */
    object? GetValue(string key);
}

/**
* <summary>
* Published on the event bus when a context key changes, so menus and other views that
* show enablement can update.
* </summary>
* <param name="Key">The key.</param>
* <param name="Value">The new value, or null when the key was removed.</param>
*/
public sealed record ContextKeyChanged(string Key, object? Value);
