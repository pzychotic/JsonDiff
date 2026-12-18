using System.Text.Json.Nodes;
using JsonDiff.Core.Models;
using JsonDiff.Core.Services;

namespace JsonDiff.Core.Tests.Services;

/// <summary>
/// <see cref="JsonPatchApplier"/>: the operations of RFC 6902 with their failures, malformed patches, test equality,
/// and the round trip with <see cref="JsonPatchBuilder"/> on random documents.
/// </summary>
[TestFixture]
public class JsonPatchApplierTests
{
    /// <summary>Applies the patch text to the document text and returns the result as compact JSON text.</summary>
    private static string Apply(string document, string patch) =>
        JsonPatchApplier.Apply(JsonNode.Parse(document), JsonPatchApplier.Parse(JsonNode.Parse(patch)))?.ToJsonString() ?? "null";

    private static JsonPatchApplyException Fails(string document, string patch) =>
        Assert.Throws<JsonPatchApplyException>(() => Apply(document, patch))!;

    private static JsonPatchFormatException Malformed(string patch) =>
        Assert.Throws<JsonPatchFormatException>(() => JsonPatchApplier.Parse(JsonNode.Parse(patch)))!;

    // --- Operations --------------------------------------------------------

    [TestCase("""{"a":1}""", """[{"op":"add","path":"/b","value":2}]""", """{"a":1,"b":2}""")]
    [TestCase("""{"a":1,"b":2}""", """[{"op":"add","path":"/a","value":3}]""", """{"a":3,"b":2}""")]
    [TestCase("""[1,2]""", """[{"op":"add","path":"/1","value":9}]""", """[1,9,2]""")]
    [TestCase("""[1,2]""", """[{"op":"add","path":"/2","value":9}]""", """[1,2,9]""")]
    [TestCase("""[1,2]""", """[{"op":"add","path":"/-","value":9}]""", """[1,2,9]""")]
    [TestCase("""{"a":1}""", """[{"op":"add","path":"","value":[1]}]""", """[1]""")]
    [TestCase("""{"a":1}""", """[{"op":"add","path":"/b","value":null}]""", """{"a":1,"b":null}""")]
    [TestCase("""{"":1}""", """[{"op":"replace","path":"/","value":2}]""", """{"":2}""")]
    [TestCase("""{"a/b":1,"m~n":2}""", """[{"op":"remove","path":"/a~1b"},{"op":"replace","path":"/m~0n","value":3}]""", """{"m~n":3}""")]
    [TestCase("""[1,2,3]""", """[{"op":"remove","path":"/1"}]""", """[1,3]""")]
    [TestCase("""{"a":1,"b":2,"c":3}""", """[{"op":"replace","path":"/b","value":5}]""", """{"a":1,"b":5,"c":3}""")]
    [TestCase("""[1,2]""", """[{"op":"replace","path":"/0","value":{"x":1}}]""", """[{"x":1},2]""")]
    [TestCase("""{"a":1}""", """[{"op":"replace","path":"","value":"x"}]""", "\"x\"")]
    [TestCase("""{"a":{"b":1},"c":2}""", """[{"op":"move","from":"/a/b","path":"/d"}]""", """{"a":{},"c":2,"d":1}""")]
    [TestCase("""{"a":1,"b":2}""", """[{"op":"move","from":"/a","path":"/a"}]""", """{"a":1,"b":2}""")]
    [TestCase("""[1,2,3,4]""", """[{"op":"move","from":"/0","path":"/3"}]""", """[2,3,4,1]""")]
    [TestCase("""{"a":{"x":1},"b":[]}""", """[{"op":"copy","from":"/a","path":"/b/0"},{"op":"replace","path":"/b/0/x","value":2}]""", """{"a":{"x":1},"b":[{"x":2}]}""")]
    // Where JsonPatch.Net departs from RFC 6902: copy and move are an add of the value at from (sections 4.4, 4.5), so
    // they may take the whole document, or replace it, and a copy onto its own array index inserts a second element.
    [TestCase("""{"a":1}""", """[{"op":"copy","from":"","path":"/b"}]""", """{"a":1,"b":{"a":1}}""")]
    [TestCase("""{"a":[1]}""", """[{"op":"copy","from":"/a","path":""}]""", """[1]""")]
    [TestCase("""{"a":[1]}""", """[{"op":"move","from":"/a","path":""}]""", """[1]""")]
    [TestCase("""[2,0,1]""", """[{"op":"copy","from":"/1","path":"/1"}]""", """[2,0,0,1]""")]
    [TestCase("""{"a":1}""", """[{"op":"copy","from":"/a","path":"/a"}]""", """{"a":1}""")]
    // A move removes first, then adds: the target is resolved in the array without the moved element.
    [TestCase("""["a","b",{"x":1}]""", """[{"op":"move","from":"/0","path":"/1/y"}]""", """["b",{"x":1,"y":"a"}]""")]
    [TestCase("""{"a":[1]}""", """[{"op":"test","path":"/a","value":[1]}]""", """{"a":[1]}""")]
    [TestCase("""{"a":1}""", "[]", """{"a":1}""")]
    public void Apply_Operation_GivesTheExpectedDocument(string document, string patch, string expected)
    {
        Assert.That(Apply(document, patch), Is.EqualTo(expected));
    }

