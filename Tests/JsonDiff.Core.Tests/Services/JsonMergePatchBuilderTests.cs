using System.Text.Json.Nodes;
using JsonDiff.Core.Services;

namespace JsonDiff.Core.Tests.Services;

/// <summary><see cref="JsonMergePatchBuilder"/>; every patch is applied again with <see cref="JsonMergePatchApplier"/>.</summary>
[TestFixture]
public class JsonMergePatchBuilderTests
{
    /// <summary>Builds the patch, checks that it turns left into right, and returns it as compact JSON text.</summary>
    private static string Build(string left, string right)
    {
        var (l, r) = (JsonNode.Parse(left), JsonNode.Parse(right));
        var patch = JsonMergePatchBuilder.Build(l, r);

        var result = JsonMergePatchApplier.Apply(l, patch);
        Assert.That(JsonMergePatchBuilder.AreIdentical(result, r), Is.True, $"{Text(patch)} gives {Text(result)}");
        return Text(patch);
    }

    private static string Text(JsonNode? node) => node?.ToJsonString() ?? "null";

    private static IEnumerable<TestCaseData> RfcCases()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "rfc7396-appendix-a.json");
        var cases = JsonNode.Parse(File.ReadAllText(path))!.AsArray().Skip(1); // the file's header
        return cases.Select((node, i) =>
            new TestCaseData(Text(node!["doc"]), Text(node["expected"])).SetArgDisplayNames($"Example {i + 1}"));
    }

    /// <summary>The patch may differ from the RFC's: more than one gives the same result.</summary>
    [TestCaseSource(nameof(RfcCases))]
    public void Build_RfcExample_GivesTheExpectedDocument(string left, string right)
    {
        Build(left, right);
    }

    [TestCase("""{"a":1,"b":2,"c":3}""", """{"y":1,"c":4,"a":1,"x":2}""", """{"b":null,"c":4,"y":1,"x":2}""", TestName = "Build_ChangedAndRemovedMembersFirst_ThenNewOnes")]
    [TestCase("""{"a":{"b":1,"c":2},"d":{"e":1}}""", """{"a":{"b":1,"c":3},"d":{"e":1}}""", """{"a":{"c":3}}""", TestName = "Build_NestedChange_LeavesOutTheRest")]
    [TestCase("""{"a":{"b":1}}""", """{"a":{}}""", """{"a":{"b":null}}""", TestName = "Build_EmptiedObject_RemovesItsMembers")]
    [TestCase("""{"a":1}""", """{"a":{}}""", """{"a":{}}""", TestName = "Build_ScalarToEmptyObject")]
    [TestCase("""{"a":{"b":1}}""", """{"a":[]}""", """{"a":[]}""", TestName = "Build_ObjectToArray")]
    [TestCase("""{"a":[1,2,3],"b":[1]}""", """{"a":[1,3],"b":[1]}""", """{"a":[1,3]}""", TestName = "Build_ChangedArray_IsReplacedAsAWhole")]
    [TestCase("""{"a":[1,2]}""", """{"a":[2,1]}""", """{"a":[2,1]}""", TestName = "Build_ReorderedArray_IsAChange")]
    [TestCase("""{"a":1.0,"b":[1.0],"c":1.0}""", """{"a":1,"b":[1],"c":1.0}""", """{"a":1,"b":[1]}""", TestName = "Build_NumbersCompareByText")]
    [TestCase("""{"a":1,"b":[{"c":1,"d":2}]}""", """{"b":[{"d":2,"c":1}],"a":1}""", "{}", TestName = "Build_ReorderedMembers_AreNoChange")]
    [TestCase("""{"a":null}""", """{"a":null,"b":1}""", """{"b":1}""", TestName = "Build_UnchangedNull_IsLeftOut")]
    [TestCase("""{"a":null,"b":1}""", """{"b":1}""", """{"a":null}""", TestName = "Build_RemovedNull")]
    [TestCase("""{"a":null}""", """{"a":2}""", """{"a":2}""", TestName = "Build_NullToValue")]
    [TestCase("""{"a":1}""", """{"a":[null,{"x":null}]}""", """{"a":[null,{"x":null}]}""", TestName = "Build_NullsInArrays_AreKept")]
    [TestCase("""{"a":1}""", """{"a":1}""", "{}", TestName = "Build_IdenticalObjects")]
    [TestCase("[1]", "[1]", "[1]", TestName = "Build_IdenticalArrays_GiveTheArray")]
    [TestCase("\"x\"", "\"x\"", "\"x\"", TestName = "Build_IdenticalScalars_GiveTheScalar")]
    [TestCase("null", "null", "null", TestName = "Build_IdenticalNulls_GiveNull")]
    [TestCase("[1]", "{}", "{}", TestName = "Build_ArrayToEmptyObject")]
    [TestCase("""{"a":1}""", "null", "null", TestName = "Build_ObjectToNull")]
    [TestCase("null", """{"a":1}""", """{"a":1}""", TestName = "Build_NullToObject")]
    public void Build_GivesTheExpectedPatch(string left, string right, string expected)
    {
        Assert.That(Build(left, right), Is.EqualTo(expected));
    }

    [TestCase("""{"a":1}""", """{"a":null}""", "/a", TestName = "Build_ValueToNull_Throws")]
    [TestCase("{}", """{"a":null}""", "/a", TestName = "Build_NewNull_Throws")]
    [TestCase("[1]", """{"a":null}""", "/a", TestName = "Build_NullInANewDocument_Throws")]
    [TestCase("""{"x":[1]}""", """{"n":{"b":{"c":null}},"x":{"d":null}}""", "/n/b/c", "/x/d", TestName = "Build_NullsInNewObjects_Throws")]
    [TestCase("""{"b":1,"a":1,"k":null}""", """{"new":null,"a":null,"k":null,"b":null,"s/t~":null}""", "/new", "/a", "/b", "/s~1t~0",
        TestName = "Build_NamesAllNulls_InTheOrderOfTheRightDocument")]
    public void Build_NullThatCannotBeSet_Throws(string left, string right, params string[] paths)
    {
        var ex = Assert.Throws<JsonMergePatchNullException>(
            () => JsonMergePatchBuilder.Build(JsonNode.Parse(left), JsonNode.Parse(right)));

        Assert.That(ex!.Paths, Is.EqualTo(paths));
    }

    [TestCase("[1]", "{}", false)]
    [TestCase("""{"a":null}""", """{"b":null}""", false)]
    [TestCase("[1,2]", "[1]", false)]
    [TestCase("1.0", "1", false)]
    [TestCase("null", "null", true)]
    [TestCase("""{"a":1,"b":2}""", """{"b":2,"a":1}""", true)]
    public void AreIdentical_ComparesExactly(string left, string right, bool expected)
    {
        Assert.That(JsonMergePatchBuilder.AreIdentical(JsonNode.Parse(left), JsonNode.Parse(right)), Is.EqualTo(expected));
    }

    [Test]
    public void Build_PatchSharesNothingWithTheDocuments()
    {
        const string rightText = """{"a":[1],"b":{"c":1}}""";
        var right = JsonNode.Parse(rightText);

        var patch = JsonMergePatchBuilder.Build(JsonNode.Parse("{}"), right)!;
        patch["a"]![0] = 9;
        patch["b"]!["c"] = 9;

        Assert.That(Text(right), Is.EqualTo(rightText));
    }
}
