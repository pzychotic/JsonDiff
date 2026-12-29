using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using JsonDiff.Core.Models;
using JsonDiff.Core.Services;

namespace JsonDiff.Cli;

/// <param name="TargetPath">The JSON file to patch.</param>
/// <param name="PatchPath">The patch file, or <see cref="ApplyRequest.Stdin"/>.</param>
/// <param name="OutputPath">The file to write the result to; null for standard output.</param>
/// <param name="Check">Only check that the patch applies; write nothing.</param>
/// <param name="Merge">The patch is an RFC 7396 JSON Merge Patch, not an RFC 6902 JSON Patch.</param>
public sealed record ApplyRequest(string TargetPath, string PatchPath, string? OutputPath = null, bool Check = false,
    bool Merge = false)
{
    /// <summary>The patch path that reads the patch from standard input.</summary>
    public const string Stdin = "-";
}

/// <summary>
/// Applies an RFC 6902 JSON Patch to a file, all or nothing; see <see cref="JsonPatchApplier"/>. Exit code 0 when it
/// applies, 1 when it does not (a failed test, a missing path), 2 for an error, a malformed patch included. With
/// <see cref="ApplyRequest.Merge"/> an RFC 7396 JSON Merge Patch, which always applies, so there is no exit code 1; see
/// <see cref="JsonMergePatchApplier"/>.
/// </summary>
public static class ApplyCommand
{
    public static int Run(ApplyRequest request, TextReader input, TextWriter output, TextWriter error)
    {
        try
        {
            var target = TargetFile.Read(request.TargetPath);
            var patched = request.Merge
                ? JsonMergePatchApplier.Apply(target.Root, ReadPatch(request.PatchPath, input, CheckMergePatch))
                : JsonPatchApplier.Apply(target.Root, ReadPatch(request.PatchPath, input, ParseJsonPatch));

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

    /// <summary>The patch document, read by <paramref name="parse"/>, whose errors name the patch file.</summary>
    private static T ReadPatch<T>(string path, TextReader input, Func<JsonNode?, T> parse)
    {
        var (name, text) = path == ApplyRequest.Stdin ? ("<stdin>", input.ReadToEnd()) : (path, File.ReadAllText(path));
        try
        {
            return parse(ParsedJson.Parse(text).Root);
        }
        catch (JsonException ex)
        {
            throw new JsonException($"{name}: {ex.Message}", ex);
        }
    }

    private static IReadOnlyList<JsonPatchOperation> ParseJsonPatch(JsonNode? patch) =>
        patch is JsonObject
            ? throw new JsonPatchFormatException(
                "A JSON Patch must be an array of operations; use --merge for an RFC 7396 JSON Merge Patch.")
            : JsonPatchApplier.Parse(patch);

    /// <summary>
    /// The patch itself, unless it is an RFC 6902 JSON Patch: as a merge patch, that would replace the whole target
    /// with its list of operations. Any other array is taken as RFC 7396 says.
    /// </summary>
    private static JsonNode? CheckMergePatch(JsonNode? patch) =>
        IsJsonPatch(patch)
            ? throw new JsonException("This is an RFC 6902 JSON Patch, not a JSON Merge Patch; apply it without --merge.")
            : patch;

    private static bool IsJsonPatch(JsonNode? patch)
    {
        if (patch is not JsonArray { Count: > 0 })
            return false;
        try
        {
            JsonPatchApplier.Parse(patch);
            return true;
        }
        catch (JsonPatchFormatException)
        {
            return false;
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
        if (OutputFile.IsSame(outputPath, Path) && Exact(document) == Exact(Root))
            return;

        var text = Format(document);
        OutputFile.Write(outputPath, Bom ? [.. Utf8Bom, .. Encoding.UTF8.GetBytes(text)] : Encoding.UTF8.GetBytes(text));
    }

    /// <summary><paramref name="document"/> as text in the style of this file; see <see cref="JsonTextStyle"/>.</summary>
    internal string Format(JsonNode? document) => JsonTextStyle.Of(Text).Format(document);

    /// <summary>The document as compact text: equal only for the same members, in the same order, with the same text.</summary>
    private static string Exact(JsonNode? document) => document?.ToJsonString() ?? "null";
}