    [Test]
    public void Apply_KeepsNumberText()
    {
        Assert.That(Apply("""{"a":1.0,"b":1}""", """[{"op":"replace","path":"/b","value":2.50}]"""),
            Is.EqualTo("""{"a":1.0,"b":2.50}"""));
    }

    [Test]
    public void Apply_DoesNotChangeTheDocumentOrThePatch()
    {
        var document = JsonNode.Parse("""{"a":[1],"b":{"c":2}}""");
        var patch = JsonPatchApplier.Parse(JsonNode.Parse("""[{"op":"add","path":"/a/-","value":{"x":1}},{"op":"remove","path":"/b"}]"""));

        var first = JsonPatchApplier.Apply(document, patch);
        first!["a"]![1]!["x"] = 2;
        var second = JsonPatchApplier.Apply(document, patch);

        Assert.Multiple(() =>
        {
            Assert.That(document!.ToJsonString(), Is.EqualTo("""{"a":[1],"b":{"c":2}}"""));
            Assert.That(second!.ToJsonString(), Is.EqualTo("""{"a":[1,{"x":1}]}"""));
        });
    }

    [Test]
    public void Apply_FailingOperation_LeavesTheDocumentUnchanged()
    {
        var document = JsonNode.Parse("""{"a":1}""");
        var patch = JsonPatchApplier.Parse(JsonNode.Parse("""[{"op":"remove","path":"/a"},{"op":"remove","path":"/a"}]"""));

        Assert.Throws<JsonPatchApplyException>(() => JsonPatchApplier.Apply(document, patch));
        Assert.That(document!.ToJsonString(), Is.EqualTo("""{"a":1}"""));
    }

    // --- Failures ----------------------------------------------------------

    [TestCase("""{"a":1}""", """[{"op":"remove","path":"/b"}]""", "/b does not exist")]
    [TestCase("""{"a":1}""", """[{"op":"replace","path":"/b","value":1}]""", "/b does not exist")]
    [TestCase("""{"a":1}""", """[{"op":"add","path":"/b/c","value":1}]""", "/b/c does not exist: /b does not")]
    [TestCase("""{"a":1}""", """[{"op":"add","path":"/a/c","value":1}]""", "/a is a number, not an object or array")]
    [TestCase("""{"a":null}""", """[{"op":"remove","path":"/a/b"}]""", "/a/b does not exist: /a is null")]
    [TestCase("""[1,2]""", """[{"op":"add","path":"/3","value":1}]""", "index 3 is past the end of the document, which has 2 elements")]
    [TestCase("""[1,2]""", """[{"op":"remove","path":"/2"}]""", "/2 does not exist")]
    [TestCase("""[1,2]""", """[{"op":"remove","path":"/-"}]""", "/- does not exist: - is past the last element")]
    [TestCase("""[1,2]""", """[{"op":"replace","path":"/01","value":1}]""", "\"01\" is not an index into the array the document")]
    [TestCase("""{"a":[1]}""", """[{"op":"remove","path":"/a/x"}]""", "\"x\" is not an index into the array /a")]
    [TestCase("""{"a":{"b":1}}""", """[{"op":"move","from":"/a","path":"/a/b/c"}]""", "/a cannot be moved into its own child")]
    [TestCase("""{"a":1}""", """[{"op":"move","from":"/x","path":"/y"}]""", "/x does not exist")]
    [TestCase("""{"a":1}""", """[{"op":"copy","from":"/x","path":"/y"}]""", "/x does not exist")]
    [TestCase("""{"a":1}""", """[{"op":"copy","from":"/x","path":"/x"}]""", "/x does not exist")]
    [TestCase("""{"a":1}""", """[{"op":"move","from":"","path":"/b"}]""", "the document cannot be moved into its own child")]
    [TestCase("""{"a":1}""", """[{"op":"move","from":"/x","path":"/x"}]""", "/x does not exist")]
    [TestCase("""[1,{"a":[]},null]""", """[{"op":"move","from":"/0","path":"/1/b"}]""", "/1 is null, not an object or array")]
    [TestCase("""[1]""", """[{"op":"replace","path":"/-","value":2}]""", "/- does not exist: - is past the last element")]
    [TestCase("""{"a":1}""", """[{"op":"remove","path":""}]""", "the whole document cannot be removed")]
    [TestCase("""{"a":"1.0.1"}""", """[{"op":"test","path":"/a","value":"1.0.0"}]""", "expected \"1.0.0\", found \"1.0.1\"")]
    [TestCase("""{"a":1}""", """[{"op":"test","path":"/b","value":1}]""", "/b does not exist")]
    public void Apply_OperationThatDoesNotFit_FailsWithTheReason(string document, string patch, string reason)
    {
        Assert.That(Fails(document, patch).Reason, Is.EqualTo(reason));
    }

