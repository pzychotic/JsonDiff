using System.Text.Json.Nodes;
using JsonDiff.Core.Models;

namespace JsonDiff.Core.Services;

/// <summary>
/// Applies RFC 7396 JSON Merge Patches: objects merge recursively, null removes a member, any other value replaces.
/// </summary>
/// <remarks>
/// Every JSON value is a valid merge patch and applies to every document, so there is nothing to parse and nothing
/// fails. A patch that is not an object replaces the whole document. Arrays are replaced as a whole, nulls in them kept.
/// A replaced member keeps its place in its object; a new member goes at the end.
/// </remarks>
public static class JsonMergePatchApplier
{
    /// <summary>
    /// Applies <paramref name="patch"/> to a copy of <paramref name="document"/> and returns the copy; neither the
    /// document nor the patch is changed.
    /// </summary>
    public static JsonNode? Apply(JsonNode? document, JsonNode? patch) => Merge(document?.DeepClone(), patch);

    /// <summary>
    /// Applies <paramref name="patch"/> to <paramref name="document"/> and returns the result as text in the document's
    /// layout (see <see cref="JsonTextStyle"/>), parsed again, so its source lines are those of that text: the text
    /// <c>jsondiff apply --merge</c> writes to a file.
    /// </summary>
    public static ParsedJson Apply(ParsedJson document, JsonNode? patch) =>
        ParsedJson.Parse(JsonTextStyle.Of(document).Format(Apply(document.Root, patch)));

    /// <summary>MergePatch of RFC 7396 section 2; changes <paramref name="target"/> where it is an object.</summary>
    private static JsonNode? Merge(JsonNode? target, JsonNode? patch)
    {
        if (patch is not JsonObject members)
            return patch?.DeepClone();

        // Also for a new object: merging into an empty one leaves out the patch's nulls at every depth.
        var result = target as JsonObject ?? [];
        foreach (var (name, value) in members)
        {
            if (value is null)
            {
                result.Remove(name);
                continue;
            }
            result.TryGetPropertyValue(name, out var current);
            var merged = Merge(current, value);
            if (!ReferenceEquals(merged, current))
                result[name] = merged;
        }
        return result;
    }
}
