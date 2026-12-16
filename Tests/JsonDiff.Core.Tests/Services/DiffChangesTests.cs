using System.Text.Json.Nodes;
using JsonDiff.Core.Models;
using JsonDiff.Core.Services;

namespace JsonDiff.Core.Tests.Services;

/// <summary>The <see cref="DiffResult.Changes"/> of <see cref="JsonDiffer"/>: their paths, messages and rows.</summary>
[TestFixture]
public class DiffChangesTests
{
    private static readonly ArrayKeyRule ById = new([JsonKeyPath.Parse("id")], []);

    private static JsonDiffOptions Rules(params ArrayKeyRule[] rules) => new() { ArrayKeyRules = rules };

    private static DiffResult Diff(string left, string right, JsonDiffOptions? options = null) =>
        JsonDiffer.Diff(JsonNode.Parse(left), JsonNode.Parse(right), options);

    private static string[] Messages(string left, string right, JsonDiffOptions? options = null) =>
        [.. Diff(left, right, options).Changes.Select(c => c.Describe())];

    private static readonly (string Left, string Right)[] Pairs =
    [
        ("""{"a":1}""", """{"a":1}"""),
        ("""{"a":1,"b":2}""", """{"a":1}"""),
        ("""{"a":1}""", """{"a":{"x":[1,2]}}"""),
        ("""[1,2,3,4]""", """[1,9,3]"""),
        ("""[1,2,3]""", """[]"""),
        ("""[{"id":1,"n":"x"},{"id":2}]""", """[{"id":0},{"id":1,"n":"y"},{"id":2}]"""),
        ("""null""", """{"a":true}"""),
        ("""{"a":{"b":[{"c":1},{"c":2}]},"d":"x"}""", """{"a":{"b":[{"c":2},{"c":3}]},"e":"x"}"""),
    ];

    // --- Invariants ---------------------------------------------------------

    [TestCaseSource(nameof(Pairs))]
    public void Changes_OnePerCountedDifference((string Left, string Right) pair)
    {
        var result = Diff(pair.Left, pair.Right, Rules(ById));

        Assert.Multiple(() =>
        {
            Assert.That(result.Changes, Has.Count.EqualTo(result.Summary.Total));
            Assert.That(result.Changes.Count(c => c.Kind == DiffChangeKind.Modified), Is.EqualTo(result.Summary.Modified));
            Assert.That(result.Changes.Count(c => c.Kind == DiffChangeKind.TypeChanged), Is.EqualTo(result.Summary.TypeChanged));
            Assert.That(result.Changes.Count(c => c.Kind == DiffChangeKind.LeftOnly), Is.EqualTo(result.Summary.LeftOnly));
            Assert.That(result.Changes.Count(c => c.Kind == DiffChangeKind.RightOnly), Is.EqualTo(result.Summary.RightOnly));
        });
    }

    [TestCaseSource(nameof(Pairs))]
    public void Changes_CoverExactlyTheDifferingRowsInRowOrder((string Left, string Right) pair)
    {
        var result = Diff(pair.Left, pair.Right, Rules(ById));

        var covered = result.Changes.SelectMany(c => Enumerable.Range(c.StartRow, c.EndRow - c.StartRow + 1)).ToList();
        var differing = Enumerable.Range(0, result.Left.Count)
            .Where(row => result.Left[row].Kind is not (DiffLineKind.Unchanged or DiffLineKind.Ignored)
                          || result.Right[row].Kind is not (DiffLineKind.Unchanged or DiffLineKind.Ignored));
        Assert.That(covered, Is.EqualTo(differing));
    }

    // --- Messages -----------------------------------------------------------

    [Test]
    public void Modified_KeyedElement_ShowsKey()
    {
        var messages = Messages("""{"items":[{"id":42,"version":"1.2"}]}""", """{"items":[{"id":42,"version":"1.3"}]}""",
            Rules(ById));

        Assert.That(messages, Is.EqualTo(new[] { "$.items[id=42].version changed: \"1.2\" → \"1.3\"" }));
    }

    [Test]
    public void LeftOnlyMember_IsRemovedWithItsValue()
    {
        var messages = Messages("""{"meta":{"author":"Tom","x":1}}""", """{"meta":{"x":1}}""");

        Assert.That(messages, Is.EqualTo(new[] { "$.meta.author removed: \"Tom\"" }));
    }

    [Test]
    public void RightOnlyElement_IsAddedAtItsRightIndex()
    {
        var messages = Messages("""{"tags":["a","b"]}""", """{"tags":["a","b","c"]}""");

        Assert.That(messages, Is.EqualTo(new[] { "$.tags[2] added: \"c\"" }));
    }

