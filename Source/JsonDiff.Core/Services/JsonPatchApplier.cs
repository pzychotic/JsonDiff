using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using JsonDiff.Core.Models;

namespace JsonDiff.Core.Services;

/// <summary>The patch document itself is not a valid RFC 6902 JSON Patch, whatever it is applied to.</summary>
/// <remarks>A <see cref="JsonException"/>, like invalid JSON: the patch file is wrong, not the target.</remarks>
public sealed class JsonPatchFormatException(string message) : JsonException(message);

/// <summary>A valid operation that cannot be applied to the document as the operations before it left it.</summary>
/// <param name="index">The zero-based index of the operation in the patch.</param>
public sealed class JsonPatchApplyException(int index, JsonPatchOperation operation, string reason)
    : Exception($"patch[{index}] ({Describe(operation)}): {reason}")
{
    public int Index { get; } = index;
    public JsonPatchOperation Operation { get; } = operation;
    public string Reason { get; } = reason;

    /// <summary>The operation in short, e.g. <c>test /version</c> or <c>move /a/0 to /b</c>.</summary>
    private static string Describe(JsonPatchOperation op) =>
        JsonPatchOperation.HasFrom(op.Op)
            ? $"{JsonPatchOperation.Name(op.Op)} {op.From} to {op.Path}"
            : $"{JsonPatchOperation.Name(op.Op)} {op.Path}";
}

/// <summary>
/// Reads and applies RFC 6902 JSON Patches: add, remove, replace, move, copy and test, all or nothing.
/// </summary>
/// <remarks>
/// A <c>test</c> compares as RFC 6902 says: numbers by value (<c>1.0</c> equals <c>1</c>), objects regardless of member
/// order. A replaced member keeps its place in its object; a new member, added, moved or copied, goes at the end.
/// </remarks>
public static class JsonPatchApplier
{
    /// <summary>The operations of a patch document, checked for everything that does not depend on the target.</summary>
    /// <exception cref="JsonPatchFormatException">The patch is not an array of valid operations.</exception>
    public static IReadOnlyList<JsonPatchOperation> Parse(JsonNode? patch)
    {
        if (patch is not JsonArray array)
            throw new JsonPatchFormatException("A JSON Patch must be an array of operations.");

        var operations = new List<JsonPatchOperation>(array.Count);
        for (var i = 0; i < array.Count; i++)
            operations.Add(ParseOperation(i, array[i]));
        return operations;
    }

    /// <summary>
    /// Applies <paramref name="patch"/> to a copy of <paramref name="document"/> and returns the copy; the document
    /// itself is not changed, also when an operation fails.
    /// </summary>
    /// <exception cref="JsonPatchFormatException">An operation's path or from is not a valid JSON Pointer.</exception>
    /// <exception cref="JsonPatchApplyException">An operation cannot be applied.</exception>
    public static JsonNode? Apply(JsonNode? document, IReadOnlyList<JsonPatchOperation> patch)
    {
        var root = document?.DeepClone();
        for (var i = 0; i < patch.Count; i++)
        {
            var operation = patch[i];
            CheckPointer(i, "path", operation.Path);
            if (JsonPatchOperation.HasFrom(operation.Op))
                CheckPointer(i, "from", operation.From ?? throw Malformed(i, "\"from\" is missing"));
            try
            {
                root = ApplyOperation(root, operation);
            }
            catch (TargetException ex)
            {
                throw new JsonPatchApplyException(i, operation, ex.Message);
            }
        }
        return root;
    }

    /// <summary>
    /// Applies <paramref name="patch"/> to <paramref name="document"/> and returns the result as text in the document's
    /// layout (see <see cref="JsonTextStyle"/>), parsed again, so its source lines are those of that text: the text
    /// <c>jsondiff apply</c> writes to a file.
    /// </summary>
    /// <exception cref="JsonPatchFormatException">An operation's path or from is not a valid JSON Pointer.</exception>
    /// <exception cref="JsonPatchApplyException">An operation cannot be applied.</exception>
    public static ParsedJson Apply(ParsedJson document, IReadOnlyList<JsonPatchOperation> patch)
    {
        var root = Apply(document.Root, patch);
        var style = document.Text is { } text ? JsonTextStyle.Of(text) : new JsonTextStyle("\n", false, (' ', 2));
        return ParsedJson.Parse(style.Format(root));
    }

