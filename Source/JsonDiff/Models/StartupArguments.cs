namespace JsonDiff.Models;

/// <summary>
/// The command line: <c>JsonDiff.exe [left.json [right.json]]</c>, or <c>JsonDiff.exe left.json --patch patch.json</c>
/// to show an RFC 6902 JSON Patch or RFC 7396 JSON Merge Patch applied to the left file; <c>--patch</c> may come before
/// or after the path.
/// </summary>
/// <param name="Files">The files to load: the first into the left pane, the second into the right.</param>
/// <param name="PatchPath">The patch to apply to the single file, or null.</param>
/// <param name="Error">Why the command line is not valid, or null; nothing is loaded then.</param>
public sealed record StartupArguments(IReadOnlyList<string> Files, string? PatchPath = null, string? Error = null)
{
    public const string PatchOption = "--patch";

    public const string Usage = "Usage: JsonDiff [left.json [right.json]] or JsonDiff left.json --patch patch.json";

    public static StartupArguments Parse(IReadOnlyList<string> args)
    {
        var files = new List<string>();
        string? patchPath = null;
        for (var i = 0; i < args.Count; i++)
        {
            if (!string.Equals(args[i], PatchOption, StringComparison.OrdinalIgnoreCase))
            {
                files.Add(args[i]);
                continue;
            }
            if (patchPath is not null)
                return Invalid($"{PatchOption} is given more than once.");
            if (i + 1 >= args.Count)
                return Invalid($"{PatchOption} needs the path of a patch file.");
            patchPath = args[++i];
        }

        if (patchPath is not null && files.Count != 1)
            return Invalid($"{PatchOption} needs exactly one JSON file to apply the patch to.");
        return new StartupArguments(files, patchPath);
    }

    private static StartupArguments Invalid(string reason) => new([], Error: $"{reason}\n\n{Usage}");
}
