using System.Text.Json.Nodes;
using JsonDiff.Core.Models;
using JsonDiff.Core.Services;

namespace JsonDiff.Cli;

/// <param name="Compare">The files and rules; its number comparison is not used.</param>
/// <param name="Test">Precede every remove and replace with a test of the old value.</param>
public sealed record PatchRequest(CompareRequest Compare, bool Test = false);

/// <summary>
/// Prints an RFC 6902 JSON Patch that turns the left file into the right one; see <see cref="JsonPatchBuilder"/>.
/// Only the array key rules of the match rules apply: ignore rules and number comparison would leave differences out
/// of the patch.
/// </summary>
public static class PatchCommand
{
    public static int Run(PatchRequest request, IJsonFileLoader loader, TextWriter output, TextWriter error)
    {
        IReadOnlyList<JsonPatchOperation> patch;
        try
        {
            var (left, right, rules) = request.Compare.Load(loader);
            patch = JsonPatchBuilder.Build(left.Root, right.Root, rules.ArrayKeys, request.Test);
        }
        catch (Exception ex) when (CompareRequest.IsUserError(ex))
        {
            error.WriteLine(ex.Message);
            return ExitCodes.Error;
        }

        output.WriteLine(JsonOutput.Serialize(new JsonArray([.. patch.Select(op => op.ToJson())])));
        return patch.Count == 0 ? ExitCodes.Identical : ExitCodes.Different;
    }
}