    private static JsonPatchOperation ParseOperation(int index, JsonNode? node)
    {
        if (node is not JsonObject json)
            throw Malformed(index, "an operation must be an object");

        var name = RequiredString(index, json, "op");
        var op = name switch
        {
            "add" => JsonPatchOperationKind.Add,
            "remove" => JsonPatchOperationKind.Remove,
            "replace" => JsonPatchOperationKind.Replace,
            "move" => JsonPatchOperationKind.Move,
            "copy" => JsonPatchOperationKind.Copy,
            "test" => JsonPatchOperationKind.Test,
            _ => throw Malformed(index, $"unknown op \"{name}\""),
        };

        var path = RequiredString(index, json, "path");
        CheckPointer(index, "path", path);

        string? from = null;
        if (JsonPatchOperation.HasFrom(op))
        {
            from = RequiredString(index, json, "from");
            CheckPointer(index, "from", from);
        }

        JsonNode? value = null;
        if (JsonPatchOperation.HasValue(op))
        {
            if (!json.TryGetPropertyValue("value", out value))
                throw Malformed(index, $"{name} needs a \"value\"");
            value = value?.DeepClone();
        }

        return new JsonPatchOperation(op, path, value, from);
    }

    private static string RequiredString(int index, JsonObject json, string member)
    {
        if (!json.TryGetPropertyValue(member, out var node))
            throw Malformed(index, $"\"{member}\" is missing");
        if (node is not JsonValue value || value.GetValueKind() != JsonValueKind.String)
            throw Malformed(index, $"\"{member}\" must be a string");
        return value.GetValue<string>();
    }

    /// <summary>An RFC 6901 JSON Pointer: empty, or <c>/</c>-separated tokens in which <c>~</c> is only <c>~0</c> or <c>~1</c>.</summary>
    private static void CheckPointer(int index, string member, string pointer)
    {
        if (pointer.Length > 0 && pointer[0] != '/')
            throw Malformed(index, $"\"{member}\" \"{pointer}\" is not a JSON Pointer: it must be empty or start with /");
        for (var i = 0; i < pointer.Length; i++)
        {
            if (pointer[i] == '~' && (i + 1 >= pointer.Length || pointer[i + 1] is not ('0' or '1')))
                throw Malformed(index, $"\"{member}\" \"{pointer}\" is not a JSON Pointer: ~ must be followed by 0 or 1");
        }
    }

    private static JsonPatchFormatException Malformed(int index, string reason) => new($"patch[{index}]: {reason}");

    /// <summary>The reference tokens of a checked pointer, unescaped; none for the whole document.</summary>
    private static string[] Tokens(string pointer) =>
        pointer.Length == 0 ? [] : [.. pointer[1..].Split('/').Select(t => t.Replace("~1", "/").Replace("~0", "~"))];

    private static JsonNode? ApplyOperation(JsonNode? root, JsonPatchOperation operation)
    {
        var path = Tokens(operation.Path);
        switch (operation.Op)
        {
            case JsonPatchOperationKind.Add:
                return Add(root, operation.Path, path, operation.Value?.DeepClone());

            case JsonPatchOperationKind.Remove:
                if (path.Length == 0)
                    throw new TargetException("the whole document cannot be removed");
                Remove(root, operation.Path, path);
                return root;

            case JsonPatchOperationKind.Replace:
                if (path.Length == 0)
                    return operation.Value?.DeepClone();
                Replace(root, operation.Path, path, operation.Value?.DeepClone());
                return root;

            case JsonPatchOperationKind.Move:
            {
                var from = Tokens(operation.From!);
                Get(root, operation.From!, from);
                if (operation.From == operation.Path)
                    return root;
                if (operation.Path.StartsWith(operation.From + "/", StringComparison.Ordinal))
                    throw new TargetException($"{Prefix(from, from.Length)} cannot be moved into its own child");
                var value = Remove(root, operation.From!, from);
                return Add(root, operation.Path, path, value);
            }

            case JsonPatchOperationKind.Copy:
            {
                var value = Get(root, operation.From!, Tokens(operation.From!));
                return Add(root, operation.Path, path, value?.DeepClone());
            }

            case JsonPatchOperationKind.Test:
            {
                var actual = Get(root, operation.Path, path);
                if (!RfcEquals(actual, operation.Value))
                    throw new TargetException($"expected {Show(operation.Value)}, found {Show(actual)}");
                return root;
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(operation), operation.Op, null);
        }
    }

