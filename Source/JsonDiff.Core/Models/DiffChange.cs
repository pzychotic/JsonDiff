using System.Text.Json;
using System.Text.Json.Nodes;

namespace JsonDiff.Core.Models;

/// <summary>What kind of difference a <see cref="DiffChange"/> is; like the counts of <see cref="DiffSummary"/>.</summary>
public enum DiffChangeKind
{
    /// <summary>Same key/position and type on both sides, but a different value.</summary>
    Modified,

    /// <summary>Same key/position on both sides, but a different JSON type.</summary>
    TypeChanged,

    /// <summary>A member or element only in the left document.</summary>
    LeftOnly,

    /// <summary>A member or element only in the right document.</summary>
    RightOnly,
}

/// <summary>
/// One counted difference: a modified or type changed value, or a member or element only on one side (as a whole,
/// however large). <see cref="StartRow"/> and <see cref="EndRow"/> are the inclusive rows of the
/// <see cref="DiffResult"/> it takes up.
/// </summary>
/// <param name="LeftPath">Its location in the left document; null for <see cref="DiffChangeKind.RightOnly"/>.</param>
/// <param name="RightPath">Its location in the right document; null for <see cref="DiffChangeKind.LeftOnly"/>.</param>
/// <param name="PathSteps">
/// The display form of its location, one string per step starting with <c>$</c>; see <see cref="DiffPath.Display"/>.
/// </param>
/// <param name="Left">
/// The left value. Null for <see cref="DiffChangeKind.RightOnly"/>, where there is none, and for a JSON null.
/// </param>
/// <param name="Right">Likewise for the right value.</param>
public sealed record DiffChange(
    DiffChangeKind Kind, DiffPath? LeftPath, DiffPath? RightPath, IReadOnlyList<string> PathSteps,
    JsonNode? Left, JsonNode? Right, int StartRow, int EndRow)
{
    /// <summary>Longer value texts are cut off with an ellipsis in <see cref="Describe"/>.</summary>
    public const int MaxValueLength = 60;

    /// <summary>The display form of the location, e.g. <c>$.items[id=42].version</c> or <c>$.tags[2→3]</c>.</summary>
    public string Path => string.Concat(PathSteps);

    /// <summary>
    /// One line for a reader, e.g. <c>$.version changed: "1.2" → "1.3"</c>, <c>$.meta.author removed: "Tom"</c>,
    /// <c>$.tags[2] added: […] (3 items)</c> or <c>$.count type changed: number 5 → string "5"</c>. Left is
    /// taken as the old side: a left-only value is removed, a right-only one added.
    /// </summary>
    public string Describe() => Kind switch
    {
        DiffChangeKind.Modified => $"{Path} changed: {Summary(Left)} → {Summary(Right)}",
        DiffChangeKind.TypeChanged => $"{Path} type changed: {Typed(Left)} → {Typed(Right)}",
        DiffChangeKind.LeftOnly => $"{Path} removed: {Summary(Left)}",
        DiffChangeKind.RightOnly => $"{Path} added: {Summary(Right)}",
        _ => throw new InvalidOperationException($"Unknown change kind {Kind}."),
    };

    /// <summary>
    /// The longest location all <paramref name="changes"/> lie in, in display form, e.g. <c>$.items[id=42]</c>; just
    /// <c>$</c> when they share nothing more, or when there are none.
    /// </summary>
    public static string CommonPath(IEnumerable<DiffChange> changes)
    {
        IReadOnlyList<string>? common = null;
        var length = 0;
        foreach (var change in changes)
        {
            if (common is null)
            {
                (common, length) = (change.PathSteps, change.PathSteps.Count);
                continue;
            }
            var i = 0;
            while (i < length && i < change.PathSteps.Count && change.PathSteps[i] == common[i])
                i++;
            length = i;
        }
        return common is null || length == 0 ? "$" : string.Concat(common.Take(length));
    }

    /// <summary>The JSON type of a value: null, boolean, number, string, object or array.</summary>
    public static string TypeName(JsonNode? value) => value?.GetValueKind() switch
    {
        null or JsonValueKind.Null => "null",
        JsonValueKind.True or JsonValueKind.False => "boolean",
        JsonValueKind.Number => "number",
        JsonValueKind.String => "string",
        JsonValueKind.Object => "object",
        JsonValueKind.Array => "array",
        var kind => throw new InvalidOperationException($"Unknown JSON value kind {kind}."),
    };

    /// <summary>
    /// A scalar as its JSON text, cut off after <see cref="MaxValueLength"/> characters; an object or array by its
    /// size, e.g. <c>{…} (3 members)</c>.
    /// </summary>
    public static string Summary(JsonNode? value)
    {
        switch (value)
        {
            case JsonObject { Count: 0 }:
                return "{}";
            case JsonObject obj:
                return $"{{…}} ({obj.Count} {(obj.Count == 1 ? "member" : "members")})";
            case JsonArray { Count: 0 }:
                return "[]";
            case JsonArray array:
                return $"[…] ({array.Count} {(array.Count == 1 ? "item" : "items")})";
            default:
                var text = PathSegment.ValueText(value);
                return text.Length <= MaxValueLength ? text : string.Concat(text.AsSpan(0, MaxValueLength - 1), "…");
        }
    }

    /// <summary>The type name, followed by the value for a scalar.</summary>
    private static string Typed(JsonNode? value) =>
        value is JsonObject or JsonArray ? TypeName(value) : $"{TypeName(value)} {Summary(value)}";
}
