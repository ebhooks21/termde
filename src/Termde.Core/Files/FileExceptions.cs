/**
* FileExceptions.cs
* Author: Eric Hooks, 2026
* Purpose: The errors of opening and saving text files that the user is told about: a file
* that is not text, text an encoding cannot hold, and a file changed on disk since it was
* read.
*/

using Termde.Sdk.Text;

namespace Termde.Core.Files;

/**
* <summary>
* Thrown when a file looks binary, so it is not opened as text unless asked.
* </summary>
*/
public sealed class NotTextFileException : IOException
{
    /** <summary>Creates the error.</summary> */
    public NotTextFileException()
        : base("The file looks binary.")
    {
    }

    /**
    * <summary>
    * Creates the error with a message.
    * </summary>
    * <param name="message">The message.</param>
    */
    public NotTextFileException(string message)
        : base(message)
    {
    }

    /**
    * <summary>
    * Creates the error with a message and its cause.
    * </summary>
    * <param name="message">The message.</param>
    * <param name="innerException">The cause.</param>
    */
    public NotTextFileException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/**
* <summary>
* Thrown when a file's encoding cannot hold a character of its text, before anything is written.
* </summary>
*/
public sealed class UnencodableTextException : IOException
{
    /** <summary>Creates the error.</summary> */
    public UnencodableTextException()
        : base("The text has a character its encoding cannot hold.")
    {
    }

    /**
    * <summary>
    * Creates the error with a message.
    * </summary>
    * <param name="message">The message.</param>
    */
    public UnencodableTextException(string message)
        : base(message)
    {
    }

    /**
    * <summary>
    * Creates the error with a message and its cause.
    * </summary>
    * <param name="message">The message.</param>
    * <param name="innerException">The cause.</param>
    */
    public UnencodableTextException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /**
    * <summary>
    * Creates the error for a character.
    * </summary>
    * <param name="encoding">The encoding.</param>
    * <param name="offset">Where the character is.</param>
    * <param name="position">Its line and column.</param>
    * <param name="character">The character.</param>
    */
    public UnencodableTextException(FileEncoding encoding, int offset, TextPosition position, string character)
        : base($"{encoding.DisplayName} cannot hold the character {TextFileWriter.Describe(character)} at line {position.Line + 1}, column {position.Column + 1}; save the file in another encoding, such as UTF-8.")
    {
        Encoding = encoding;
        Offset = offset;
        Position = position;
        Character = character;
    }

    /** <summary>The encoding.</summary> */
    public FileEncoding? Encoding { get; }

    /** <summary>Where the character is.</summary> */
    public int Offset { get; }

    /** <summary>Its line and column.</summary> */
    public TextPosition Position { get; }

    /** <summary>The character.</summary> */
    public string Character { get; } = string.Empty;
}

/**
* <summary>
* Thrown when a file changed on disk since it was read or saved, so saving would overwrite
* changes made outside the editor.
* </summary>
*/
public sealed class FileChangedOnDiskException : IOException
{
    /** <summary>Creates the error.</summary> */
    public FileChangedOnDiskException()
        : base("The file changed on disk since it was read.")
    {
    }

    /**
    * <summary>
    * Creates the error with a message.
    * </summary>
    * <param name="message">The message.</param>
    */
    public FileChangedOnDiskException(string message)
        : base(message)
    {
    }

    /**
    * <summary>
    * Creates the error with a message and its cause.
    * </summary>
    * <param name="message">The message.</param>
    * <param name="innerException">The cause.</param>
    */
    public FileChangedOnDiskException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