    [Test]
    public void Apply_Failure_NamesTheOperation()
    {
        var ex = Fails("""{"version":"1.0.1","a":1}""",
            """[{"op":"remove","path":"/a"},{"op":"test","path":"/version","value":"1.0.0"}]""");

        Assert.Multiple(() =>
        {
            Assert.That(ex.Index, Is.EqualTo(1));
            Assert.That(ex.Message, Is.EqualTo("patch[1] (test /version): expected \"1.0.0\", found \"1.0.1\""));
        });
    }

    [Test]
    public void Apply_MoveFailure_NamesFromAndPath()
    {
        Assert.That(Fails("{}", """[{"op":"move","from":"/x","path":"/y"}]""").Message,
            Is.EqualTo("patch[0] (move /x to /y): /x does not exist"));
    }

    [Test]
    public void Apply_TestFailure_CutsLongValues()
    {
        var long_ = new string('x', 200);
        var ex = Fails($$"""{"a":"{{long_}}"}""", """[{"op":"test","path":"/a","value":"y"}]""");

        Assert.That(ex.Reason, Has.Length.LessThan(120).And.EndsWith("…"));
    }

    // --- Malformed patches -------------------------------------------------

    [TestCase("""{"op":"add","path":"/a","value":1}""", "A JSON Patch must be an array of operations.")]
    [TestCase("""[1]""", "patch[0]: an operation must be an object")]
    [TestCase("""[{"path":"/a"}]""", "patch[0]: \"op\" is missing")]
    [TestCase("""[{"op":1,"path":"/a"}]""", "patch[0]: \"op\" must be a string")]
    [TestCase("""[{"op":"remove","path":"/a"},{"op":"delete","path":"/a"}]""", "patch[1]: unknown op \"delete\"")]
    [TestCase("""[{"op":"remove"}]""", "patch[0]: \"path\" is missing")]
    [TestCase("""[{"op":"add","path":"/a"}]""", "patch[0]: add needs a \"value\"")]
    [TestCase("""[{"op":"test","path":"/a"}]""", "patch[0]: test needs a \"value\"")]
    [TestCase("""[{"op":"move","path":"/a"}]""", "patch[0]: \"from\" is missing")]
    [TestCase("""[{"op":"copy","from":null,"path":"/a"}]""", "patch[0]: \"from\" must be a string")]
    [TestCase("""[{"op":"remove","path":"a"}]""", "patch[0]: \"path\" \"a\" is not a JSON Pointer: it must be empty or start with /")]
    [TestCase("""[{"op":"remove","path":"/a~2"}]""", "patch[0]: \"path\" \"/a~2\" is not a JSON Pointer: ~ must be followed by 0 or 1")]
    [TestCase("""[{"op":"move","from":"/a~","path":"/b"}]""", "patch[0]: \"from\" \"/a~\" is not a JSON Pointer: ~ must be followed by 0 or 1")]
    public void Parse_MalformedPatch_FailsWithTheReason(string patch, string message)
    {
        Assert.That(Malformed(patch).Message, Is.EqualTo(message));
    }

