using System.Text.Json.Nodes;

namespace JsonDiff.Core.Models;

/// <summary>
/// Excludes the objects inside arrays, at any depth, for which all <see cref="When"/> conditions hold from the
/// comparison. A rule without conditions ignores nothing.
/// </summary>
public sealed record IgnoreElementRule(IReadOnlyList<KeyCondition> When)
{
    internal bool Ignores(JsonNode? element) =>
        element is JsonObject obj && When.Count > 0 && When.All(c => c.Holds(obj));
}
