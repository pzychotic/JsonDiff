using JsonDiff.Core.Models;

namespace JsonDiff.Core.Tests.Models;

[TestFixture]
public class DiffSummaryTests
{
    [TestCase(0, 0, 0, 0, 0, "No differences.")]
    [TestCase(0, 0, 0, 0, 1, "No differences; 1 hidden by ignore rules.")]
    [TestCase(1, 0, 0, 0, 0, "1 difference: 1 modified.")]
    [TestCase(2, 0, 0, 1, 4, "3 differences: 2 modified, 1 only in right; 4 hidden by ignore rules.")]
    public void Describe_MentionsHiddenOnlyWhenThereAreAny(
        int modified, int typeChanged, int leftOnly, int rightOnly, int hidden, string expected) =>
        Assert.That(new DiffSummary(modified, typeChanged, leftOnly, rightOnly, hidden).Describe(), Is.EqualTo(expected));

    [Test]
    public void Hidden_IsNotPartOfTheTotal()
    {
        var summary = new DiffSummary(0, 0, 0, 0, 3);

        Assert.Multiple(() =>
        {
            Assert.That(summary.Total, Is.Zero);
            Assert.That(summary.IsIdentical, Is.True);
        });
    }
}
