namespace JsonDiff.Core.Models;

/// <summary>
/// The rules of a match rules file: how to identify array elements, and which members and array elements to ignore.
/// </summary>
public sealed record MatchRules(
    IReadOnlyList<ArrayKeyRule> ArrayKeys, IReadOnlyList<IgnoreRule> IgnoreKeys, IReadOnlyList<IgnoreElementRule> IgnoreElements)
{
    public static MatchRules Empty { get; } = new([], [], []);
}
