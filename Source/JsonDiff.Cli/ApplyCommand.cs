using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using JsonDiff.Core.Models;
using JsonDiff.Core.Services;

namespace JsonDiff.Cli;

/// <param name="TargetPath">The JSON file to patch.</param>
/// <param name="PatchPath">The RFC 6902 patch file, or <see cref="ApplyRequest.Stdin"/>.</param>
/// <param name="OutputPath">The file to write the result to; null for standard output.</param>
/// <param name="Check">Only check that the patch applies; write nothing.</param>
public sealed record ApplyRequest(string TargetPath, string PatchPath, string? OutputPath = null, bool Check = false)
{
    /// <summary>The patch path that reads the patch from standard input.</summary>
    public const string Stdin = "-";
}

/// <summary>
/// Applies an RFC 6902 JSON Patch to a file, all or nothing; see <see cref="JsonPatchApplier"/>. Exit code 0 when it
/// applies, 1 when it does not (a failed test, a missing path), 2 for an error, a malformed patch included.
/// </summary>
public static class ApplyCommand
{
    public static int Run(ApplyRequest request, TextReader input, TextWriter output, TextWriter error)
    {
        try
        {
            var target = TargetFile.Read(request.TargetPath);
            var patch = ReadPatch(request.PatchPath, input);
            var patched = JsonPatchApplier.Apply(target.Root, patch);

            if (request.Check)
                return ExitCodes.Applied;
            if (request.OutputPath is null)
                output.WriteLine(JsonOutput.Serialize(patched));
            else
                target.Write(patched, request.OutputPath);
            return ExitCodes.Applied;
        }
        catch (JsonPatchApplyException ex)
        {
            error.WriteLine($"{request.TargetPath}: {ex.Message}");
            return ExitCodes.NotApplied;
        }
        catch (Exception ex) when (CompareRequest.IsUserError(ex))
        {
            error.WriteLine(ex.Message);
            return ExitCodes.Error;
        }
    }

    private static IReadOnlyList<JsonPatchOperation> ReadPatch(string path, TextReader input)
    {
        var (name, text) = path == ApplyRequest.Stdin ? ("<stdin>", input.ReadToEnd()) : (path, File.ReadAllText(path));
        try
        {
            return JsonPatchApplier.Parse(ParsedJson.Parse(text).Root);
        }
        catch (JsonException ex)
        {
            throw new JsonException($"{name}: {ex.Message}", ex);
        }
    }
}

/// <summary>
/// The target file: its document, and how it is written, so that <see cref="Write"/> gives a file in the same style.
/// </summary>
/// <param name="Text">The file's text, without a byte order mark.</param>
/// <param name="Bom">The file starts with a UTF-8 byte order mark.</param>
internal sealed record TargetFile(string Path, string Text, bool Bom, JsonNode? Root)
{
    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    /// <exception cref="Exception">Any exception for which <see cref="CompareRequest.IsUserError"/> is true.</exception>
    public static TargetFile Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var bom = bytes.AsSpan().StartsWith(Utf8Bom);
        var text = bom ? Encoding.UTF8.GetString(bytes, Utf8Bom.Length, bytes.Length - Utf8Bom.Length) : File.ReadAllText(path);
        try
        {
            return new TargetFile(path, text, bom, ParsedJson.Parse(text).Root);
        }
        catch (JsonException ex)
        {
            throw new JsonException($"{path}: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Writes <paramref name="document"/> to <paramref name="outputPath"/> as UTF-8, non-ASCII characters unescaped,
    /// in the style of this file: its line endings, trailing newline, byte order mark and indentation, or on one line
    /// if this file is. Written to a temporary file that then replaces the output, so the output is either the old file
    /// or the whole new one. Nothing is written over this file itself if the document has not changed, which keeps
    /// its comments and formatting.
    /// </summary>
    public void Write(JsonNode? document, string outputPath)
    {
        if (IsSameFile(outputPath) && Exact(document) == Exact(Root))
            return;

        var text = Format(document);
        var bytes = Bom ? [.. Utf8Bom, .. Encoding.UTF8.GetBytes(text)] : Encoding.UTF8.GetBytes(text);
        var fullPath = System.IO.Path.GetFullPath(outputPath);
        var temp = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(fullPath)!,
            $".{System.IO.Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, fullPath, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    /// <summary><paramref name="document"/> as text in the style of this file.</summary>
    internal string Format(JsonNode? document)
    {
        var newLine = Text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var trailingNewLine = Text.EndsWith('\n');
        var options = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        if (Text.TrimEnd().Contains('\n'))
        {
            var (character, size) = Indentation();
            options.WriteIndented = true;
            options.IndentCharacter = character;
            options.IndentSize = size;
            options.NewLine = newLine;
        }

        var json = document?.ToJsonString(options) ?? "null";
        return trailingNewLine ? json + newLine : json;
    }

    /// <summary>
    /// The smallest indentation of a line in this file: tabs or spaces, 1 to 127 of them as JSON writers allow; two
    /// spaces if no line is indented.
    /// </summary>
    private (char Character, int Size) Indentation()
    {
        (char Character, int Size)? smallest = null;
        foreach (var line in Text.ReplaceLineEndings("\n").Split('\n'))
        {
            var size = line.Length - line.TrimStart(' ', '\t').Length;
            if (size == 0 || size == line.Length)
                continue;
            if (smallest is null || size < smallest.Value.Size)
                smallest = (line[0], Math.Min(size, 127));
        }
        return smallest ?? (' ', 2);
    }

    private bool IsSameFile(string outputPath) =>
        string.Equals(System.IO.Path.GetFullPath(outputPath), System.IO.Path.GetFullPath(Path),
            OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>The document as compact text: equal only for the same members, in the same order, with the same text.</summary>
    private static string Exact(JsonNode? document) => document?.ToJsonString() ?? "null";
}