    [Test]
    public void TypeChange_ShowsTypesAndScalarValues()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Messages("""{"count":5}""", """{"count":"5"}"""),
                Is.EqualTo(new[] { "$.count type changed: number 5 → string \"5\"" }));
            Assert.That(Messages("""{"a":{"b":1}}""", """{"a":null}"""),
                Is.EqualTo(new[] { "$.a type changed: object → null null" }));
            Assert.That(Messages("""{"a":1}""", """[1]"""),
                Is.EqualTo(new[] { "$ type changed: object → array" }));
        });
    }

    [Test]
    public void ElementAtDifferentIndices_ShowsBoth()
    {
        var result = Diff("""[1,{"a":1}]""", """[0,1,{"a":2}]""");

        Assert.Multiple(() =>
        {
            Assert.That(result.Changes.Select(c => c.Describe()),
                Is.EqualTo(new[] { "$[0] added: 0", "$[1→2].a changed: 1 → 2" }));
            var modified = result.Changes[1];
            Assert.That(modified.LeftPath!.ToString(), Is.EqualTo("$[1].a"));
            Assert.That(modified.RightPath!.ToString(), Is.EqualTo("$[2].a"));
        });
    }

    [Test]
    public void OneSidedChangeInsideShiftedElement_ShowsParentIndicesAndOwnSide()
    {
        var result = Diff("""[1,{"t":[1,2]}]""", """[0,1,{"t":[1]}]""");
        var removed = result.Changes.Single(c => c.Kind == DiffChangeKind.LeftOnly);

        Assert.Multiple(() =>
        {
            Assert.That(removed.Path, Is.EqualTo("$[1→2].t[1]"));
            Assert.That(removed.LeftPath!.ToString(), Is.EqualTo("$[1].t[1]"));
            Assert.That(removed.RightPath, Is.Null);
        });
    }

    [Test]
    public void Containers_AreSummarizedBySize()
    {
        Assert.That(Messages("""{}""", """{"a":{"x":1,"y":2},"b":[1],"c":{},"d":[]}"""), Is.EqualTo(new[]
        {
            "$.a added: {…} (2 members)", "$.b added: […] (1 item)", "$.c added: {}", "$.d added: []",
        }));
    }

    [Test]
    public void LongValues_AreCutOff()
    {
        var text = new string('x', 100);
        var message = Messages($$"""{"a":"{{text}}"}""", """{}""").Single();

        Assert.That(message, Is.EqualTo($"$.a removed: \"{new string('x', DiffChange.MaxValueLength - 2)}…"));
    }

    [Test]
    public void OddPropertyNames_AreBracketQuoted()
    {
        Assert.That(Messages("""{"odd key":1,"it's":2,"ä_1":3,"1a":4}""", """{}"""), Is.EquivalentTo(new[]
        {
            "$['odd key'] removed: 1", @"$['it\'s'] removed: 2", "$.ä_1 removed: 3", "$['1a'] removed: 4",
        }));
    }

    [Test]
    public void MultiKeyRule_JoinsKeysInRuleOrderAndLeavesOutMissingOnes()
    {
        var rule = new ArrayKeyRule([JsonKeyPath.Parse("type"), JsonKeyPath.Parse("id")], []);

        var messages = Messages("""[{"type":"a","id":42,"v":1},{"id":7,"v":1}]""",
            """[{"type":"a","id":42,"v":2},{"id":7,"v":2}]""", Rules(rule));

        Assert.That(messages, Is.EqualTo(new[]
        {
            """$[id=7].v changed: 1 → 2""", """$[type="a",id=42].v changed: 1 → 2""",
        }));
    }

    [Test]
    public void DuplicateKeys_AddTheIndex()
    {
        var messages = Messages("""[{"id":1,"v":1},{"id":1,"v":2}]""", """[{"id":1,"v":1},{"id":1,"v":3}]""",
            Rules(ById));

        Assert.That(messages, Is.EqualTo(new[] { "$[id=1][1].v changed: 2 → 3" }));
    }

    [Test]
    public void IgnoredMembers_HaveNoChanges()
    {
        var options = new JsonDiffOptions { IgnoreRules = [new IgnoreRule(["stamp"], [])] };

        Assert.That(Diff("""{"stamp":1,"a":1}""", """{"stamp":2}""", options).Changes.Select(c => c.Describe()),
            Is.EqualTo(new[] { "$.a removed: 1" }));
    }

    [Test]
    public void ChangeRows_SpanItsLines()
    {
        var result = Diff("""{"a":1}""", """{"a":1,"b":{"x":1}}""");
        var added = result.Changes.Single();

        Assert.Multiple(() =>
        {
            Assert.That(added.StartRow, Is.EqualTo(2));
            Assert.That(added.EndRow, Is.EqualTo(4));
            Assert.That(result.Right[added.StartRow].Text.Trim(), Is.EqualTo("\"b\": {"));
        });
    }
}
