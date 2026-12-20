using System.Text.Json;
using System.Text.Json.Nodes;
using JsonDiff.Core.Models;
using JsonDiff.Core.Services;

namespace JsonDiff.Cli;

/// <param name="Context">Rows to show before and after each difference.</param>
/// <param name="Changes">Print one line per change instead of the hunks; not combined with <paramref name="Json"/>.</param>
public sealed record DiffRequest(CompareRequest Compare, int Context, bool Json, bool Changes = false);

/// <summary>
/// Diffs two files and prints the differing parts as hunks: as a unified diff, or as JSON with the aligned rows of
/// both sides and the changes in them. Text is that of the pretty-printed files, as the GUI shows them; every line
/// carries both its display line (in the pretty-printed file) and its source line (in the file as written), so a
/// difference can be found in either. Alternatively, prints just a description of each change.
/// </summary>
public static class DiffCommand
{
    public const int DefaultContext = 3;

    public static int Run(DiffRequest request, IJsonFileLoader loader, TextWriter output, TextWriter error)
    {
        DiffResult result;
        try
        {
            result = request.Compare.Diff(loader);
        }
        catch (Exception ex) when (CompareRequest.IsUserError(ex))
        {
            error.WriteLine(ex.Message);
            return ExitCodes.Error;
        }

        var hunks = DiffHunks.Build(result, request.Context);
        if (request.Changes)
            WriteChanges(output, result);
        else if (request.Json)
            WriteJson(output, request.Compare, result, hunks);
        else
            WriteUnified(output, request.Compare, result, hunks);

        return result.Summary.IsIdentical ? ExitCodes.Identical : ExitCodes.Different;
    }

    /// <summary>
    /// The unified diff format of <c>diff -u</c>, so any tool that reads patches can show it. A row whose sides have
    /// the same text is context; otherwise its left line is removed and its right line added, the removals of a run
    /// of such rows before its additions. An ignored row whose sides differ therefore shows as a change inside a
    /// hunk; only the JSON output marks it as ignored.
    /// </summary>
    private static void WriteUnified(
        TextWriter output, CompareRequest request, DiffResult result, IReadOnlyList<DiffHunk> hunks)
    {
        if (hunks.Count == 0)
            return;

        output.WriteLine($"--- {request.LeftPath}");
        output.WriteLine($"+++ {request.RightPath}");
        var removed = new List<string>();
        var added = new List<string>();
        foreach (var hunk in hunks)
        {
            output.WriteLine($"@@ -{hunk.LeftStart},{hunk.LeftCount} +{hunk.RightStart},{hunk.RightCount} @@" +
                             $"{SourceHeading(hunk)}{PathHeading(result, hunk)}");
            for (var row = hunk.StartRow; row <= hunk.EndRow; row++)
            {
                var (left, right) = (result.Left[row], result.Right[row]);
                if (left.DisplayLine is not null && right.DisplayLine is not null && left.Text == right.Text)
                {
                    Flush();
                    output.WriteLine($" {left.Text}");
                    continue;
                }
                if (left.DisplayLine is not null)
                    removed.Add(left.Text);
                if (right.DisplayLine is not null)
                    added.Add(right.Text);
            }
            Flush();
        }

        void Flush()
        {
            foreach (var line in removed)
                output.WriteLine($"-{line}");
            foreach (var line in added)
                output.WriteLine($"+{line}");
            removed.Clear();
            added.Clear();
        }
    }

    /// <summary>
    /// The section heading after a hunk's <c>@@ … @@</c>, where git puts the function name: the span of source lines
    /// each side's rows come from, e.g. <c> source -12..18 +15..21</c>. Patch tools ignore it. A side without source
    /// lines in the hunk shows as <c>-</c>; the heading is left out when neither side has any.
    /// </summary>
    private static string SourceHeading(DiffHunk hunk)
    {
        if (hunk.LeftSource is null && hunk.RightSource is null)
            return "";
        return $" source -{Span(hunk.LeftSource)} +{Span(hunk.RightSource)}";

        static string Span(LineSpan? span) => span is null ? "-" : $"{span.First}..{span.Last}";
    }

    /// <summary>
    /// The rest of the section heading: the location all of the hunk's changes lie in, e.g. <c> $.items[id=42]</c>;
    /// left out when that is just the root.
    /// </summary>
    private static string PathHeading(DiffResult result, DiffHunk hunk)
    {
        var path = DiffChange.CommonPath(DiffHunks.ChangesIn(result, hunk.StartRow, hunk.EndRow));
        return path == "$" ? "" : $" {path}";
    }

    /// <summary>
    /// One line per change, its description followed by the source line it starts at on each side, e.g.
    /// <c>$.z changed: 2.5 → 2.75  (source -15 +15)</c>; <c>-</c> for a side without the value, and no source part
    /// when neither side has a source line.
    /// </summary>
    private static void WriteChanges(TextWriter output, DiffResult result)
    {
        foreach (var change in result.Changes)
        {
            var (left, right) = (result.Left[change.StartRow].SourceLine, result.Right[change.StartRow].SourceLine);
            var source = left is null && right is null
                ? ""
                : $"  (source -{left?.ToString() ?? "-"} +{right?.ToString() ?? "-"})";
            output.WriteLine(change.Describe() + source);
        }
    }

