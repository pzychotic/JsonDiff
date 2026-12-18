using System.Text.Json.Nodes;
using JsonDiff.Core.Models;

namespace JsonDiff.Core.Services;

/// <summary>
/// Builds an RFC 6902 JSON Patch that turns one document into another. Applied to the left document, it gives a
/// document equal to the right one as JSON: the same values with the same text (<c>1.0</c> stays <c>1.0</c>), arrays
/// in the same order; only the order of object members is not kept, which RFC 6902 cannot express.
/// </summary>
/// <remarks>
/// Values are compared exactly, so nothing the diff would ignore is left out of the patch: no ignore rules, and numbers
/// by their text. Array key rules only decide which elements are the same element, which keeps the patch small: a
/// changed member of a keyed element is one replace, and a reordered element one move.
/// </remarks>
public static class JsonPatchBuilder
{
    /// <param name="arrayKeyRules">How to identify objects in arrays, as in <see cref="JsonDiffOptions.ArrayKeyRules"/>.</param>
    /// <param name="test">Precede every remove and replace with a test of the value it removes or replaces.</param>
    public static IReadOnlyList<JsonPatchOperation> Build(JsonNode? left, JsonNode? right,
        IReadOnlyList<ArrayKeyRule>? arrayKeyRules = null, bool test = false)
    {
        var builder = new Builder(new JsonDiffOptions { ArrayKeyRules = arrayKeyRules ?? [] }, test);
        builder.Node("", left, right);
        return builder.Operations;
    }

    /// <summary>An RFC 6901 reference token: <c>~</c> as <c>~0</c>, <c>/</c> as <c>~1</c>.</summary>
    internal static string Token(string name) => name.Replace("~", "~0").Replace("/", "~1");

    private sealed class Builder(JsonDiffOptions options, bool test)
    {
        public List<JsonPatchOperation> Operations { get; } = [];

        /// <summary>The operations that turn <paramref name="left"/>, at <paramref name="path"/>, into <paramref name="right"/>.</summary>
        public void Node(string path, JsonNode? left, JsonNode? right)
        {
            switch (left, right)
            {
                case (JsonObject l, JsonObject r):
                    Object(path, l, r);
                    break;
                case (JsonArray l, JsonArray r):
                    Array(path, l, r);
                    break;
                case (JsonObject or JsonArray, _) or (_, JsonObject or JsonArray):
                    Replace(path, left, right);
                    break;
                default:
                    if (Text(left) != Text(right))
                        Replace(path, left, right);
                    break;
            }
        }

        /// <summary>Shared members first, then the left-only ones removed, then the right-only ones added.</summary>
        private void Object(string path, JsonObject left, JsonObject right)
        {
            foreach (var (key, value) in left)
            {
                var child = $"{path}/{Token(key)}";
                if (right.TryGetPropertyValue(key, out var rightValue))
                    Node(child, value, rightValue);
                else
                    Remove(child, value);
            }
            foreach (var (key, value) in right)
            {
                if (!left.ContainsKey(key))
                    Add($"{path}/{Token(key)}", value);
            }
        }

        /// <summary>
        /// Pairs the elements as the diff does, then: changes inside paired elements, at their left index, which no
        /// operation has shifted yet; removals from the highest index down; moves putting the paired elements into the
        /// right order; additions from the lowest index up, each at its index in the right array.
        /// </summary>
        private void Array(string path, JsonArray left, JsonArray right)
        {
            var rightOf = Enumerable.Repeat(-1, left.Count).ToArray();
            var isPaired = new bool[right.Count];
            foreach (var (l, r) in JsonDiffer.AlignArrays(left, right, options))
            {
                if (l >= 0 && r >= 0)
                    (rightOf[l], isPaired[r]) = (r, true);
            }

            for (var l = 0; l < left.Count; l++)
            {
                if (rightOf[l] >= 0)
                    Node($"{path}/{l}", left[l], right[rightOf[l]]);
            }
            for (var l = left.Count - 1; l >= 0; l--)
            {
                if (rightOf[l] < 0)
                    Remove($"{path}/{l}", left[l]);
            }

            // The paired elements, in left order, by their index in the right array.
            Reorder(path, [.. rightOf.Where(r => r >= 0)]);

            for (var r = 0; r < right.Count; r++)
            {
                if (!isPaired[r])
                    Add($"{path}/{r}", right[r]);
            }
        }

        /// <summary>
        /// Moves the elements of an array holding <paramref name="current"/> (their indices in the target order) into
        /// ascending order. The longest ascending subsequence stays; every other element moves once, in ascending
        /// order, to just before the first element already in place that must follow it: as few moves as possible.
        /// </summary>
        private void Reorder(string path, List<int> current)
        {
            var settled = LongestAscending(current);
            foreach (var target in current.Where(t => !settled.Contains(t)).Order().ToList())
            {
                var from = current.IndexOf(target);
                current.RemoveAt(from);
                var to = current.FindIndex(t => t > target && settled.Contains(t));
                if (to < 0)
                    to = current.Count;
                current.Insert(to, target);
                settled.Add(target);
                if (to != from)
                    Operations.Add(new JsonPatchOperation(JsonPatchOperationKind.Move, $"{path}/{to}", From: $"{path}/{from}"));
            }
        }

        /// <summary>The values of a longest strictly ascending subsequence of <paramref name="values"/>.</summary>
        private static HashSet<int> LongestAscending(List<int> values)
        {
            // tails[k]: index in values of the smallest last value of an ascending subsequence of length k + 1.
            var tails = new List<int>();
            var previous = new int[values.Count];
            for (var i = 0; i < values.Count; i++)
            {
                int low = 0, high = tails.Count;
                while (low < high)
                {
                    var middle = (low + high) / 2;
                    if (values[tails[middle]] < values[i])
                        low = middle + 1;
                    else
                        high = middle;
                }
                previous[i] = low > 0 ? tails[low - 1] : -1;
                if (low == tails.Count)
                    tails.Add(i);
                else
                    tails[low] = i;
            }

            var result = new HashSet<int>();
            for (var i = tails.Count > 0 ? tails[^1] : -1; i >= 0; i = previous[i])
                result.Add(values[i]);
            return result;
        }

        private void Add(string path, JsonNode? value) =>
            Operations.Add(new JsonPatchOperation(JsonPatchOperationKind.Add, path, value?.DeepClone()));

        private void Remove(string path, JsonNode? value)
        {
            Test(path, value);
            Operations.Add(new JsonPatchOperation(JsonPatchOperationKind.Remove, path));
        }

        private void Replace(string path, JsonNode? left, JsonNode? right)
        {
            Test(path, left);
            Operations.Add(new JsonPatchOperation(JsonPatchOperationKind.Replace, path, right?.DeepClone()));
        }

        private void Test(string path, JsonNode? value)
        {
            if (test)
                Operations.Add(new JsonPatchOperation(JsonPatchOperationKind.Test, path, value?.DeepClone()));
        }

        /// <summary>A scalar's JSON text as written, so numbers compare by their text.</summary>
        private static string Text(JsonNode? value) => value?.ToJsonString() ?? "null";
    }
}
