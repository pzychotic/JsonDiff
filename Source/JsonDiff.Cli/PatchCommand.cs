using System.Text;
using System.Text.Json.Nodes;
using JsonDiff.Core.Models;
using JsonDiff.Core.Services;

namespace JsonDiff.Cli;

/// <param name="Compare">The files and rules; its number comparison is not used, nor its rules with <paramref name="Merge"/>.</param>
/// <param name="Test">Precede every remove and replace with a test of the old value; not with <paramref name="Merge"/>.</param>
/// <param name="OutputPath">The file to write the patch to; null for standard output.</param>
/// <param name="Merge">Write an RFC 7396 JSON Merge Patch, not an RFC 6902 JSON Patch.</param>
public sealed record PatchRequest(CompareRequest Compare, bool Test = false, string? OutputPath = null, bool Merge = false);

/// <summary>
/// Prints an RFC 6902 JSON Patch that turns the left file into the right one; see <see cref="JsonPatchBuilder"/>.
/// Only the array key rules of the match rules apply: ignore rules and number comparison would leave differences out
/// of the patch. With <see cref="PatchRequest.Merge"/> an RFC 7396 JSON Merge Patch, for which no match rules are
/// loaded; see <see cref="JsonMergePatchBuilder"/>.
/// </summary>
public static class PatchCommand
{
    /// <summary>
    /// How <see cref="PatchRequest.OutputPath"/> is written: indented by two spaces, "\n" line endings and a final
    /// newline, so the file is the same on every system; UTF-8 without a byte order mark, non-ASCII unescaped.
    /// </summary>
    private static readonly JsonTextStyle FileStyle = new("\n", TrailingNewLine: true, (' ', 2));

    public static int Run(PatchRequest request, IJsonFileLoader loader, TextWriter output, TextWriter error)
    {
        try
        {
            var (patch, identical) = request.Merge ? BuildMergePatch(request, loader) : BuildJsonPatch(request, loader);

            if (request.OutputPath is null)
                output.WriteLine(JsonOutput.Serialize(patch));
            else
                OutputFile.Write(request.OutputPath, Encoding.UTF8.GetBytes(FileStyle.Format(patch)));
            return identical ? ExitCodes.Identical : ExitCodes.Different;
        }
        catch (JsonMergePatchNullException ex)
        {
            error.WriteLine($"{request.Compare.RightPath}: a JSON Merge Patch cannot set a member to null:");
            foreach (var path in ex.Paths)
                error.WriteLine($"  {path}");
            error.WriteLine("Use patch without --merge for an RFC 6902 JSON Patch.");
            return ExitCodes.Error;
        }
        catch (Exception ex) when (CompareRequest.IsUserError(ex))
        {
            error.WriteLine(ex.Message);
            return ExitCodes.Error;
        }
    }

    private static (JsonNode? Patch, bool Identical) BuildJsonPatch(PatchRequest request, IJsonFileLoader loader)
    {
        var (left, right, rules) = request.Compare.Load(loader);
        var patch = JsonPatchBuilder.Build(left.Root, right.Root, rules.ArrayKeys, request.Test);
        return (new JsonArray([.. patch.Select(op => op.ToJson())]), patch.Count == 0);
    }

    private static (JsonNode? Patch, bool Identical) BuildMergePatch(PatchRequest request, IJsonFileLoader loader)
    {
        var (left, right, _) = (request.Compare with { Rules = null }).Load(loader);
        return (JsonMergePatchBuilder.Build(left.Root, right.Root), JsonMergePatchBuilder.AreIdentical(left.Root, right.Root));
    }
}