    /// <summary>The value at <paramref name="path"/>, which must exist.</summary>
    private static JsonNode? Get(JsonNode? root, string pointer, string[] path)
    {
        var node = root;
        for (var i = 0; i < path.Length; i++)
            node = Child(node, pointer, path, i);
        return node;
    }

    /// <summary>The object or array that holds the last token of <paramref name="path"/>; at least one token.</summary>
    private static JsonNode Parent(JsonNode? root, string pointer, string[] path)
    {
        var parent = Get(root, pointer, path[..^1]);
        if (parent is not (JsonObject or JsonArray))
            throw new TargetException($"{Prefix(path, path.Length - 1)} is {Kind(parent)}, not an object or array");
        return parent;
    }

    private static JsonNode? Child(JsonNode? node, string pointer, string[] path, int i)
    {
        var token = path[i];
        switch (node)
        {
            case JsonObject obj:
                if (!obj.TryGetPropertyValue(token, out var member))
                    throw Missing(pointer, path, i);
                return member;
            case JsonArray array:
                var index = ArrayIndex(array, token, path, i, allowEnd: false);
                if (index >= array.Count)
                    throw Missing(pointer, path, i);
                return array[index];
            default:
                throw new TargetException($"{pointer} does not exist: {Prefix(path, i)} is {Kind(node)}");
        }
    }

    private static JsonNode? Add(JsonNode? root, string pointer, string[] path, JsonNode? value)
    {
        if (path.Length == 0)
            return value;

        switch (Parent(root, pointer, path))
        {
            case JsonObject obj:
                obj[path[^1]] = value;
                break;
            case JsonArray array:
                var index = path[^1] == "-" ? array.Count : ArrayIndex(array, path[^1], path, path.Length - 1, allowEnd: true);
                if (index > array.Count)
                    throw new TargetException($"index {index} is past the end of {Prefix(path, path.Length - 1)}, " +
                                              $"which has {array.Count} elements");
                array.Insert(index, value);
                break;
        }
        return root;
    }

    /// <summary>Removes the value at <paramref name="path"/>, which must exist, and returns it, detached.</summary>
    private static JsonNode? Remove(JsonNode? root, string pointer, string[] path)
    {
        var value = Get(root, pointer, path);
        switch (Parent(root, pointer, path))
        {
            case JsonObject obj:
                obj.Remove(path[^1]);
                break;
            case JsonArray array:
                array.RemoveAt(ArrayIndex(array, path[^1], path, path.Length - 1, allowEnd: false));
                break;
        }
        return value;
    }

    private static void Replace(JsonNode? root, string pointer, string[] path, JsonNode? value)
    {
        Get(root, pointer, path);
        switch (Parent(root, pointer, path))
        {
            case JsonObject obj:
                obj[path[^1]] = value;
                break;
            case JsonArray array:
                array[ArrayIndex(array, path[^1], path, path.Length - 1, allowEnd: false)] = value;
                break;
        }
    }