    private static void WriteJson(
        TextWriter output, CompareRequest request, DiffResult result, IReadOnlyList<DiffHunk> hunks)
    {
        var summary = result.Summary;
        var diff = new JsonObject
        {
            ["left"] = request.LeftPath,
            ["right"] = request.RightPath,
            ["identical"] = summary.IsIdentical,
            ["summary"] = new JsonObject
            {
                ["modified"] = summary.Modified,
                ["typeChanged"] = summary.TypeChanged,
                ["leftOnly"] = summary.LeftOnly,
                ["rightOnly"] = summary.RightOnly,
                ["total"] = summary.Total,
                ["hidden"] = summary.Hidden,
            },
            ["hunks"] = new JsonArray([.. hunks.Select(hunk => new JsonObject
            {
                ["left"] = Side(hunk.LeftStart, hunk.LeftCount, hunk.LeftSource),
                ["right"] = Side(hunk.RightStart, hunk.RightCount, hunk.RightSource),
                ["rows"] = new JsonArray([.. Enumerable.Range(hunk.StartRow, hunk.EndRow - hunk.StartRow + 1)
                    .Select(row => new JsonObject
                    {
                        ["left"] = Line(result.Left[row]),
                        ["right"] = Line(result.Right[row]),
                    })]),
                ["changes"] = new JsonArray([.. DiffHunks.ChangesIn(result, hunk.StartRow, hunk.EndRow)
                    .Select(c => Change(c, hunk.StartRow))]),
            })]),
        };
        output.WriteLine(JsonOutput.Serialize(diff));
    }

    /// <summary>
    /// One side of a hunk: its display line range as in unified diff, and the lowest and highest source line of its
    /// rows (null when it has none).
    /// </summary>
    private static JsonObject Side(int start, int count, LineSpan? source) => new()
    {
        ["start"] = start,
        ["count"] = count,
        ["sourceFirst"] = source?.First,
        ["sourceLast"] = source?.Last,
    };

    /// <summary>
    /// A change of a hunk whose first row is <paramref name="hunkStart"/>: its location on each side, as display text
    /// and as steps (null for the side without it), its values (left out for the side without one), its description,
    /// and its rows as indices into the hunk's <c>rows</c>.
    /// </summary>
    private static JsonObject Change(DiffChange change, int hunkStart)
    {
        var json = new JsonObject
        {
            ["kind"] = ChangeKindName(change.Kind),
            ["path"] = change.Path,
            ["leftPath"] = change.LeftPath?.ToString(),
            ["rightPath"] = change.RightPath?.ToString(),
            ["segments"] = new JsonObject
            {
                ["left"] = Segments(change.LeftPath),
                ["right"] = Segments(change.RightPath),
            },
        };
        if (change.Kind != DiffChangeKind.RightOnly)
            json["left"] = Value(change.Left);
        if (change.Kind != DiffChangeKind.LeftOnly)
            json["right"] = Value(change.Right);
        json["message"] = change.Describe();
        json["rows"] = new JsonObject { ["first"] = change.StartRow - hunkStart, ["last"] = change.EndRow - hunkStart };
        return json;

        static JsonArray? Segments(DiffPath? path) =>
            path is null ? null : new JsonArray([.. path.Segments.Select(Segment)]);
    }

    private static JsonNode Segment(PathSegment segment) => segment switch
    {
        PropertySegment property => new JsonObject { ["property"] = property.Name },
        IndexSegment index => new JsonObject { ["index"] = index.Index },
        KeySegment key => new JsonObject
        {
            ["key"] = new JsonObject(key.Key.Select(part =>
                KeyValuePair.Create(part.Path, part.Value?.DeepClone()))),
            ["index"] = key.Index,
        },
        _ => throw new ArgumentOutOfRangeException(nameof(segment), segment, null),
    };

    /// <summary>A scalar as it is; an object or array only by its kind and size.</summary>
    private static JsonNode? Value(JsonNode? value) => value switch
    {
        JsonObject obj => new JsonObject { ["kind"] = "object", ["count"] = obj.Count },
        JsonArray array => new JsonObject { ["kind"] = "array", ["count"] = array.Count },
        _ => value?.DeepClone(),
    };

    private static string ChangeKindName(DiffChangeKind kind) => kind switch
    {
        DiffChangeKind.Modified => "modified",
        DiffChangeKind.TypeChanged => "typeChanged",
        DiffChangeKind.LeftOnly => "leftOnly",
        DiffChangeKind.RightOnly => "rightOnly",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>Null for a gap, which has no line.</summary>
    private static JsonObject? Line(DiffLine line) => line.DisplayLine is { } number
        ? new JsonObject
        {
            ["kind"] = KindName(line.Kind),
            ["displayLine"] = number,
            ["sourceLine"] = line.SourceLine,
            ["text"] = line.Text,
        }
        : null;

    private static string KindName(DiffLineKind kind) => kind switch
    {
        DiffLineKind.Unchanged => "unchanged",
        DiffLineKind.Unmatched => "unmatched",
        DiffLineKind.Modified => "modified",
        DiffLineKind.TypeChanged => "typeChanged",
        DiffLineKind.Ignored => "ignored",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
