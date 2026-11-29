namespace JsonDiff.Core.Models;

/// <summary>Both panes' lines, always of equal length so row <c>i</c> of one lines up with row <c>i</c> of the other.</summary>
/// <param name="Changes">
/// Every counted difference in row order, one per count of <see cref="Summary"/>; empty when the result was built
/// without them.
/// </param>
public sealed record DiffResult(
    IReadOnlyList<DiffLine> Left, IReadOnlyList<DiffLine> Right, DiffSummary Summary,
    IReadOnlyList<DiffChange>? Changes = null)
{
    public IReadOnlyList<DiffChange> Changes { get; init; } = Changes ?? [];
}
