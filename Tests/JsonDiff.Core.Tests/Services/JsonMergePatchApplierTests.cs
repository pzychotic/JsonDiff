using System.Text.Json.Nodes;
using JsonDiff.Core.Models;
using JsonDiff.Core.Services;

namespace JsonDiff.Core.Tests.Services;

/// <summary><see cref="JsonMergePatchApplier"/>: the examples of RFC 7396 Appendix A, and what they leave open.</summary>
[TestFixture]
public class JsonMergePatchApplierTests
{
    /// <summary>Applies the patch text to the document text and returns the result as compact JSON text.</summary>
    private static string Apply(string document, string patch) =>
        Text(JsonMergePatchApplier.Apply(JsonNode.Parse(document), JsonNode.Parse(patch)));

    private static string Text(JsonNode? node) => node?.ToJsonString() ?? "null";

    private static IEnumerable<TestCaseData> RfcCases()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "rfc7396-appendix-a.json");
        var cases = JsonNode.Parse(File.ReadAllText(path))!.AsArray().Skip(1); // the file's header
        return cases.Select((node, i) =>
            new TestCaseData(Text(node!["doc"]), Text(node["patch"]), Text(node["expected"])).SetArgDisplayNames($"Example {i + 1}"));
    }

    [TestCaseSource(nameof(RfcCases))]
    public void Apply_RfcExample_GivesTheExpectedDocument(string document, string patch, string expected)
    {
        Assert.That(Apply(document, patch), Is.EqualTo(expected));
    }

    [TestCase("""{"a":1,"b":2,"c":3}""", """{"d":4,"b":5}""", """{"a":1,"b":5,"c":3,"d":4}""", TestName = "Apply_KeepsMemberOrder")]
    [TestCase("""{"a":1.0,"b":1}""", """{"b":1.50}""", """{"a":1.0,"b":1.50}""", TestName = "Apply_KeepsNumberText")]
    [TestCase("""{"a":[1]}""", """{"a":[null,{"x":null}]}""", """{"a":[null,{"x":null}]}""", TestName = "Apply_NullsInArrays_AreKept")]
    [TestCase("{}", """{"a":{"b":null,"c":{"d":null,"e":1}}}""", """{"a":{"c":{"e":1}}}""", TestName = "Apply_NullsInNewObjects_AreLeftOut")]
    [TestCase("""{"a":1}""", """{"x":null}""", """{"a":1}""", TestName = "Apply_RemovingAMissingMember_ChangesNothing")]
    [TestCase("""{"a":{"b":1}}""", """{"a":{}}""", """{"a":{"b":1}}""", TestName = "Apply_EmptyObject_ChangesNothing")]
    [TestCase("null", """{"a":1}""", """{"a":1}""", TestName = "Apply_NullDocument_BecomesAnObject")]
    [TestCase("""{"a":null}""", """{"a":{"b":1}}""", """{"a":{"b":1}}""", TestName = "Apply_NullMember_BecomesAnObject")]
    public void Apply_GivesTheExpectedDocument(string document, string patch, string expected)
    {
        Assert.That(Apply(document, patch), Is.EqualTo(expected));
    }

    [Test]
    public void Apply_ChangesNeitherTheDocumentNorThePatch()
    {
        const string documentText = """{"a":{"b":1},"c":2}""";
        const string patchText = """{"a":{"b":null,"d":[1]},"c":null,"e":{"f":1}}""";
        var document = JsonNode.Parse(documentText);
        var patch = JsonNode.Parse(patchText);

        var result = JsonMergePatchApplier.Apply(document, patch)!;
        result["a"]!["d"]![0] = 9;
        result["e"]!["f"] = 9;

        Assert.Multiple(() =>
        {
            Assert.That(Text(document), Is.EqualTo(documentText));
            Assert.That(Text(patch), Is.EqualTo(patchText));
        });
    }

    [Test]
    public void Apply_ParsedJson_IsLaidOutLikeTheDocument()
    {
        var document = ParsedJson.Parse("{\r\n\t\"a\": 1,\r\n\t\"b\": 2\r\n}\r\n");

        var result = JsonMergePatchApplier.Apply(document, JsonNode.Parse("""{"a":null,"c":"ö"}"""));

        Assert.That(result.Text, Is.EqualTo("{\r\n\t\"b\": 2,\r\n\t\"c\": \"ö\"\r\n}\r\n"));
    }
}
