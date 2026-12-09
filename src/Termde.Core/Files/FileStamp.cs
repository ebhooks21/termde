/**
* FileStamp.cs
* Author: Eric Hooks, 2026
* Purpose: What a file looked like on disk when it was read or saved (its length and when it
* was last written), so changes made outside the editor are noticed.
*/

namespace Termde.Core.Files;

/**
* <summary>
* How a file on disk differs from when it was read or saved.
* </summary>
*/
public enum DiskChange
{
    /** <summary>It is as it was, or it was never on disk.</summary> */
    None,

    /** <summary>Something else wrote it.</summary> */
    Changed,

    /** <summary>It was deleted or moved away.</summary> */
    Deleted,
}

/**
* <summary>
* A file's length and last write time, which change whenever it is written.
* </summary>
* <param name="Length">Its length in bytes.</param>
* <param name="LastWriteTimeUtc">When it was last written.</param>
*/
public readonly record struct FileStamp(long Length, DateTime LastWriteTimeUtc)
{
    /**
    * <summary>
    * Reads a file's stamp, following symbolic links to the file.
    * </summary>
    * <param name="path">The file.</param>
    * <returns>The stamp, or null when the file does not exist.</returns>
    */
    public static FileStamp? Read(string path)
    {
        FileInfo file = new(SafeFileWriter.ResolveTarget(path));
        return file.Exists ? new FileStamp(file.Length, file.LastWriteTimeUtc) : null;
    }
}