    [Test]
    public void Parse_IgnoresUnknownMembers()
    {
        var operations = JsonPatchApplier.Parse(JsonNode.Parse("""[{"op":"remove","path":"/a","value":1,"comment":"x"}]"""));

        Assert.That(operations, Is.EqualTo([new JsonPatchOperation(JsonPatchOperationKind.Remove, "/a")]));
    }

    [Test]
    public void Apply_HandBuiltOperationWithInvalidPointer_IsMalformed()
    {
        Assert.Throws<JsonPatchFormatException>(() =>
            JsonPatchApplier.Apply(JsonNode.Parse("{}"), [new JsonPatchOperation(JsonPatchOperationKind.Remove, "a")]));
    }

    // --- Test equality -----------------------------------------------------

    [TestCase("1", "1.0")]
    [TestCase("150", "1.5e2")]
    [TestCase("1.50E+2", "15e1")]
    [TestCase("0", "-0.0")]
    [TestCase("0.001", "1e-3")]
    [TestCase("123456789012345678901234567890", "1.2345678901234567890123456789e29")]
    [TestCase("\"é\"", "\"\\u00e9\"")]
    [TestCase("""{"a":1,"b":[1,{"c":2}]}""", """{"b":[1.0,{"c":2}],"a":1}""")]
    [TestCase("null", "null")]
    [TestCase("true", "true")]
    public void RfcEquals_EqualValues_AreEqual(string a, string b)
    {
        Assert.That(JsonPatchApplier.RfcEquals(JsonNode.Parse(a), JsonNode.Parse(b)), Is.True);
    }

    [TestCase("1", "\"1\"")]
    [TestCase("1", "1.0001")]
    [TestCase("123456789012345678901234567890", "123456789012345678901234567891")]
    [TestCase("true", "false")]
    [TestCase("null", "false")]
    [TestCase("[1,2]", "[2,1]")]
    [TestCase("""{"a":1}""", """{"a":1,"b":null}""")]
    [TestCase("[]", "{}")]
    public void RfcEquals_DifferentValues_AreNotEqual(string a, string b)
    {
        Assert.That(JsonPatchApplier.RfcEquals(JsonNode.Parse(a), JsonNode.Parse(b)), Is.False);
    }

    // --- Round trip with JsonPatchBuilder ------------------------------------

    [Test]
    public void Apply_BuiltPatches_GiveTheRightDocumentExactly()
    {
        var random = new Random(6902);
        var byId = new ArrayKeyRule([JsonKeyPath.Parse("id")], []);
        for (var i = 0; i < 500; i++)
        {
            var left = RandomNode(random, depth: 0);
            var right = RandomNode(random, depth: 0);
            foreach (var rules in new[] { null, new[] { byId } })
            {
                var patch = JsonPatchBuilder.Build(left, right, rules, test: true);
                var patched = JsonPatchApplier.Apply(left, patch);
                Assert.That(Canonical(patched), Is.EqualTo(Canonical(right)),
                    $"left {left?.ToJsonString()}\nright {right?.ToJsonString()}");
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

    private static readonly string[] Keys = ["a", "b", "a/b", "m~n", ""];

    private static JsonNode? RandomNode(Random random, int depth)
    {
        switch (depth >= 3 ? random.Next(4) : random.Next(6))
        {
            case 0: return null;
            case 1: return JsonValue.Create(random.Next(3));
            case 2: return JsonNode.Parse(random.Next(2) == 0 ? "1.0" : "\"1\"");
            case 3: return JsonValue.Create(Keys[random.Next(Keys.Length)]);
            case 4:
            {
                var obj = new JsonObject();
                foreach (var key in Keys.Where(_ => random.Next(2) == 0))
                    obj[key] = RandomNode(random, depth + 1);
                return obj;
            }
            default:
            {
                var array = new JsonArray();
                for (var i = random.Next(5); i > 0; i--)
                {
                    array.Add(random.Next(2) == 0
                        ? new JsonObject { ["id"] = random.Next(4), ["v"] = RandomNode(random, depth + 1) }
                        : RandomNode(random, depth + 1));
                }
                return array;
            }
        }
    }
}
