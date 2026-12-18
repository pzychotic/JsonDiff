using System.Text;
using System.Text.Json.Nodes;
using JsonDiff.Core.Models;
using JsonDiff.Core.Services;

namespace JsonDiff.Cli;

/// <param name="Compare">The files and rules; its number comparison is not used.</param>
/// <param name="Test">Precede every remove and replace with a test of the old value.</param>
/// <param name="OutputPath">The file to write the patch to; null for standard output.</param>
public sealed record PatchRequest(CompareRequest Compare, bool Test = false, string? OutputPath = null);

/// <summary>
/// Prints an RFC 6902 JSON Patch that turns the left file into the right one; see <see cref="JsonPatchBuilder"/>.
/// Only the array key rules of the match rules apply: ignore rules and number comparison would leave differences out
/// of the patch.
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
            var (left, right, rules) = request.Compare.Load(loader);
            var patch = JsonPatchBuilder.Build(left.Root, right.Root, rules.ArrayKeys, request.Test);
            var json = new JsonArray([.. patch.Select(op => op.ToJson())]);

            if (request.OutputPath is null)
                output.WriteLine(JsonOutput.Serialize(json));
            else
                OutputFile.Write(request.OutputPath, Encoding.UTF8.GetBytes(FileStyle.Format(json)));
            return patch.Count == 0 ? ExitCodes.Identical : ExitCodes.Different;
        }
        catch (Exception ex) when (CompareRequest.IsUserError(ex))
        {
            error.WriteLine(ex.Message);
            return ExitCodes.Error;
        }
    }
}
