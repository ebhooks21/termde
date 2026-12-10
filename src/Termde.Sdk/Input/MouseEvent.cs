/**
* MouseEvent.cs
* Author: Eric Hooks, 2026
* Purpose: A mouse event as a frontend reports it to the workbench: what happened, the
* button, and the cell it happened in, so the core can focus, resize, and scroll the region
* under the pointer whatever the frontend.
*/

using Termde.Sdk.Keys;

namespace Termde.Sdk.Input;

/**
* <summary>
* What happened to the mouse.
* </summary>
*/
public enum MouseAction
{
    /** <summary>A button was pressed, or the wheel turned.</summary> */
    Press,

    /** <summary>A button was released.</summary> */
    Release,

    /** <summary>The mouse moved with a button held.</summary> */
    Drag,

    /** <summary>The mouse moved with no button held (reported only with any-motion tracking).</summary> */
    Move,
}

/**
* <summary>
* The mouse button of a mouse event, or the direction the wheel turned.
* </summary>
*/
public enum MouseButton
{
    /** <summary>No button (a move without a button held, or a legacy release).</summary> */
    None,

    /** <summary>The left button.</summary> */
    Left,

    /** <summary>The middle button.</summary> */
    Middle,

    /** <summary>The right button.</summary> */
    Right,

    /** <summary>The wheel turned up.</summary> */
    WheelUp,

    /** <summary>The wheel turned down.</summary> */
    WheelDown,

    /** <summary>The wheel turned left.</summary> */
    WheelLeft,

    /** <summary>The wheel turned right.</summary> */
    WheelRight,
}

/**
* <summary>
* A mouse event, at a cell of the window counted from the top left.
* </summary>
* <param name="Action">What happened.</param>
* <param name="Button">The button, or the direction the wheel turned.</param>
* <param name="Column">The column, from 0.</param>
* <param name="Row">The row, from 0.</param>
* <param name="Modifiers">The modifiers held.</param>
*/
public sealed record MouseEvent(MouseAction Action, MouseButton Button, int Column, int Row, KeyModifiers Modifiers);
