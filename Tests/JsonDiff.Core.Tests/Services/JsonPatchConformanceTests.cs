using System.Text.Json;
using System.Text.Json.Nodes;
using JsonDiff.Core.Models;
using JsonDiff.Core.Services;
using PatchDocument = Json.Patch.JsonPatch;

namespace JsonDiff.Core.Tests.Services;

/// <summary>
/// <see cref="JsonPatchApplier"/> against RFC 6902 itself and against JsonPatch.Net, an independent implementation: the
/// examples of the RFC's Appendix A, run on both, and random patches, some of which fail, on which the two must agree.
/// </summary>
[TestFixture]
public class JsonPatchConformanceTests
{
    // --- RFC 6902, Appendix A -------------------------------------------------

    /// <param name="Patch">The patch as JSON text.</param>
    /// <param name="Expected">The patched document; null when the patch must fail.</param>
    public sealed record RfcCase(string Name, JsonNode? Doc, string Patch, JsonNode? Expected, bool Malformed)
    {
        public override string ToString() => Name;
    }

    private static IEnumerable<TestCaseData> RfcCases()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "rfc6902-appendix-a.json");
        foreach (var node in JsonNode.Parse(File.ReadAllText(path))!.AsArray())
        {
            var json = node!.AsObject();
            if (!json.ContainsKey("doc"))
                continue; // the file's header
            var name = json["comment"]!.GetValue<string>();
            var patch = json["patch"] is JsonValue text ? text.GetValue<string>() : json["patch"]!.ToJsonString();
            var expected = json.ContainsKey("error") ? null : json["expected"];
            var malformed = json["malformed"]?.GetValue<bool>() ?? false;
            yield return new TestCaseData(new RfcCase(name, json["doc"], patch, expected?.DeepClone(), malformed))
                .SetArgDisplayNames(name);
        }
    }

    [TestCaseSource(nameof(RfcCases))]
    public void Rfc_JsonPatchApplier(RfcCase test)
    {
        if (test.Malformed)
        {
            // Duplicate members are rejected when the patch file is read, as for any JSON file.
            Assert.Throws(Is.InstanceOf<JsonException>(), () => JsonPatchApplier.Parse(ParsedJson.Parse(test.Patch).Root));
            return;
        }

        var patch = JsonPatchApplier.Parse(ParsedJson.Parse(test.Patch).Root);
        if (test.Expected is null)
        {
            Assert.Throws<JsonPatchApplyException>(() => JsonPatchApplier.Apply(test.Doc, patch));
            return;
        }

        var result = JsonPatchApplier.Apply(test.Doc, patch);
        Assert.That(Canonical(result), Is.EqualTo(Canonical(test.Expected)));
    }

    [TestCaseSource(nameof(RfcCases))]
    public void Rfc_JsonPatchNet(RfcCase test)
    {
        if (test.Malformed)
            Assert.Ignore("System.Text.Json keeps the last of duplicate members, so JsonPatch.Net reads a valid remove.");

        var (success, result, error) = ApplyWithJsonPatchNet(test.Doc, test.Patch);
        if (test.Expected is null)
            Assert.That(success, Is.False);
        else
            Assert.That(success ? Canonical(result) : error, Is.EqualTo(Canonical(test.Expected)));
    }

    // --- Differential: random patches ---------------------------------------

    /// <summary>
    /// Random documents and random patches, valid ones and ones that fail (missing paths, bad indices, failed tests,
    /// moves into a child): both implementations apply the patch, or both reject it, and when they apply it, the results
    /// are equal, number text and member order included.
    /// </summary>
    [Test]
    public void Random_JsonPatchApplierAgreesWithJsonPatchNet()
    {
        var random = new Random(6902);
        var disagreements = new List<string>();
        var (applied, rejected) = (0, 0);
        for (var i = 0; i < 2000 && disagreements.Count < 10; i++)
        {
            var document = RandomNode(random, depth: 0, containerAtRoot: true);
            var patch = RandomPatch(random, document);
            var patchText = new JsonArray([.. patch.Select(op => op.ToJson())]).ToJsonString();

            string ours;
            try
            {
                ours = JsonPatchApplier.Apply(document, patch)?.ToJsonString() ?? "null";
                applied++;
            }
            catch (JsonPatchApplyException ex)
            {
                ours = "error: " + ex.Message;
                rejected++;
            }

            var (success, result, error) = ApplyWithJsonPatchNet(document, patchText);
            var theirs = success ? result?.ToJsonString() ?? "null" : "error: " + error;

            var agree = ours.StartsWith("error: ") ? theirs.StartsWith("error: ") : ours == theirs;
            if (!agree)
                disagreements.Add($"doc   {document?.ToJsonString() ?? "null"}\npatch {patchText}\nours  {ours}\ntheirs {theirs}");
        }

        Assert.Multiple(() =>
        {
            Assert.That(disagreements, Is.Empty, string.Join("\n\n", disagreements));
            // The generator must exercise both outcomes, not only one of them.
            Assert.That(applied, Is.GreaterThan(300), "patches applied");
            Assert.That(rejected, Is.GreaterThan(300), "patches rejected");
        });
    }

    private static (bool Success, JsonNode? Result, string? Error) ApplyWithJsonPatchNet(JsonNode? document, string patch)
    {
        var result = JsonSerializer.Deserialize<PatchDocument>(patch)!.Apply(document?.DeepClone());
        return (result.IsSuccess, result.Result, result.Error);
    }

    /// <summary>
    /// One to four operations, aimed mostly at locations the document has, some at ones it does not, leaving out those
    /// where JsonPatch.Net departs from RFC 6902; see <see cref="JsonPatchNetDeparts"/>.
    /// </summary>
    private static List<JsonPatchOperation> RandomPatch(Random random, JsonNode? document)
    {
        var pointers = new List<string>();
        CollectPointers(document, "", pointers);
        var operations = new List<JsonPatchOperation>();
        for (var i = random.Next(1, 5); i > 0; i--)
        {
            var op = (JsonPatchOperationKind)random.Next(6);
            var path = op == JsonPatchOperationKind.Add || random.Next(5) == 0
                ? NewLocation(random, pointers)
                : Pick(random, pointers);
            var from = JsonPatchOperation.HasFrom(op) ? Pick(random, pointers) : null;
            JsonNode? value = null;
            if (op == JsonPatchOperationKind.Test && random.Next(3) > 0)
                value = Equivalent(random, ValueAt(document, path));
            else if (JsonPatchOperation.HasValue(op))
                value = RandomNode(random, depth: 2, containerAtRoot: false);
            var operation = new JsonPatchOperation(op, path, value, from);
            if (!JsonPatchNetDeparts(operation))
                operations.Add(operation);
        }
        return operations;
    }

    /// <summary>
    /// True for the operations where JsonPatch.Net (5.1) departs from RFC 6902, judged by their pointers alone, so it
    /// holds whatever the operations before them did. <see cref="JsonPatchApplierTests"/> pins down the RFC's behaviour
    /// for each instead. JsonPatch.Net:
    /// <list type="bullet">
    /// <item>cannot move or copy from or to the whole document, which RFC 6902 allows (sections 4.4, 4.5);</item>
    /// <item>
    /// takes a move or copy onto its own location as a no-op, so it neither checks that from exists nor, for a copy into
    /// an array, inserts a second element (4.5: identical to an add at the target location);
    /// </item>
    /// <item>moves a value into its own child, losing it, where the RFC requires an error (4.4);</item>
    /// <item>
    /// resolves a move's target before removing the value, so a path past the removed array element lands one element
    /// too far (4.4: a remove followed immediately by an add);
    /// </item>
    /// <item>takes <c>-</c> in other places than the last token of an add's path (RFC 6901 section 4: an error);</item>
    /// <item>takes array indices with leading zeros, such as <c>01</c>, which RFC 6901 section 4 does not allow.</item>
    /// </list>
    /// </summary>
    private static bool JsonPatchNetDeparts(JsonPatchOperation op)
    {
        var tokens = op.Path.Split('/');
        if (tokens[..^1].Contains("-") || op.Op != JsonPatchOperationKind.Add && tokens[^1] == "-")
            return true;
        if (tokens.Any(LeadingZero) || op.From?.Split('/').Any(LeadingZero) == true)
            return true;
        if (op.From is not { } from)
            return false;
        if (from.Split('/').Contains("-") || from.Length == 0 || op.Path.Length == 0 || from == op.Path)
            return true;
        if (op.Op != JsonPatchOperationKind.Move)
            return false;
        var parent = from[..from.LastIndexOf('/')];
        return op.Path.StartsWith(from + "/", StringComparison.Ordinal) ||
               op.Path.StartsWith(parent + "/", StringComparison.Ordinal) && tokens.Length > from.Split('/').Length;
    }

    private static bool LeadingZero(string token) => token.Length > 1 && token[0] == '0' && token.All(char.IsAsciiDigit);

    private static string Pick(Random random, List<string> pointers) => pointers[random.Next(pointers.Count)];

    /// <summary>
    /// A location next to an existing one: a new member, an index at or past the end, <c>-</c>, an index with a leading
    /// zero, or a token that is no index; sometimes one level deeper than anything that exists.
    /// </summary>
    private static string NewLocation(Random random, List<string> pointers)
    {
        var parent = Pick(random, pointers);
        string[] tokens = ["new", "a", "-", "0", "1", "2", "5", "01", "m~0n", "a~1b"];
        var location = $"{parent}/{tokens[random.Next(tokens.Length)]}";
        return random.Next(8) == 0 ? location + "/x" : location;
    }

    /// <summary>The value at <paramref name="pointer"/> if the document has it; otherwise a random value.</summary>
    private static JsonNode? ValueAt(JsonNode? document, string pointer)
    {
        var node = document;
        foreach (var token in pointer.Length == 0 ? [] : pointer[1..].Split('/'))
        {
            var name = token.Replace("~1", "/").Replace("~0", "~");
            node = node switch
            {
                JsonObject obj when obj.TryGetPropertyValue(name, out var member) => member,
                JsonArray array when int.TryParse(name, out var index) && index >= 0 && index < array.Count &&
                                     index.ToString() == name => array[index],
                _ => JsonValue.Create("missing"),
            };
        }
        return node?.DeepClone();
    }

    /// <summary>
    /// <paramref name="node"/>, or a value equal to it by RFC 6902 written differently (<c>1</c> as <c>1.0</c>, members
    /// reordered), or a slightly different one.
    /// </summary>
    private static JsonNode? Equivalent(Random random, JsonNode? node)
    {
        switch (random.Next(4))
        {
            case 0 when node is JsonValue value && value.GetValueKind() == JsonValueKind.Number:
                return JsonNode.Parse(value.ToJsonString() + (value.ToJsonString().Contains('.') ? "0" : ".0"));
            case 1 when node is JsonObject obj:
                return new JsonObject(obj.Reverse().Select(p => KeyValuePair.Create(p.Key, p.Value?.DeepClone())));
            case 2:
                return RandomNode(random, depth: 2, containerAtRoot: false);
            default:
                return node;
        }
    }

    private static void CollectPointers(JsonNode? node, string pointer, List<string> pointers)
    {
        pointers.Add(pointer);
        switch (node)
        {
            case JsonObject obj:
                foreach (var (key, value) in obj)
                    CollectPointers(value, $"{pointer}/{JsonPatchBuilder.Token(key)}", pointers);
                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                    CollectPointers(array[i], $"{pointer}/{i}", pointers);
                break;
        }
    }

    private static readonly string[] Keys = ["a", "b", "a/b", "m~n", ""];

    private static JsonNode? RandomNode(Random random, int depth, bool containerAtRoot)
    {
        var kind = containerAtRoot ? 4 + random.Next(2) : depth >= 3 ? random.Next(4) : random.Next(6);
        switch (kind)
        {
            case 0: return null;
            case 1: return JsonValue.Create(random.Next(3));
            case 2: return JsonNode.Parse(random.Next(2) == 0 ? "1.0" : "\"1\"");
            case 3: return JsonValue.Create(Keys[random.Next(Keys.Length)]);
            case 4:
            {
                var obj = new JsonObject();
                foreach (var key in Keys.Where(_ => random.Next(2) == 0))
                    obj[key] = RandomNode(random, depth + 1, containerAtRoot: false);
                return obj;
            }
            default:
            {
                var array = new JsonArray();
                for (var i = random.Next(5); i > 0; i--)
                    array.Add(RandomNode(random, depth + 1, containerAtRoot: false));
                return array;
            }
        }
    }

    /// <summary>Compact JSON text with object members sorted, so only member order is ignored.</summary>
    private static string Canonical(JsonNode? node) => node switch
    {
        JsonObject obj => "{" + string.Join(",", obj.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => $"{JsonValue.Create(p.Key).ToJsonString()}:{Canonical(p.Value)}")) + "}",
        JsonArray array => "[" + string.Join(",", array.Select(Canonical)) + "]",
        _ => node?.ToJsonString() ?? "null",
    };
}