    /// <summary>
    /// An RFC 6901 array index: <c>0</c> or digits without a leading zero. <c>-</c>, the position after the last
    /// element, only where <paramref name="allowEnd"/> is true, and the caller handles it.
    /// </summary>
    private static int ArrayIndex(JsonArray array, string token, string[] path, int i, bool allowEnd)
    {
        if (token == "-" && !allowEnd)
            throw new TargetException($"{Prefix(path, i + 1)} does not exist: - is past the last element");
        if (token.Length == 0 || token.Length > 1 && token[0] == '0' || !token.All(char.IsAsciiDigit) ||
            !int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var index))
            throw new TargetException($"\"{token}\" is not an index into the array {Prefix(path, i)}");
        return index;
    }

    /// <summary>
    /// <paramref name="pointer"/> does not exist, because its first <paramref name="i"/> + 1 tokens do not; named when
    /// they are not the whole pointer.
    /// </summary>
    private static TargetException Missing(string pointer, string[] path, int i)
    {
        var missing = Prefix(path, i + 1);
        return new(missing == pointer ? $"{pointer} does not exist" : $"{pointer} does not exist: {missing} does not");
    }

    /// <summary>The pointer to the first <paramref name="count"/> tokens of <paramref name="path"/>; "the document" for none.</summary>
    private static string Prefix(string[] path, int count) =>
        count == 0 ? "the document" : string.Concat(path.Take(count).Select(t => "/" + JsonPatchBuilder.Token(t)));

    private static string Kind(JsonNode? node) => node switch
    {
        null => "null",
        JsonObject => "an object",
        JsonArray => "an array",
        _ => node.GetValueKind() switch
        {
            JsonValueKind.String => "a string",
            JsonValueKind.Number => "a number",
            _ => "a boolean",
        },
    };

    /// <summary>A value for an error message, cut to a readable length.</summary>
    private static string Show(JsonNode? node)
    {
        const int MaxLength = 80;
        var text = node?.ToJsonString() ?? "null";
        return text.Length <= MaxLength ? text : text[..(MaxLength - 1)] + "…";
    }

    /// <summary>
    /// Equal as RFC 6902's test defines it: the same type; numbers by value; strings by their characters; objects with
    /// the same members, in any order; arrays with equal elements in the same order.
    /// </summary>
    internal static bool RfcEquals(JsonNode? a, JsonNode? b)
    {
        switch (a, b)
        {
            case (null, null):
                return true;
            case (null, _) or (_, null):
                return false;
            case (JsonObject x, JsonObject y):
                return x.Count == y.Count && x.All(p => y.TryGetPropertyValue(p.Key, out var v) && RfcEquals(p.Value, v));
            case (JsonArray x, JsonArray y):
                return x.Count == y.Count && x.Zip(y).All(p => RfcEquals(p.First, p.Second));
            case (JsonValue x, JsonValue y):
                var kind = x.GetValueKind();
                if (kind != y.GetValueKind())
                    return false;
                return kind switch
                {
                    JsonValueKind.String => x.GetValue<string>() == y.GetValue<string>(),
                    JsonValueKind.Number => CanonicalNumber(x.ToJsonString()) == CanonicalNumber(y.ToJsonString()),
                    _ => true, // true, false: the kind is the value
                };
            default:
                return false;
        }
    }

    /// <summary>
    /// A JSON number's value as text, exact at any size or precision: sign, significant digits without leading or
    /// trailing zeros, and the exponent, e.g. <c>1.50e2</c> and <c>150</c> both <c>15e1</c>; zero is <c>0</c>.
    /// </summary>
    internal static string CanonicalNumber(string number)
    {
        var negative = number.StartsWith('-');
        var body = negative ? number[1..] : number;
        var e = body.IndexOfAny(['e', 'E']);
        var exponent = e < 0 ? 0 : long.Parse(body[(e + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        var mantissa = e < 0 ? body : body[..e];
        var point = mantissa.IndexOf('.');
        if (point >= 0)
        {
            exponent -= mantissa.Length - point - 1;
            mantissa = mantissa.Remove(point, 1);
        }

        var digits = mantissa.TrimStart('0');
        if (digits.Length == 0)
            return "0";
        var trimmed = digits.TrimEnd('0');
        exponent += digits.Length - trimmed.Length;
        return $"{(negative ? "-" : "")}{trimmed}e{exponent.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>An operation does not fit the document; <see cref="Apply"/> adds which operation it is.</summary>
    private sealed class TargetException(string message) : Exception(message);
}
