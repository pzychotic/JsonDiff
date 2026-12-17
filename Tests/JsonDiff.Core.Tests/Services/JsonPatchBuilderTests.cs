using System.Text.Json;
using System.Text.Json.Nodes;
using JsonDiff.Core.Models;
using JsonDiff.Core.Services;
using PatchDocument = Json.Patch.JsonPatch;

namespace JsonDiff.Core.Tests.Services;

/// <summary>
/// <see cref="JsonPatchBuilder"/>: exact operations where their order and indices matter, and for everything else the
/// guarantee itself, checked with an independent RFC 6902 implementation: applied to the left document, the patch
/// gives one equal to the right document as JSON, number text included.
/// </summary>
[TestFixture]
public class JsonPatchBuilderTests
{
    private static readonly ArrayKeyRule ById = new([JsonKeyPath.Parse("id")], []);

    private static string Sample(string name) => Path.Combine(TestContext.CurrentContext.TestDirectory, "Samples", name);

    private static IReadOnlyList<JsonPatchOperation> Build(
        string left, string right, ArrayKeyRule[]? rules = null, bool test = false) =>
        JsonPatchBuilder.Build(JsonNode.Parse(left), JsonNode.Parse(right), rules, test);

    /// <summary>The operations as compact JSON text, one string each.</summary>
    private static string[] Ops(string left, string right, ArrayKeyRule[]? rules = null, bool test = false) =>
        [.. Build(left, right, rules, test).Select(op => op.ToJson().ToJsonString())];

    /// <summary>Applies <paramref name="operations"/> to <paramref name="document"/> with JsonPatch.Net.</summary>
    private static JsonNode? Apply(JsonNode? document, IEnumerable<JsonPatchOperation> operations)
    {
        var text = new JsonArray([.. operations.Select(op => op.ToJson())]).ToJsonString();
        var patch = JsonSerializer.Deserialize<PatchDocument>(text)!;
        var result = patch.Apply(document?.DeepClone());
        if (!result.IsSuccess)
            throw new InvalidOperationException($"Patch {text} failed: {result.Error}");
        return result.Result;
    }

    /// <summary>
    /// Equal as JSON: objects regardless of member order, arrays in order, scalars by their JSON text, so number text
    /// counts (<c>1.0</c> is not <c>1</c>).
    /// </summary>
    private static bool JsonEquals(JsonNode? a, JsonNode? b) => (a, b) switch
    {
        (JsonObject x, JsonObject y) => x.Count == y.Count &&
            x.All(p => y.TryGetPropertyValue(p.Key, out var value) && JsonEquals(p.Value, value)),
        (JsonArray x, JsonArray y) => x.Count == y.Count && x.Zip(y).All(p => JsonEquals(p.First, p.Second)),
        (JsonObject or JsonArray, _) or (_, JsonObject or JsonArray) => false,
        _ => (a?.ToJsonString() ?? "null") == (b?.ToJsonString() ?? "null"),
    };

    private static void AssertRoundTrip(JsonNode? left, JsonNode? right, ArrayKeyRule[]? rules = null)
    {
        foreach (var test in new[] { false, true })
        {
            var patch = JsonPatchBuilder.Build(left, right, rules, test);
            var patched = Apply(left, patch);
            Assert.That(JsonEquals(patched, right), Is.True,
                $"left {left?.ToJsonString() ?? "null"}\nright {right?.ToJsonString() ?? "null"}\n" +
                $"patched {patched?.ToJsonString() ?? "null"}\npatch {new JsonArray([.. patch.Select(o => o.ToJson())]).ToJsonString()}");
        }
    }

    private static void AssertRoundTrip(string left, string right, ArrayKeyRule[]? rules = null) =>
        AssertRoundTrip(JsonNode.Parse(left), JsonNode.Parse(right), rules);

    // --- Identical documents -----------------------------------------------

    [Test]
    public void Build_IdenticalDocuments_IsEmpty()
    {
        Assert.That(Build("""{"a":[1,{"b":null}],"c":"x"}""", """{"a":[1,{"b":null}],"c":"x"}"""), Is.Empty);
    }

