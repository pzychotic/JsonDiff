using JsonDiff.Core.Models;
using JsonDiff.Models;

namespace JsonDiff.Services;

/// <summary>Finds the source line an external editor should jump to for a row of a pane.</summary>
public static class EditorLines
{
    /// <summary>
    /// The source line for <paramref name="row"/> among the shown <paramref name="rows"/>: a line's own source line,
    /// or a fold's first hidden one. Rows without one (gaps, all-gap folds, unknown source) use the nearest row above
    /// that has one, a fold there giving its last hidden line. Null when there is none, or the row is not shown.
    /// </summary>
    public static int? Find(IReadOnlyList<object> rows, object? row)
    {
        // By reference: equal records (e.g. two gaps) may appear more than once.
        var index = -1;
        for (var i = 0; i < rows.Count; i++)
        {
            if (ReferenceEquals(rows[i], row))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
            return null;

        switch (rows[index])
        {
            case DiffLine { SourceLine: int line }:
                return line;
            case FoldLine { Source: { } span }:
                return span.First;
        }

        for (var i = index - 1; i >= 0; i--)
        {
            switch (rows[i])
            {
                case DiffLine { SourceLine: int line }:
                    return line;
                case FoldLine { Source: { } span }:
                    return span.Last;
            }
        }

        return null;
    }
}
