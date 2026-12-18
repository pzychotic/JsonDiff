namespace JsonDiff.Cli;

/// <summary>Writing the <c>--output</c> file of a command.</summary>
internal static class OutputFile
{
    /// <summary>
    /// Writes <paramref name="bytes"/> to <paramref name="path"/> through a temporary file next to it that then
    /// replaces it, so the file is either the old one or the whole new one, and no temporary file is left behind.
    /// </summary>
    /// <exception cref="Exception">Any exception for which <see cref="CompareRequest.IsUserError"/> is true.</exception>
    public static void Write(string path, byte[] bytes)
    {
        var fullPath = Path.GetFullPath(path);
        var temp = Path.Combine(Path.GetDirectoryName(fullPath)!, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, fullPath, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    /// <summary>True if both paths name the same file, ignoring case where the file system usually does.</summary>
    public static bool IsSame(string path, string other) =>
        string.Equals(Path.GetFullPath(path), Path.GetFullPath(other),
            OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
