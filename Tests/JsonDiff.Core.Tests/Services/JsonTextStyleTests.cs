using System.Text.Json.Nodes;
using JsonDiff.Core.Models;
using JsonDiff.Core.Services;

namespace JsonDiff.Core.Tests.Services;

/// <summary><see cref="JsonTextStyle"/>, and <see cref="JsonPatchApplier"/> giving its result in the document's style.</summary>
[TestFixture]
public class JsonTextStyleTests
{
    private static readonly JsonNode Document = JsonNode.Parse("""{"a":[1,2],"b":"ü"}""")!;

    [TestCase("""{"x":0}""", """{"a":[1,2],"b":"ü"}""")]
    [TestCase("{\"x\":0}\n", "{\"a\":[1,2],\"b\":\"ü\"}\n")]
    [TestCase("{\n  \"x\": 0\n}\n", "{\n  \"a\": [\n    1,\n    2\n  ],\n  \"b\": \"ü\"\n}\n")]
    [TestCase("{\r\n\t\"x\": 0\r\n}", "{\r\n\t\"a\": [\r\n\t\t1,\r\n\t\t2\r\n\t],\r\n\t\"b\": \"ü\"\r\n}")]
    [TestCase("{\n    \"x\": [\n        0\n    ]\n}", "{\n    \"a\": [\n        1,\n        2\n    ],\n    \"b\": \"ü\"\n}")]
    [TestCase("{\n\"x\": 0\n}", "{\n  \"a\": [\n    1,\n    2\n  ],\n  \"b\": \"ü\"\n}")]
    public void Format_FollowsTheStyleOfTheText(string text, string expected)
    {
        Assert.That(JsonTextStyle.Of(text).Format(Document), Is.EqualTo(expected));
    }

    [Test]
    public void Format_Null_IsNull()
    {
        Assert.That(JsonTextStyle.Of("{}\n").Format(null), Is.EqualTo("null\n"));
    }

    [Test]
    public void Format_KeepsNumberTexts()
    {
        Assert.That(JsonTextStyle.Of("{}").Format(JsonNode.Parse("[1.0,1e3]")), Is.EqualTo("[1.0,1e3]"));
    }

    [Test]
    public void ApplyParsed_GivesTheResultInTheDocumentsStyleWithItsSourceLines()
    {
        var document = ParsedJson.Parse("{\n    \"a\": 1\n}\n");
        var patch = JsonPatchApplier.Parse(JsonNode.Parse("""[{"op":"add","path":"/b","value":2}]"""));

        var result = JsonPatchApplier.Apply(document, patch);

        Assert.Multiple(() =>
        {
            Assert.That(result.Text, Is.EqualTo("{\n    \"a\": 1,\n    \"b\": 2\n}\n"));
            Assert.That(JsonDiffer.Format(result).Select(line => line.SourceLine), Is.EqualTo(new int?[] { 1, 2, 3, 4 }));
        });
    }

    [Test]
    public void ApplyParsed_DocumentWithoutText_IsIndentedByTwoSpaces()
    {
        var document = new ParsedJson(JsonNode.Parse("""{"a":1}"""), SourceLines.None);

        var result = JsonPatchApplier.Apply(document, []);

        Assert.That(result.Text, Is.EqualTo("{\n  \"a\": 1\n}"));
    }
}
