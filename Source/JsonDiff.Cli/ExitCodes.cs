namespace JsonDiff.Cli;

/// <summary>
/// Process exit codes, following <c>diff</c> and <c>patch</c> so scripts can branch on the result: 0 and 1 are the two
/// outcomes of a command that worked, 2 is an error.
/// </summary>
public static class ExitCodes
{
    /// <summary>stats, diff, patch: the files are identical.</summary>
    public const int Identical = 0;

    /// <summary>stats, diff, patch: the files differ.</summary>
    public const int Different = 1;

    /// <summary>apply: the patch applies.</summary>
    public const int Applied = 0;

    /// <summary>apply: an operation of the patch does not fit the target, e.g. a failed test or a missing path.</summary>
    public const int NotApplied = 1;

    /// <summary>Invalid arguments, an unreadable file, invalid JSON, invalid match rules or a malformed patch.</summary>
    public const int Error = 2;
}