    [Test]
    public void Build_OnlyMemberOrderDiffers_IsEmpty()
    {
        Assert.That(Build("""{"a":1,"b":{"x":1,"y":2}}""", """{"b":{"y":2,"x":1},"a":1}"""), Is.Empty);
    }

    // --- Objects and scalars -----------------------------------------------

    [Test]
    public void Build_ObjectChanges_ReplaceRemoveAdd()
    {
        Assert.That(Ops("""{"a":1,"b":2,"c":3}""", """{"a":1,"b":5,"d":4}"""), Is.EqualTo(
        [
            """{"op":"replace","path":"/b","value":5}""",
            """{"op":"remove","path":"/c"}""",
            """{"op":"add","path":"/d","value":4}""",
        ]));
    }

    [Test]
    public void Build_NumberText_IsExact()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Ops("""{"a":1}""", """{"a":1.0}"""), Is.EqualTo(["""{"op":"replace","path":"/a","value":1.0}"""]));
            Assert.That(Ops("""{"a":"0"}""", """{"a":0}"""), Is.EqualTo(["""{"op":"replace","path":"/a","value":0}"""]));
        });
    }

    [Test]
    public void Build_TypeChange_ReplacesTheWholeValue()
    {
        Assert.That(Ops("""{"a":{"x":1}}""", """{"a":[1]}"""),
            Is.EqualTo(["""{"op":"replace","path":"/a","value":[1]}"""]));
    }

    [Test]
    public void Build_RootChange_ReplacesTheRoot()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Ops("null", """{"a":true}"""), Is.EqualTo(["""{"op":"replace","path":"","value":{"a":true}}"""]));
            Assert.That(Ops("1", "2"), Is.EqualTo(["""{"op":"replace","path":"","value":2}"""]));
            Assert.That(Ops("""{"a":1}""", "null"), Is.EqualTo(["""{"op":"replace","path":"","value":null}"""]));
        });
    }

    [Test]
    public void Build_AddedNull_HasNullValue()
    {
        Assert.That(Ops("{}", """{"a":null}"""), Is.EqualTo(["""{"op":"add","path":"/a","value":null}"""]));
    }

    [Test]
    public void Build_PropertyNames_AreEscapedAsPointerTokens()
    {
        Assert.That(Ops("""{"a/b":1,"m~n":1,"":1}""", """{"a/b":2,"m~n":2,"":2}"""), Is.EqualTo(
        [
            """{"op":"replace","path":"/a~1b","value":2}""",
            """{"op":"replace","path":"/m~0n","value":2}""",
            """{"op":"replace","path":"/","value":2}""",
        ]));
    }

    // --- Arrays ------------------------------------------------------------

    [Test]
    public void Build_ArrayRemovals_GoFromTheHighestIndexDown()
    {
        Assert.That(Ops("""["a","b","c","d"]""", """["b","d"]"""), Is.EqualTo(
        [
            """{"op":"remove","path":"/2"}""",
            """{"op":"remove","path":"/0"}""",
        ]));
    }

    [Test]
    public void Build_ArrayAdditions_UseExplicitIndices()
    {
        Assert.That(Ops("""["b"]""", """["a","b","c"]"""), Is.EqualTo(
        [
            """{"op":"add","path":"/0","value":"a"}""",
            """{"op":"add","path":"/2","value":"c"}""",
        ]));
    }

    [Test]
    public void Build_ChangeInsidePairedElement_UsesItsLeftIndex()
    {
        Assert.That(Ops("""[0,{"id":1,"n":"x"}]""", """[{"id":1,"n":"y"}]""", [ById]), Is.EqualTo(
        [
            """{"op":"replace","path":"/1/n","value":"y"}""",
            """{"op":"remove","path":"/0"}""",
        ]));
    }

    [Test]
    public void Build_KeyedReorder_IsOneMove()
    {
        Assert.That(Ops("""[{"id":1},{"id":2},{"id":3}]""", """[{"id":2},{"id":3},{"id":1}]""", [ById]),
            Is.EqualTo(["""{"op":"move","from":"/0","path":"/2"}"""]));
    }

    [Test]
    public void Build_KeyedReverse_MovesAllButOne()
    {
        var patch = Build("""[{"id":1},{"id":2},{"id":3},{"id":4}]""", """[{"id":4},{"id":3},{"id":2},{"id":1}]""", [ById]);

        Assert.That(patch.Select(op => op.Op), Is.EqualTo(Enumerable.Repeat(JsonPatchOperationKind.Move, 3)));
    }

    [Test]
    public void Build_MixedArrayChanges_RoundTrip()
    {
        // A nested change, a removal, an addition and moves, all in one array.
        AssertRoundTrip(
            """[{"id":1,"v":1},{"id":2},{"id":3,"v":[1,2]},{"id":4},"plain",{"id":5}]""",
            """[{"id":5},{"id":6},{"id":3,"v":[2,3]},"plain",{"id":1,"v":2},"new",{"id":2}]""",
            [ById]);
    }

    [Test]
    public void Build_DuplicateKeys_RoundTrip()
    {
        AssertRoundTrip(
            """[{"id":1,"n":"a"},{"id":1,"n":"b"},{"id":2}]""",
            """[{"id":2},{"id":1,"n":"b"},{"id":1,"n":"c"},{"id":1,"n":"d"}]""",
            [ById]);
    }

    [Test]
    public void Build_NestedArraysInsideMovedElements_RoundTrip()
    {
        AssertRoundTrip(
            """{"a":[{"id":1,"l":[1,2,3]},{"id":2,"l":[{"id":9},{"id":8}]}]}""",
            """{"a":[{"id":2,"l":[{"id":8},{"id":9,"x":1}]},{"id":1,"l":[3,1]}]}""",
            [ById]);
    }

    // --- Test operations ---------------------------------------------------

    [Test]
    public void Build_WithTest_ChecksOldValuesBeforeRemoveAndReplace()
    {
        Assert.That(Ops("""{"a":1,"b":[1,2]}""", """{"a":2,"c":3}""", test: true), Is.EqualTo(
        [
            """{"op":"test","path":"/a","value":1}""",
            """{"op":"replace","path":"/a","value":2}""",
            """{"op":"test","path":"/b","value":[1,2]}""",
            """{"op":"remove","path":"/b"}""",
            """{"op":"add","path":"/c","value":3}""",
        ]));
    }

    [Test]
    public void Build_WithTest_FailsOnAnotherDocument()
    {
        var patch = Build("""{"a":1}""", """{"a":2}""", test: true);

        Assert.That(() => Apply(JsonNode.Parse("""{"a":5}"""), patch), Throws.InvalidOperationException);
    }

    // --- The guarantee -----------------------------------------------------

    private static readonly (string Left, string Right)[] Pairs =
    [
        ("""{"a":1}""", """{"a":1}"""),
        ("""{"a":1,"b":2}""", """{"a":1}"""),
        ("""{"a":1}""", """{"a":{"x":[1,2]}}"""),
        ("""[1,2,3,4]""", """[1,9,3]"""),
        ("""[1,2,3]""", """[]"""),
        ("""[]""", """[1,[2],{"3":3}]"""),
        ("""[{"id":1,"n":"x"},{"id":2}]""", """[{"id":0},{"id":1,"n":"y"},{"id":2}]"""),
        ("""null""", """{"a":true}"""),
        ("""{"a":{"b":[{"c":1},{"c":2}]},"d":"x"}""", """{"a":{"b":[{"c":2},{"c":3}]},"e":"x"}"""),
        ("""{"n":[1,1.0,1e0,"1"]}""", """{"n":["1",1e0,1.0,1]}"""),
        ("""{"s":"é","t":"\u00e9"}""", """{"s":"\u00e9","t":"è"}"""),
        ("""[[1,2],[3,4]]""", """[[3,4],[1,2],[1]]"""),
    ];

    [TestCaseSource(nameof(Pairs))]
    public void Build_Pairs_RoundTrip((string Left, string Right) pair)
    {
        AssertRoundTrip(pair.Left, pair.Right);
        AssertRoundTrip(pair.Left, pair.Right, [ById]);
    }

    [TestCase("items")]
    [TestCase("numbers")]
    [TestCase("package")]
    public void Build_Samples_RoundTrip(string name)
    {
        var left = JsonNode.Parse(File.ReadAllText(Sample($"{name}-left.json")));
        var right = JsonNode.Parse(File.ReadAllText(Sample($"{name}-right.json")));
        ArrayKeyRule byTypeAndName = new([JsonKeyPath.Parse("Type"), JsonKeyPath.Parse("Name")], []);

        AssertRoundTrip(left, right);
        AssertRoundTrip(right, left);
        AssertRoundTrip(left, right, [byTypeAndName, ById]);
        AssertRoundTrip(right, left, [byTypeAndName, ById]);
    }

    [Test]
    public void Build_RandomPairs_RoundTrip()
    {
        var random = new Random(6902);
        for (var i = 0; i < 500; i++)
        {
            var left = RandomNode(random, depth: 0);
            var right = Mutate(random, left?.DeepClone(), depth: 0);
            AssertRoundTrip(left, right, [ById]);
            AssertRoundTrip(left, right);
        }
    }

    private static readonly string[] Keys = ["a", "b", "c", "a/b", "m~n"];

    private static JsonNode? RandomNode(Random random, int depth)
    {
        var kind = depth >= 3 ? random.Next(4) : random.Next(7);
        switch (kind)
        {
            case 0: return null;
            case 1: return JsonValue.Create(random.Next(4));
            case 2: return JsonNode.Parse(random.Next(2) == 0 ? "1.0" : "\"1\"");
            case 3: return JsonValue.Create(Keys[random.Next(Keys.Length)]);
            case 4:
            {
                var obj = new JsonObject();
                foreach (var key in Keys.Where(_ => random.Next(2) == 0))
                    obj[key] = RandomNode(random, depth + 1);
                return obj;
            }
            case 5:
            {
                // Keyed objects, possibly with duplicate keys.
                var array = new JsonArray();
                for (var i = random.Next(6); i > 0; i--)
                    array.Add(new JsonObject { ["id"] = random.Next(5), ["v"] = RandomNode(random, depth + 1) });
                return array;
            }
            default:
            {
                var array = new JsonArray();
                for (var i = random.Next(6); i > 0; i--)
                    array.Add(RandomNode(random, depth + 1));
                return array;
            }
        }
    }

    /// <summary>A copy of <paramref name="node"/> with random edits: changed values, insertions, removals, shuffles.</summary>
    private static JsonNode? Mutate(Random random, JsonNode? node, int depth)
    {
        if (random.Next(8) == 0)
            return RandomNode(random, depth);

        switch (node)
        {
            case JsonObject obj:
                foreach (var key in obj.Select(p => p.Key).ToList())
                {
                    if (random.Next(5) == 0)
                        obj.Remove(key);
                    else
                        obj[key] = Mutate(random, obj[key]?.DeepClone(), depth + 1);
                }
                if (random.Next(3) == 0)
                    obj[Keys[random.Next(Keys.Length)]] = RandomNode(random, depth + 1);
                return obj;
            case JsonArray array:
            {
                var items = array.Select(item => Mutate(random, item?.DeepClone(), depth + 1)).ToList();
                items.RemoveAll(_ => random.Next(5) == 0);
                for (var i = random.Next(3); i > 0; i--)
                    items.Insert(random.Next(items.Count + 1), RandomNode(random, depth + 1));
                if (random.Next(2) == 0)
                    items = [.. items.OrderBy(_ => random.Next())];
                return new JsonArray([.. items]);
            }
            default:
                return node;
        }
    }
}
