using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace JsonDiff.Core.Models;

/// <summary>
/// The location of a value in one document, JSONPath style: <c>$</c> for the root, then a segment per step, e.g.
/// <c>$.items[id=42].tags[2]</c>. Immutable; <see cref="Append"/> shares the parent.
/// </summary>
public sealed class DiffPath
{
    public static readonly DiffPath Root = new(null, null);

    private readonly DiffPath? _parent;

    private DiffPath(DiffPath? parent, PathSegment? segment)
    {
        _parent = parent;
        Segment = segment;
    }

    /// <summary>The last step; null for <see cref="Root"/>.</summary>
    public PathSegment? Segment { get; }

    public DiffPath Append(PathSegment segment) => new(this, segment);

    /// <summary>The steps from the root, in order.</summary>
    public IReadOnlyList<PathSegment> Segments
    {
        get
        {
            var segments = new List<PathSegment>();
            for (var path = this; path.Segment is { } segment; path = path._parent!)
                segments.Add(segment);
            segments.Reverse();
            return segments;
        }
    }

    public override string ToString() => string.Concat(Segments.Select(s => s.ToString()).Prepend("$"));

    /// <summary>
    /// The display form of a value's location on both sides, one string per step starting with <c>$</c>: a step is
    /// shown once when both sides agree, and as <c>[2→3]</c> when an element sits at different indices.
    /// </summary>
    /// <remarks>Both paths must have the same depth and the same kind of step at each depth.</remarks>
    public static IReadOnlyList<string> Display(DiffPath left, DiffPath right)
    {
        var (l, r) = (left.Segments, right.Segments);
        if (l.Count != r.Count)
            throw new ArgumentException("The paths have different depths.", nameof(right));

        var steps = new List<string>(l.Count + 1) { "$" };
        for (var i = 0; i < l.Count; i++)
            steps.Add(PathSegment.Display(l[i], r[i]));
        return steps;
    }
}

/// <summary>One step of a <see cref="DiffPath"/>.</summary>
public abstract record PathSegment
{
    // Keep non-ASCII text readable instead of \uXXXX escapes.
    private static readonly JsonSerializerOptions TextOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>A step shown once when both sides agree, with both indices where they do not.</summary>
    internal static string Display(PathSegment left, PathSegment right) => (left, right) switch
    {
        (IndexSegment l, IndexSegment r) => $"[{Indices(l.Index, r.Index)}]",
        (KeySegment l, KeySegment r) =>
            l.KeyText() + (l.ShowsIndex || r.ShowsIndex ? $"[{Indices(l.Index, r.Index)}]" : ""),
        _ when left.ToString() == right.ToString() => left.ToString(),
        _ => $"{left}→{right}",
    };

    private static string Indices(int left, int right) => left == right ? $"{left}" : $"{left}→{right}";

    internal static string ValueText(JsonNode? value) => value?.ToJsonString(TextOptions) ?? "null";

    /// <summary>
    /// A property name as <c>.name</c> when it is identifier-like, otherwise as <c>['name']</c> with JSON escapes
    /// and <c>\'</c> for a single quote.
    /// </summary>
    internal static string PropertyText(string name)
    {
        if (IsIdentifier(name))
            return "." + name;

        var quoted = JsonValue.Create(name).ToJsonString(TextOptions);
        var builder = new StringBuilder("['");
        for (var i = 1; i < quoted.Length - 1; i++)
        {
            if (quoted[i] == '\\' && quoted[i + 1] == '"')
            {
                builder.Append('"');
                i++;
            }
            else if (quoted[i] == '\\')
            {
                builder.Append(quoted, i, 2);
                i++;
            }
            else if (quoted[i] == '\'')
            {
                builder.Append("\\'");
            }
            else
            {
                builder.Append(quoted[i]);
            }
        }
        return builder.Append("']").ToString();
    }

    private static bool IsIdentifier(string name) =>
        name.Length > 0 && (char.IsLetter(name[0]) || name[0] == '_') && name.All(c => char.IsLetterOrDigit(c) || c == '_');
}

/// <summary>A member of an object, e.g. <c>.version</c> or <c>['odd key']</c>.</summary>
public sealed record PropertySegment(string Name) : PathSegment
{
    public override string ToString() => PropertyText(Name);
}

/// <summary>An array element identified by its position, e.g. <c>[3]</c>.</summary>
public sealed record IndexSegment(int Index) : PathSegment
{
    public override string ToString() => $"[{Index}]";
}

/// <summary>
/// An array element identified by its key values under an array key rule, e.g. <c>[id=42]</c> or
/// <c>[type="a",id=42]</c>. <see cref="Index"/> is its position; it is shown, as <c>[id=42][5]</c>, only for a
/// duplicate key, whose element is not the first one with that key, or alone when no key path has a value.
/// </summary>
/// <param name="Key">The key paths of the rule that have a value in this element, in rule order.</param>
public sealed record KeySegment(IReadOnlyList<KeyPart> Key, int Index, bool IsDuplicate) : PathSegment
{
    public override string ToString() => KeyText() + (ShowsIndex ? $"[{Index}]" : "");

    internal bool ShowsIndex => IsDuplicate || Key.Count == 0;

    /// <summary>The key without the index; empty when no key path has a value.</summary>
    internal string KeyText() => Key.Count == 0
        ? ""
        : $"[{string.Join(",", Key.Select(part => $"{part.Path}={ValueText(part.Value)}"))}]";
}

/// <summary>One key path of an array key rule and its value in an element.</summary>
public sealed record KeyPart(string Path, JsonNode? Value);
