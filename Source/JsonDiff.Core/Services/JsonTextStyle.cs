using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using JsonDiff.Core.Models;

namespace JsonDiff.Core.Services;

/// <summary>
/// How a JSON text is laid out: its line endings, trailing newline and indentation, or all on one line. Used to write a
/// changed document so that it looks like the file it came from.
/// </summary>
/// <param name="NewLine">"\r\n" or "\n".</param>
/// <param name="Indent">The indentation character and size, 1 to 127 of them; null for a text on one line.</param>
public sealed record JsonTextStyle(string NewLine, bool TrailingNewLine, (char Character, int Size)? Indent)
{
    /// <summary>The style of <paramref name="text"/>; two spaces if it is on several lines but no line is indented.</summary>
    public static JsonTextStyle Of(string text)
    {
        var newLine = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var indent = text.TrimEnd().Contains('\n') ? Indentation(text) : ((char, int)?)null;
        return new JsonTextStyle(newLine, text.EndsWith('\n'), indent);
    }

    /// <summary>The style of the text <paramref name="document"/> was parsed from; two spaces if it has none.</summary>
    internal static JsonTextStyle Of(ParsedJson document) =>
        document.Text is { } text ? Of(text) : new JsonTextStyle("\n", false, (' ', 2));

    /// <summary>
    /// <paramref name="document"/> as text in this style, non-ASCII characters unescaped. Member names and number
    /// texts are kept as they are.
    /// </summary>
    public string Format(JsonNode? document)
    {
        var options = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        if (Indent is var (character, size))
        {
            options.WriteIndented = true;
            options.IndentCharacter = character;
            options.IndentSize = size;
            options.NewLine = NewLine;
        }

        var json = document?.ToJsonString(options) ?? "null";
        return TrailingNewLine ? json + NewLine : json;
    }

    /// <summary>The smallest indentation of a line in <paramref name="text"/>; two spaces if no line is indented.</summary>
    private static (char Character, int Size) Indentation(string text)
    {
        (char Character, int Size)? smallest = null;
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var size = line.Length - line.TrimStart(' ', '\t').Length;
            if (size == 0 || size == line.Length)
                continue;
            if (smallest is null || size < smallest.Value.Size)
                smallest = (line[0], Math.Min(size, 127));
        }
        return smallest ?? (' ', 2);
    }
}
