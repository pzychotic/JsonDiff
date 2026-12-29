using System.Text.Json.Nodes;

namespace JsonDiff.Core.Services;

/// <summary>
/// The right document has object members that are null and that a merge patch would have to set, which RFC 7396 cannot
/// express: null removes a member.
/// </summary>
/// <param name="paths">The JSON Pointers of all such members, in the order of the right document.</param>
public sealed class JsonMergePatchNullException(IReadOnlyList<string> paths)
    : Exception($"A JSON Merge Patch cannot set a member to null: {string.Join(", ", paths)}")
{
    public IReadOnlyList<string> Paths { get; } = paths;
}

/// <summary>
/// Builds an RFC 7396 JSON Merge Patch that turns one document into another. Applied to the left document, it gives a
/// document equal to the right one, as exactly as the patch of <see cref="JsonPatchBuilder"/>: numbers compare by
/// their text, and only the order of object members is not kept.
/// </summary>
/// <remarks>
/// A changed array is replaced as a whole, so there is nothing for match rules to do. The patch has an object's changed
/// and removed members first, in the order of the left document, then the new ones, in the order of the right one.
/// </remarks>
public static class JsonMergePatchBuilder
{
    /// <summary>
    /// The merge patch; null is one too, for a right document that is null. A right document that is not an object is
    /// its own patch, even if the left one is identical: <c>{}</c> would turn it into an object.
    /// </summary>
    /// <exception cref="JsonMergePatchNullException">No merge patch gives the right document.</exception>
    public static JsonNode? Build(JsonNode? left, JsonNode? right)
    {
        var nulls = new List<string>();
        FindNewNulls("", left, right, nulls);
        if (nulls.Count > 0)
            throw new JsonMergePatchNullException(nulls);

        return right is JsonObject members ? Members(left as JsonObject ?? [], members) : right?.DeepClone();
    }

    /// <summary>
    /// True if the documents are equal as <see cref="Build"/> compares them. The patch does not tell: <c>{}</c> also
    /// turns an array into an empty object.
    /// </summary>
    public static bool AreIdentical(JsonNode? left, JsonNode? right) => (left, right) switch
    {
        (JsonObject l, JsonObject r) => l.Count == r.Count &&
            l.All(member => r.TryGetPropertyValue(member.Key, out var value) && AreIdentical(member.Value, value)),
        (JsonArray l, JsonArray r) => l.Count == r.Count && l.Zip(r).All(pair => AreIdentical(pair.First, pair.Second)),
        (JsonObject or JsonArray, _) or (_, JsonObject or JsonArray) => false,
        _ => JsonPatchBuilder.Text(left) == JsonPatchBuilder.Text(right),
    };

    /// <summary>
    /// Adds the members of <paramref name="right"/>, at any depth, that are null but not already so in
    /// <paramref name="left"/>. Not those inside arrays, which a merge patch replaces as they are.
    /// </summary>
    private static void FindNewNulls(string path, JsonNode? left, JsonNode? right, List<string> nulls)
    {
        if (right is not JsonObject members)
            return;

        foreach (var (name, value) in members)
        {
            JsonNode? current = null;
            var exists = left is JsonObject l && l.TryGetPropertyValue(name, out current);
            var child = $"{path}/{JsonPatchBuilder.Token(name)}";
            if (value is not null)
                FindNewNulls(child, current, value, nulls);
            else if (!exists || current is not null)
                nulls.Add(child);
        }
    }

    /// <summary>The patch that turns one object into another; empty if they are identical.</summary>
    private static JsonObject Members(JsonObject left, JsonObject right)
    {
        var patch = new JsonObject();
        foreach (var (name, value) in left)
        {
            if (!right.TryGetPropertyValue(name, out var rightValue))
                patch[name] = null;
            else if (value is JsonObject l && rightValue is JsonObject r)
            {
                if (Members(l, r) is { Count: > 0 } changes)
                    patch[name] = changes;
            }
            else if (!AreIdentical(value, rightValue))
                patch[name] = rightValue?.DeepClone();
        }
        foreach (var (name, value) in right)
        {
            if (!left.ContainsKey(name))
                patch[name] = value?.DeepClone();
        }
        return patch;
    }
}
