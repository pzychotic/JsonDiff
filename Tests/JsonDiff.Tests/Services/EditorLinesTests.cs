using JsonDiff.Core.Models;
using JsonDiff.Models;
using JsonDiff.Services;

namespace JsonDiff.Tests.Services;

[TestFixture]
public class EditorLinesTests
{
    private static DiffLine Line(int source) => new(DiffLineKind.Unchanged, "", source, source);

    private static DiffLine Gap() => new(DiffLineKind.Gap, "", null);

    [Test]
    public void Find_Line_ReturnsItsSourceLine()
    {
        object[] rows = [Line(1), Line(7), Line(3)];

        Assert.That(EditorLines.Find(rows, rows[1]), Is.EqualTo(7));
    }

    [Test]
    public void Find_Fold_ReturnsItsFirstHiddenLine()
    {
        object[] rows = [Line(1), new FoldLine(1, 5, Source: new LineSpan(2, 6)), Line(7)];

        Assert.That(EditorLines.Find(rows, rows[1]), Is.EqualTo(2));
    }

    [Test]
    public void Find_Gap_ReturnsTheNearestLineAbove()
    {
        object[] rows = [Line(1), Line(4), Gap(), Gap(), Line(5)];

        Assert.That(EditorLines.Find(rows, rows[3]), Is.EqualTo(4));
    }

    [Test]
    public void Find_EqualGaps_AreToldApartByReference()
    {
        // Both gaps are equal records; the second must not be found at the first one's position.
        object[] rows = [Gap(), Line(4), Gap()];

        Assert.That(EditorLines.Find(rows, rows[2]), Is.EqualTo(4));
    }

    [Test]
    public void Find_GapBelowAFold_ReturnsTheFoldsLastHiddenLine()
    {
        object[] rows = [Line(1), new FoldLine(1, 5, Source: new LineSpan(2, 6)), Gap()];

        Assert.That(EditorLines.Find(rows, rows[2]), Is.EqualTo(6));
    }

    [Test]
    public void Find_AllGapFold_ReturnsTheNearestLineAbove()
    {
        object[] rows = [Line(3), new FoldLine(1, 2)];

        Assert.That(EditorLines.Find(rows, rows[1]), Is.EqualTo(3));
    }

    [Test]
    public void Find_NothingAbove_ReturnsNull()
    {
        object[] rows = [Gap(), Gap(), Line(1)];

        Assert.That(EditorLines.Find(rows, rows[1]), Is.Null);
    }

    [Test]
    public void Find_RowNotShown_ReturnsNull()
    {
        object[] rows = [Line(1)];

        Assert.That(EditorLines.Find(rows, Line(1)), Is.Null);
    }
}
