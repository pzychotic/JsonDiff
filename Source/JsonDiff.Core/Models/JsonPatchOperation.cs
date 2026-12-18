using System.Text.Json.Nodes;

namespace JsonDiff.Core.Models;

/// <summary>The operations of RFC 6902 that <see cref="Services.JsonPatchBuilder"/> writes.</summary>
public enum JsonPatchOperationKind
{
    Add,
    Remove,
    Replace,
    Move,
    Test,
}

/// <summary>
/// One operation of an RFC 6902 JSON Patch. <see cref="Path"/> and <see cref="From"/> are RFC 6901 JSON Pointers,
/// valid in the document as the operations before this one left it.
/// </summary>
/// <param name="Value">The value of an add, replace or test; unused otherwise.</param>
/// <param name="From">The location a move takes its value from; null for every other operation.</param>
public sealed record JsonPatchOperation(JsonPatchOperationKind Op, string Path, JsonNode? Value = null, string? From = null)
{
    /// <summary>
    /// The operation as RFC 6902 writes it, e.g. <c>{"op":"move","from":"/0","path":"/2"}</c>: <c>value</c> only for
    /// an add, replace or test, where it may be null; <c>from</c> only for a move.
    /// </summary>
    public JsonObject ToJson()
    {
        var json = new JsonObject { ["op"] = Name(Op) };
        if (From is not null)
            json["from"] = From;
        json["path"] = Path;
        if (Op is JsonPatchOperationKind.Add or JsonPatchOperationKind.Replace or JsonPatchOperationKind.Test)
            json["value"] = Value?.DeepClone();
        return json;
    }

    private static string Name(JsonPatchOperationKind op) => op switch
    {
        JsonPatchOperationKind.Add => "add",
        JsonPatchOperationKind.Remove => "remove",
        JsonPatchOperationKind.Replace => "replace",
        JsonPatchOperationKind.Move => "move",
        JsonPatchOperationKind.Test => "test",
        _ => throw new ArgumentOutOfRangeException(nameof(op), op, null),
    };
}
