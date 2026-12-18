using System.Text.Json.Nodes;

namespace JsonDiff.Core.Models;

/// <summary>
/// The operations of RFC 6902. <see cref="Services.JsonPatchBuilder"/> writes all but <see cref="Copy"/>;
/// <see cref="Services.JsonPatchApplier"/> applies all of them.
/// </summary>
public enum JsonPatchOperationKind
{
    Add,
    Remove,
    Replace,
    Move,
    Copy,
    Test,
}

/// <summary>
/// One operation of an RFC 6902 JSON Patch. <see cref="Path"/> and <see cref="From"/> are RFC 6901 JSON Pointers,
/// valid in the document as the operations before this one left it.
/// </summary>
/// <param name="Value">The value of an add, replace or test; unused otherwise.</param>
/// <param name="From">The location a move or copy takes its value from; null for every other operation.</param>
public sealed record JsonPatchOperation(JsonPatchOperationKind Op, string Path, JsonNode? Value = null, string? From = null)
{
    /// <summary>
    /// The operation as RFC 6902 writes it, e.g. <c>{"op":"move","from":"/0","path":"/2"}</c>: <c>value</c> only for
    /// an add, replace or test, where it may be null; <c>from</c> only for a move or copy.
    /// </summary>
    public JsonObject ToJson()
    {
        var json = new JsonObject { ["op"] = Name(Op) };
        if (From is not null)
            json["from"] = From;
        json["path"] = Path;
        if (HasValue(Op))
            json["value"] = Value?.DeepClone();
        return json;
    }

    /// <summary>The operation's name in a patch, e.g. <c>replace</c>.</summary>
    public static string Name(JsonPatchOperationKind op) => op switch
    {
        JsonPatchOperationKind.Add => "add",
        JsonPatchOperationKind.Remove => "remove",
        JsonPatchOperationKind.Replace => "replace",
        JsonPatchOperationKind.Move => "move",
        JsonPatchOperationKind.Copy => "copy",
        JsonPatchOperationKind.Test => "test",
        _ => throw new ArgumentOutOfRangeException(nameof(op), op, null),
    };

    /// <summary>True for the operations that have a <c>value</c>: add, replace and test.</summary>
    public static bool HasValue(JsonPatchOperationKind op) =>
        op is JsonPatchOperationKind.Add or JsonPatchOperationKind.Replace or JsonPatchOperationKind.Test;

    /// <summary>True for the operations that have a <c>from</c>: move and copy.</summary>
    public static bool HasFrom(JsonPatchOperationKind op) =>
        op is JsonPatchOperationKind.Move or JsonPatchOperationKind.Copy;
}
