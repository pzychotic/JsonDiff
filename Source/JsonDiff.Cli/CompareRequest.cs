using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using JsonDiff.Core.Models;
using JsonDiff.Core.Services;

namespace JsonDiff.Cli;

/// <summary>The two files to compare and how to compare them; shared by all commands.</summary>
/// <param name="Rules">Where to read the match rules from; null for none.</param>
public sealed record CompareRequest(
    string LeftPath, string RightPath, IMatchRulesLoader? Rules, bool CompareNumbers, decimal Tolerance)
{
    /// <summary>Loads both files and the rules, and diffs them.</summary>
    /// <exception cref="Exception">Any exception for which <see cref="IsUserError"/> is true.</exception>
    public DiffResult Diff(IJsonFileLoader loader)
    {
        var (left, right, rules) = Load(loader);
        var options = new JsonDiffOptions
        {
            ArrayKeyRules = rules.ArrayKeys,
            IgnoreRules = rules.IgnoreKeys,
            IgnoreElementRules = rules.IgnoreElements,
            CompareNumbers = CompareNumbers,
            NumberTolerance = Tolerance,
        };
        return JsonDiffer.Diff(left, right, options);
    }

    /// <summary>Loads both files and the rules (<see cref="MatchRules.Empty"/> without <see cref="Rules"/>).</summary>
    /// <exception cref="Exception">Any exception for which <see cref="IsUserError"/> is true.</exception>
    public (ParsedJson Left, ParsedJson Right, MatchRules Rules) Load(IJsonFileLoader loader) =>
        (Load(loader, LeftPath), Load(loader, RightPath), Rules?.Load() ?? MatchRules.Empty);

    /// <summary>
    /// True for the exceptions of <see cref="Diff"/> that are reported as an error message rather than a crash: an
    /// unreadable file, or invalid JSON or match rules.
    /// </summary>
    public static bool IsUserError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or JsonException;

    private static ParsedJson Load(IJsonFileLoader loader, string path)
    {
        try
        {
            return loader.Load(path);
        }
        catch (JsonException ex)
        {
            throw new JsonException($"{path}: {ex.Message}", ex);
        }
    }
}

/// <summary>The commands' <c>--json</c> output.</summary>
internal static class JsonOutput
{
    /// <summary>
    /// Indented camelCase. The relaxed encoder keeps the JSON text in the output readable (no <c>"</c> for
    /// quotes); the output is never embedded in HTML.
    /// </summary>
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// <paramref name="value"/> as JSON text in plain ASCII: every other character is escaped as <c>\uXXXX</c>, which
    /// is valid wherever it occurs, since JSON allows such characters only inside strings. Whatever reads the output,
    /// e.g. Windows PowerShell decoding it in the console's code page, it parses back to the same text.
    /// </summary>
    public static string Serialize<T>(T value)
    {
        var json = JsonSerializer.Serialize(value, Options);
        var builder = new StringBuilder(json.Length);
        foreach (var c in json)
        {
            if (c < 0x7F)
                builder.Append(c);
            else
                builder.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:x4}");
        }
        return builder.ToString();
    }
}
