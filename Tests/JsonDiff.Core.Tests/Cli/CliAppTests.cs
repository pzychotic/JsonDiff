using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using JsonDiff.Cli;
using JsonDiff.Core.Services;

namespace JsonDiff.Core.Tests.Cli;

public class CliAppTests
{
    private static string Sample(string name) => Path.Combine(TestContext.CurrentContext.TestDirectory, "Samples", name);

    private static (int ExitCode, string Output, string Error) Run(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exitCode = CliApp.Run(args, output, error);
        return (exitCode, output.ToString(), error.ToString());
    }

    [Test]
    public void Stats_DifferentFiles_PrintsCountsAndExitsWithOne()
    {
        var (exitCode, output, error) = Run("stats", Sample("items-left.json"), Sample("items-right.json"), "--no-rules");

        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Different));
            Assert.That(output, Does.Contain("Total").And.Contain("differences:"));
            Assert.That(error, Is.Empty);
        });
    }

    [Test]
    public void Stats_SameFile_ExitsWithZero()
    {
        var (exitCode, output, _) = Run("stats", Sample("items-left.json"), Sample("items-left.json"));

        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Identical));
            Assert.That(output, Does.Contain("No differences."));
        });
    }

    [Test]
    public void Stats_Json_WritesSummaryAsJson()
    {
        var (exitCode, output, _) = Run("stats", Sample("items-left.json"), Sample("items-right.json"), "--json");

        var stats = JsonNode.Parse(output)!.AsObject();
        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Different));
            Assert.That(stats["identical"]!.GetValue<bool>(), Is.False);
            Assert.That(stats["total"]!.GetValue<int>(),
                Is.EqualTo(stats["modified"]!.GetValue<int>() + stats["typeChanged"]!.GetValue<int>() +
                           stats["leftOnly"]!.GetValue<int>() + stats["rightOnly"]!.GetValue<int>()));
        });
    }

    [Test]
    public void Stats_CompareNumbers_UsesTolerance()
    {
        string[] files = ["stats", Sample("numbers-left.json"), Sample("numbers-right.json"), "--no-rules"];

        Assert.Multiple(() =>
        {
            Assert.That(Run(files).ExitCode, Is.EqualTo(ExitCodes.Different));
            Assert.That(Run([.. files, "-n", "-t", "1000"]).ExitCode, Is.EqualTo(ExitCodes.Identical));
        });
    }

    [Test]
    public void Diff_DifferentFiles_WritesUnifiedDiffAndExitsWithOne()
    {
        var (exitCode, output, error) = Run("diff", Sample("package-left.json"), Sample("package-right.json"), "--no-rules");
        var lines = output.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');

        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Different));
            Assert.That(error, Is.Empty);
            Assert.That(lines[0], Is.EqualTo($"--- {Sample("package-left.json")}"));
            Assert.That(lines[1], Is.EqualTo($"+++ {Sample("package-right.json")}"));
            Assert.That(lines[2], Does.StartWith("@@ -"));
            Assert.That(lines, Does.Contain("-  \"version\": \"1.0.0\"").And.Contain("+  \"version\": \"1.1.0\""));
        });
        AssertHunkCountsMatch(lines);
    }

    [TestCase("0")]
    [TestCase("1")]
    [TestCase("10")]
    public void Diff_HunkHeadersMatchTheirLines(string context)
    {
        var (_, output, _) = Run("diff", Sample("items-left.json"), Sample("items-right.json"), "-U", context);

        AssertHunkCountsMatch(output.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n'));
    }

    [Test]
    public void Diff_SameFile_WritesNothingAndExitsWithZero()
    {
        var (exitCode, output, error) = Run("diff", Sample("package-left.json"), Sample("package-left.json"));

        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Identical));
            Assert.That(output, Is.Empty);
            Assert.That(error, Is.Empty);
        });
    }

    [Test]
    public void Diff_Json_WritesHunksWithAlignedRows()
    {
        var (exitCode, output, _) = Run("diff", Sample("package-left.json"), Sample("package-right.json"), "--no-rules", "--json");

        var diff = JsonNode.Parse(output)!.AsObject();
        var hunks = diff["hunks"]!.AsArray();
        var rows = hunks.SelectMany(h => h!["rows"]!.AsArray()).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Different));
            Assert.That(diff["identical"]!.GetValue<bool>(), Is.False);
            Assert.That(diff["summary"]!["total"]!.GetValue<int>(), Is.GreaterThan(0));
            Assert.That(hunks, Is.Not.Empty);
            Assert.That(rows, Has.Some.Matches<JsonNode?>(r =>
                r!["left"]?["kind"]?.GetValue<string>() == "modified" &&
                r["left"]!["text"]!.GetValue<string>() == "  \"version\": \"1.0.0\"" &&
                r["right"]!["text"]!.GetValue<string>() == "  \"version\": \"1.1.0\""));
            // A row only on one side has null on the other.
            Assert.That(rows, Has.Some.Matches<JsonNode?>(r => r!["left"] is null && r["right"] is not null));
            foreach (var hunk in hunks)
            {
                var hunkRows = hunk!["rows"]!.AsArray();
                Assert.That(hunkRows.Count(r => r!["left"] is not null), Is.EqualTo(hunk["left"]!["count"]!.GetValue<int>()));
                Assert.That(hunkRows.Count(r => r!["right"] is not null), Is.EqualTo(hunk["right"]!["count"]!.GetValue<int>()));
            }
        });
    }

    [Test]
    public void Diff_Json_RowsAndHunksCarrySourceLines()
    {
        var (_, output, _) = Run("diff", Sample("package-left.json"), Sample("package-right.json"), "--no-rules", "--json");

        var hunks = JsonNode.Parse(output)!["hunks"]!.AsArray();
        // In package-left.json, "version" is on line 3; with sorted keys it is the last member displayed.
        var version = hunks.SelectMany(h => h!["rows"]!.AsArray())
            .Select(r => r!["left"])
            .Single(l => l?["text"]?.GetValue<string>() == "  \"version\": \"1.0.0\"")!;
        Assert.Multiple(() =>
        {
            Assert.That(version["sourceLine"]!.GetValue<int>(), Is.EqualTo(3));
            Assert.That(version["displayLine"]!.GetValue<int>(), Is.GreaterThan(3));
            Assert.That(version["line"], Is.Null);
            foreach (var hunk in hunks)
            {
                foreach (var side in new[] { "left", "right" })
                {
                    var lines = hunk!["rows"]!.AsArray()
                        .Select(r => r![side]?["sourceLine"]?.GetValue<int>()).OfType<int>().ToList();
                    Assert.That(hunk[side]!["sourceFirst"]?.GetValue<int>(), Is.EqualTo(lines.Count > 0 ? lines.Min() : null));
                    Assert.That(hunk[side]!["sourceLast"]?.GetValue<int>(), Is.EqualTo(lines.Count > 0 ? lines.Max() : null));
                }
            }
        });
    }

    [Test]
    public void Diff_Unified_HeadersNameTheSourceLines()
    {
        var (_, output, _) = Run("diff", Sample("package-left.json"), Sample("package-right.json"), "--no-rules");

        var headers = output.ReplaceLineEndings("\n").Split('\n').Where(l => l.StartsWith("@@")).ToList();
        Assert.That(headers,
            Is.Not.Empty.And.All.Match(@"^@@ -\d+,\d+ \+\d+,\d+ @@ source -(\d+\.\.\d+|-) \+(\d+\.\.\d+|-)( \$.+)?$"));
    }

    [Test]
    public void Diff_Unified_HeadersNameTheCommonPathOfTheirChanges()
    {
        var (_, output, _) = Run("diff", Sample("package-left.json"), Sample("package-right.json"), "--no-rules", "-U", "0");

        var headers = output.ReplaceLineEndings("\n").Split('\n').Where(l => l.StartsWith("@@")).ToList();
        Assert.Multiple(() =>
        {
            // "id" and "name" of the third item change together, so their hunk names the item.
            Assert.That(headers, Has.One.EndsWith(" $.items[2]"));
            Assert.That(headers, Has.One.EndsWith(" $.settings.theme"));
            // A hunk with changes in different top-level members has no common path beyond the root.
            Assert.That(headers, Has.None.EndsWith(" $"));
        });
    }

    [Test]
    public void Diff_Changes_PrintsOneLinePerChangeWithSourceLines()
    {
        var (exitCode, output, error) =
            Run("diff", Sample("package-left.json"), Sample("package-right.json"), "--no-rules", "--changes");
        var (_, stats, _) = Run("stats", Sample("package-left.json"), Sample("package-right.json"), "--no-rules", "--json");

        var lines = output.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Different));
            Assert.That(error, Is.Empty);
            Assert.That(lines, Has.Length.EqualTo(JsonNode.Parse(stats)!["total"]!.GetValue<int>()));
            Assert.That(lines, Does.Contain("$.version changed: \"1.0.0\" → \"1.1.0\"  (source -3 +2)"));
            Assert.That(lines, Does.Contain("$.license added: \"MIT\"  (source -- +18)"));
            Assert.That(lines, Does.Contain("$.legacy removed: \"remove me\"  (source -18 +-)"));
        });
    }

    [Test]
    public void Diff_Json_IsPlainAsciiThatParsesBackToTheText()
    {
        var (_, output, _) = Run("diff", Sample("package-left.json"), Sample("package-right.json"), "--no-rules", "--json");

        var messages = JsonNode.Parse(output)!["hunks"]!.AsArray()
            .SelectMany(h => h!["changes"]!.AsArray()).Select(c => c!["message"]!.GetValue<string>());
        Assert.Multiple(() =>
        {
            Assert.That(output.All(c => c < 0x7F), Is.True);
            Assert.That(output, Does.Contain("\\" + "u2192"));
            Assert.That(messages, Does.Contain("$.version changed: \"1.0.0\" → \"1.1.0\""));
        });
    }

    [Test]
    public void Diff_ChangesAndJson_IsAnError()
    {
        var (exitCode, output, error) =
            Run("diff", Sample("package-left.json"), Sample("package-right.json"), "--changes", "--json");

        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Error));
            Assert.That(output, Is.Empty);
            Assert.That(error, Does.Contain("--changes"));
        });
    }

    [Test]
    public void Diff_Json_HunksCarryTheirChanges()
    {
        var (_, output, _) = Run("diff", Sample("package-left.json"), Sample("package-right.json"), "--no-rules", "--json");

        var diff = JsonNode.Parse(output)!;
        var hunks = diff["hunks"]!.AsArray();
        var changes = hunks.SelectMany(h => h!["changes"]!.AsArray()).ToList();
        var version = changes.Single(c => c!["path"]!.GetValue<string>() == "$.version")!;
        var license = changes.Single(c => c!["path"]!.GetValue<string>() == "$.license")!;
        var timeout = changes.Single(c => c!["path"]!.GetValue<string>() == "$.timeout")!;
        Assert.Multiple(() =>
        {
            Assert.That(changes, Has.Count.EqualTo(diff["summary"]!["total"]!.GetValue<int>()));
            Assert.That(version["kind"]!.GetValue<string>(), Is.EqualTo("modified"));
            Assert.That(version["left"]!.GetValue<string>(), Is.EqualTo("1.0.0"));
            Assert.That(version["right"]!.GetValue<string>(), Is.EqualTo("1.1.0"));
            Assert.That(version["message"]!.GetValue<string>(), Is.EqualTo("$.version changed: \"1.0.0\" → \"1.1.0\""));
            Assert.That(version["segments"]!["left"]!.ToJsonString(), Is.EqualTo("""[{"property":"version"}]"""));
            Assert.That(license["kind"]!.GetValue<string>(), Is.EqualTo("rightOnly"));
            Assert.That(license.AsObject().ContainsKey("left"), Is.False);
            Assert.That(license["leftPath"], Is.Null);
            Assert.That(timeout["right"]!.ToJsonString(), Is.EqualTo("""{"kind":"object","count":2}"""));
            foreach (var hunk in hunks)
            {
                var rows = hunk!["rows"]!.AsArray();
                foreach (var change in hunk["changes"]!.AsArray())
                {
                    var (first, last) = (change!["rows"]!["first"]!.GetValue<int>(), change["rows"]!["last"]!.GetValue<int>());
                    Assert.That(first, Is.InRange(0, last));
                    Assert.That(last, Is.LessThan(rows.Count));
                    Assert.That(rows[first]!["left"]?["kind"]?.GetValue<string>() ?? rows[first]!["right"]!["kind"]!.GetValue<string>(),
                        Is.Not.EqualTo("unchanged"));
                }
            }
        });
    }

    [Test]
    public void Diff_Json_SameFile_HasNoHunks()
    {
        var (exitCode, output, _) = Run("diff", Sample("package-left.json"), Sample("package-left.json"), "--json");

        var diff = JsonNode.Parse(output)!.AsObject();
        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Identical));
            Assert.That(diff["identical"]!.GetValue<bool>(), Is.True);
            Assert.That(diff["hunks"]!.AsArray(), Is.Empty);
        });
    }

    [Test]
    public void Diff_NegativeContext_IsAnError()
    {
        var (exitCode, output, error) = Run("diff", Sample("package-left.json"), Sample("package-right.json"), "-U", "-1");

        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Error));
            Assert.That(output, Is.Empty);
            Assert.That(error, Does.Contain("--context"));
        });
    }

    /// <summary>Checks that each "@@ -a,b +c,d @@" header's counts match the lines of its hunk.</summary>
    private static void AssertHunkCountsMatch(string[] lines)
    {
        var headers = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            var match = System.Text.RegularExpressions.Regex.Match(lines[i], @"^@@ -\d+,(\d+) \+\d+,(\d+) @@( source .*)?$");
            if (!match.Success)
                continue;

            headers++;
            var body = lines.Skip(i + 1).TakeWhile(l => !l.StartsWith("@@")).ToList();
            Assert.Multiple(() =>
            {
                Assert.That(body.Count(l => l[0] is ' ' or '-'), Is.EqualTo(int.Parse(match.Groups[1].Value)), lines[i]);
                Assert.That(body.Count(l => l[0] is ' ' or '+'), Is.EqualTo(int.Parse(match.Groups[2].Value)), lines[i]);
            });
        }
        Assert.That(headers, Is.GreaterThan(0));
    }

    [TestCase("stats", "missing.json", "missing.json")]
    [TestCase("stats")]
    [TestCase("stats", "-t", "1,5", "a.json", "b.json")]
    [TestCase("diff", "missing.json", "missing.json")]
    [TestCase("bogus")]
    public void InvalidArguments_ExitWithTwo(params string[] args)
    {
        var (exitCode, output, error) = Run(args);

        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Error));
            Assert.That(output, Is.Empty);
            Assert.That(error, Is.Not.Empty);
        });
    }

    [Test]
    public void Stats_RulesAndNoRules_IsAnError()
    {
        var rules = Path.Combine(TestContext.CurrentContext.TestDirectory, "MatchRules.example.json");

        var (exitCode, _, error) = Run(
            "stats", Sample("items-left.json"), Sample("items-right.json"), "--rules", rules, "--no-rules");

        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Error));
            Assert.That(error, Does.Contain("--no-rules"));
        });
    }

    [Test]
    public void Stats_InvalidJson_ExitsWithTwoAndNamesTheFile()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{ not json");

            var (exitCode, _, error) = Run("stats", path, Sample("items-left.json"));

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Error));
                Assert.That(error, Does.Contain(path));
            });
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Writes each text to a temporary file, runs <paramref name="test"/> with their paths and deletes them.</summary>
    private static void WithFiles(string[] texts, Action<string[]> test)
    {
        string[] paths = [.. texts.Select(_ => Path.GetTempFileName())];
        try
        {
            for (var i = 0; i < texts.Length; i++)
                File.WriteAllText(paths[i], texts[i]);
            test(paths);
        }
        finally
        {
            foreach (var path in paths)
                File.Delete(path);
        }
    }

    private static JsonNode? ApplyPatch(JsonNode? document, string patch)
    {
        var result = JsonSerializer.Deserialize<Json.Patch.JsonPatch>(patch)!.Apply(document);
        Assert.That(result.IsSuccess, Is.True, result.Error);
        return result.Result;
    }

    [Test]
    public void Patch_DifferentFiles_WritesAPatchThatGivesTheRightFile()
    {
        var (exitCode, output, error) = Run("patch", Sample("package-left.json"), Sample("package-right.json"), "--no-rules");

        var patched = ApplyPatch(JsonNode.Parse(File.ReadAllText(Sample("package-left.json"))), output);
        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Different));
            Assert.That(error, Is.Empty);
            Assert.That(JsonNode.DeepEquals(patched, JsonNode.Parse(File.ReadAllText(Sample("package-right.json")))), Is.True);
        });
    }

    [Test]
    public void Patch_SameFile_WritesAnEmptyPatchAndExitsWithZero()
    {
        var (exitCode, output, _) = Run("patch", Sample("items-left.json"), Sample("items-left.json"));

        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Identical));
            Assert.That(output.Trim(), Is.EqualTo("[]"));
        });
    }

    [Test]
    public void Patch_Test_PrecedesReplaceWithATestOfTheOldValue()
    {
        WithFiles(["""{"a":1}""", """{"a":1.0}"""], files =>
        {
            var (exitCode, output, _) = Run("patch", files[0], files[1], "--no-rules", "--test");

            var ops = JsonNode.Parse(output)!.AsArray();
            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Different));
                Assert.That(ops.Select(op => op!["op"]!.GetValue<string>()), Is.EqualTo(["test", "replace"]));
                Assert.That(ops[0]!["value"]!.ToJsonString(), Is.EqualTo("1"));
                // The right file's number text, not just its value.
                Assert.That(ops[1]!["value"]!.ToJsonString(), Is.EqualTo("1.0"));
            });
        });
    }

    [Test]
    public void Stats_IgnoreRules_ReportHiddenDifferencesButStayIdentical()
    {
        const string rules = """{ "IgnoreKeys": ["v"] }""";
        WithFiles(["""{"a":1,"v":1}""", """{"a":1,"v":2}""", rules], files =>
        {
            var (exitCode, output, error) = Run("stats", files[0], files[1], "--rules", files[2]);
            var (_, json, _) = Run("stats", files[0], files[1], "--rules", files[2], "--json");

            var stats = JsonNode.Parse(json)!;
            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Identical), error);
                Assert.That(output, Does.Contain("Hidden by rules     1"));
                Assert.That(output, Does.Contain("No differences; 1 hidden by ignore rules."));
                Assert.That(stats["identical"]!.GetValue<bool>(), Is.True);
                Assert.That(stats["total"]!.GetValue<int>(), Is.Zero);
                Assert.That(stats["hidden"]!.GetValue<int>(), Is.EqualTo(1));
            });
        });
    }

    [Test]
    public void Diff_Json_SummaryReportsHiddenDifferences()
    {
        const string rules = """{ "IgnoreKeys": ["v"] }""";
        WithFiles(["""{"a":1,"v":1}""", """{"a":2,"v":2}""", rules], files =>
        {
            var (exitCode, output, error) = Run("diff", files[0], files[1], "--rules", files[2], "--json");

            var summary = JsonNode.Parse(output)!["summary"]!;
            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Different), error);
                Assert.That(summary["total"]!.GetValue<int>(), Is.EqualTo(1));
                Assert.That(summary["hidden"]!.GetValue<int>(), Is.EqualTo(1));
            });
        });
    }

    [Test]
    public void Patch_Rules_OnlyArrayKeysApply()
    {
        const string rules = """{ "ArrayKeys": [{ "Key": ["id"] }], "IgnoreKeys": ["v"] }""";
        WithFiles(["""[{"id":1,"v":1},{"id":2}]""", """[{"id":2},{"id":1,"v":2}]""", rules], files =>
        {
            var (exitCode, output, error) = Run("patch", files[0], files[1], "--rules", files[2]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Different), error);
                // The ignored member still changes; the keyed element moves instead of being rewritten.
                Assert.That(JsonNode.Parse(output)!.ToJsonString(), Is.EqualTo(
                    """[{"op":"replace","path":"/0/v","value":2},{"op":"move","from":"/0","path":"/1"}]"""));
            });
        });
    }

    [TestCase("--compare-numbers")]
    [TestCase("--tolerance", "1")]
    [TestCase("--context", "1")]
    [TestCase("--json")]
    public void Patch_OptionsOfOtherCommands_AreErrors(params string[] option)
    {
        var (exitCode, output, error) = Run(["patch", Sample("items-left.json"), Sample("items-right.json"), .. option]);

        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Error));
            Assert.That(output, Is.Empty);
            Assert.That(error, Is.Not.Empty);
        });
    }

    [Test]
    public void Patch_InvalidJson_ExitsWithTwoAndNamesTheFile()
    {
        WithFiles(["{ not json"], files =>
        {
            var (exitCode, output, error) = Run("patch", files[0], Sample("items-left.json"));

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Error));
                Assert.That(output, Is.Empty);
                Assert.That(error, Does.Contain(files[0]));
            });
        });
    }

    [Test]
    public void Patch_Output_WritesUtf8WithLfAndNoEscapes()
    {
        WithFiles(["""{"a":1}""", """{"a":"ö"}""", "old content"], files =>
        {
            var (exitCode, output, error) = Run("patch", files[0], files[1], "--no-rules", "-o", files[2]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Different), error);
                Assert.That(output, Is.Empty);
                Assert.That(File.ReadAllBytes(files[2]), Is.EqualTo(System.Text.Encoding.UTF8.GetBytes(
                    "[\n  {\n    \"op\": \"replace\",\n    \"path\": \"/a\",\n    \"value\": \"ö\"\n  }\n]\n")));
            });
        });
    }

    [Test]
    public void Patch_OutputSameFiles_WritesAnEmptyPatch()
    {
        WithFiles(["""{"a":1}""", "old patch"], files =>
        {
            var (exitCode, _, _) = Run("patch", files[0], files[0], "--no-rules", "-o", files[1]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Identical));
                Assert.That(File.ReadAllText(files[1]), Is.EqualTo("[]\n"));
            });
        });
    }

    [Test]
    public void Patch_OutputOnError_WritesNothing()
    {
        WithFiles(["{ not json", """{"a":1}""", "old patch"], files =>
        {
            var (exitCode, _, _) = Run("patch", files[0], files[1], "--no-rules", "-o", files[2]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Error));
                Assert.That(File.ReadAllText(files[2]), Is.EqualTo("old patch"));
                Assert.That(Directory.GetFiles(Path.GetDirectoryName(files[2])!, $".{Path.GetFileName(files[2])}.*"), Is.Empty);
            });
        });
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void Patch_OutputOntoAnInput_IsAnError(int input)
    {
        WithFiles(["""{"a":1}""", """{"a":2}""", "{}"], files =>
        {
            // In another case on Windows, where paths are case-insensitive.
            var outputPath = OperatingSystem.IsWindows() ? files[input].ToUpperInvariant() : files[input];
            var (exitCode, output, error) = Run("patch", files[0], files[1], "--rules", files[2], "-o", outputPath);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Error));
                Assert.That(output, Is.Empty);
                Assert.That(error, Does.Contain("--output cannot be one of the input files."));
                Assert.That(File.ReadAllText(files[0]), Is.EqualTo("""{"a":1}"""));
                Assert.That(File.ReadAllText(files[1]), Is.EqualTo("""{"a":2}"""));
                Assert.That(File.ReadAllText(files[2]), Is.EqualTo("{}"));
            });
        });
    }

    [Test]
    public void Patch_OutputInAMissingFolder_ExitsWithTwo()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "out.json");
        var (exitCode, output, error) = Run("patch", Sample("items-left.json"), Sample("items-right.json"), "-o", path);

        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Error));
            Assert.That(output, Is.Empty);
            Assert.That(error, Is.Not.Empty);
            Assert.That(File.Exists(path), Is.False);
        });
    }

    [Test]
    public void Patch_Merge_RoundTripsWithApply()
    {
        var merge = Run("patch", Sample("package-left.json"), Sample("package-right.json"), "--merge");
        WithFiles([merge.Output], files =>
        {
            var (exitCode, output, error) = Run("apply", Sample("package-left.json"), files[0], "--merge");

            Assert.Multiple(() =>
            {
                Assert.That(merge.ExitCode, Is.EqualTo(ExitCodes.Different), merge.Error);
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Applied), error);
                Assert.That(JsonNode.DeepEquals(JsonNode.Parse(output),
                    JsonNode.Parse(File.ReadAllText(Sample("package-right.json")))), Is.True);
            });
        });
    }

    [TestCase("""{"a":1}""", """{"a":1}""", "{}\n", ExitCodes.Identical)]
    [TestCase("[1]", "[1]", "[\n  1\n]\n", ExitCodes.Identical)]
    [TestCase("[1]", "{}", "{}\n", ExitCodes.Different)]
    [TestCase("1", "null", "null\n", ExitCodes.Different)]
    [TestCase("""{"a":1,"b":2}""", """{"a":"ö"}""", "{\n  \"a\": \"ö\",\n  \"b\": null\n}\n", ExitCodes.Different)]
    public void Patch_MergeOutput_WritesThePatchAndExitsByTheDifference(string left, string right, string expected, int expectedExitCode)
    {
        WithFiles([left, right, "old patch"], files =>
        {
            var (exitCode, output, error) = Run("patch", files[0], files[1], "--merge", "--no-rules", "-o", files[2]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(expectedExitCode), error);
                Assert.That(output, Is.Empty);
                Assert.That(File.ReadAllText(files[2]), Is.EqualTo(expected));
            });
        });
    }

    [Test]
    public void Patch_MergeWithNewNulls_NamesThemAndWritesNothing()
    {
        WithFiles(["""{"a":1}""", """{"a":null,"b":{"c/d":null}}""", "old patch"], files =>
        {
            var (exitCode, output, error) = Run("patch", files[0], files[1], "--merge", "-o", files[2]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Error));
                Assert.That(output, Is.Empty);
                Assert.That(error.ReplaceLineEndings("\n"), Is.EqualTo(
                    $"{files[1]}: a JSON Merge Patch cannot set a member to null:\n  /a\n  /b/c~1d\n" +
                    "Use patch without --merge for an RFC 6902 JSON Patch.\n"));
                Assert.That(File.ReadAllText(files[2]), Is.EqualTo("old patch"));
            });
        });
    }

    [Test]
    public void Patch_MergeWithTestOrRules_IsAnError()
    {
        WithFiles(["""{"a":1}""", """{"a":2}""", "{}"], files =>
        {
            var test = Run("patch", files[0], files[1], "--merge", "--test");
            var rules = Run("patch", files[0], files[1], "--merge", "--rules", files[2]);

            Assert.Multiple(() =>
            {
                Assert.That(test.ExitCode, Is.EqualTo(ExitCodes.Error));
                Assert.That(test.Output, Is.Empty);
                Assert.That(test.Error, Does.Contain("--test and --merge cannot be combined."));
                Assert.That(rules.ExitCode, Is.EqualTo(ExitCodes.Error));
                Assert.That(rules.Output, Is.Empty);
                Assert.That(rules.Error, Does.Contain("--rules and --merge cannot be combined."));
            });
        });
    }

    /// <summary>A broken default rules file fails <c>patch</c>, but not <c>patch --merge</c>, which does not use it.</summary>
    [TestCase(false, ExitCodes.Error)]
    [TestCase(true, ExitCodes.Different)]
    public void Patch_BrokenRulesFile_MattersOnlyWithoutMerge(bool merge, int expected)
    {
        WithFiles(["""{"a":1}""", """{"a":2}""", "{ not json"], files =>
        {
            var compare = new CompareRequest(files[0], files[1], new MatchRulesFileLoader([files[2]]), false, 0);
            var error = new StringWriter();
            var exitCode = PatchCommand.Run(new PatchRequest(compare, Merge: merge), new JsonFileLoader(), new StringWriter(), error);

            Assert.That(exitCode, Is.EqualTo(expected), error.ToString());
        });
    }

    [Test]
    public void Patch_Help_ListsItsOptionsOnly()
    {
        var (exitCode, output, _) = Run("patch", "--help");

        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Identical));
            Assert.That(output, Does.Contain("--test").And.Contain("--merge").And.Contain("--rules <file>").And.Contain("--output <file>").And.Contain("RFC 6902"));
            Assert.That(output, Does.Not.Contain("--compare-numbers"));
        });
    }

    // --- apply ---------------------------------------------------------------

    private static (int ExitCode, string Output, string Error) RunWithInput(string input, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exitCode = CliApp.Run(args, output, error, new StringReader(input));
        return (exitCode, output.ToString(), error.ToString());
    }

    [Test]
    public void Apply_PatchFromPatchCommand_GivesTheRightFile()
    {
        var patch = Run("patch", Sample("package-left.json"), Sample("package-right.json"), "--no-rules", "--test").Output;
        WithFiles([patch], files =>
        {
            var (exitCode, output, error) = Run("apply", Sample("package-left.json"), files[0]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Applied), error);
                Assert.That(error, Is.Empty);
                Assert.That(JsonNode.DeepEquals(JsonNode.Parse(output),
                    JsonNode.Parse(File.ReadAllText(Sample("package-right.json")))), Is.True);
            });
        });
    }

    [Test]
    public void Apply_PatchFromStdin_GivesThePatchedDocument()
    {
        WithFiles(["""{"a":1}"""], files =>
        {
            var (exitCode, output, _) = RunWithInput("""[{"op":"add","path":"/b","value":2}]""", "apply", files[0], "-");

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Applied));
                Assert.That(JsonNode.Parse(output)!.ToJsonString(), Is.EqualTo("""{"a":1,"b":2}"""));
            });
        });
    }

    [Test]
    public void Apply_Stdout_EscapesNonAsciiAndKeepsMemberNames()
    {
        WithFiles(["""{"FooBar":"x"}""", """[{"op":"replace","path":"/FooBar","value":"Größe"}]"""], files =>
        {
            var (_, output, _) = Run("apply", files[0], files[1]);

            Assert.That(output, Does.Contain("\"FooBar\": \"Gr\\u00f6\\u00dfe\""));
        });
    }

    [Test]
    public void Apply_FailedTest_ExitsWithOneAndNamesTheOperation()
    {
        WithFiles(["""{"version":"1.0.1"}""", """[{"op":"test","path":"/version","value":"1.0.0"},{"op":"remove","path":"/version"}]"""], files =>
        {
            var (exitCode, output, error) = Run("apply", files[0], files[1]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.NotApplied));
                Assert.That(output, Is.Empty);
                Assert.That(error.Trim(), Is.EqualTo(
                    $"{files[0]}: patch[0] (test /version): expected \"1.0.0\", found \"1.0.1\""));
            });
        });
    }

    [Test]
    public void Apply_MissingPath_ExitsWithOne()
    {
        WithFiles(["""{"a":1}""", """[{"op":"remove","path":"/b"}]"""], files =>
        {
            var (exitCode, output, error) = Run("apply", files[0], files[1]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.NotApplied));
                Assert.That(output, Is.Empty);
                Assert.That(error, Does.Contain("/b does not exist"));
            });
        });
    }

    [TestCase("""{"op":"remove","path":"/a"}""", "must be an array of operations; use --merge")]
    [TestCase("1", "must be an array of operations.")]
    [TestCase("""[{"op":"delete","path":"/a"}]""", "patch[0]: unknown op \"delete\"")]
    [TestCase("""[{"op":"remove","path":"a"}]""", "is not a JSON Pointer")]
    [TestCase("[ not json", "")]
    public void Apply_MalformedPatch_ExitsWithTwoAndNamesTheFile(string patch, string message)
    {
        WithFiles(["""{"a":1}""", patch], files =>
        {
            var (exitCode, output, error) = Run("apply", files[0], files[1]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Error));
                Assert.That(output, Is.Empty);
                Assert.That(error, Does.StartWith(files[1] + ": ").And.Contain(message));
            });
        });
    }

    [Test]
    public void Apply_PatchWithComments_IsReadLeniently()
    {
        WithFiles(["""{"a":1}""", "[\n  // bump\n  {\"op\":\"replace\",\"path\":\"/a\",\"value\":2},\n]"], files =>
        {
            Assert.That(Run("apply", files[0], files[1]).ExitCode, Is.EqualTo(ExitCodes.Applied));
        });
    }

    [Test]
    public void Apply_InvalidTarget_ExitsWithTwoAndNamesTheFile()
    {
        WithFiles(["{ not json", "[]"], files =>
        {
            var (exitCode, _, error) = Run("apply", files[0], files[1]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Error));
                Assert.That(error, Does.Contain(files[0]));
            });
        });
    }

    [Test]
    public void Apply_MissingPatchFile_ExitsWithTwo()
    {
        var (exitCode, output, error) = Run("apply", Sample("items-left.json"), "does-not-exist.json");

        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Error));
            Assert.That(output, Is.Empty);
            Assert.That(error, Does.Contain("does-not-exist.json"));
        });
    }

    [TestCase("""[{"op":"test","path":"/a","value":1.0}]""", ExitCodes.Applied)]
    [TestCase("""[{"op":"test","path":"/a","value":2}]""", ExitCodes.NotApplied)]
    public void Apply_Check_PrintsNothing(string patch, int expected)
    {
        WithFiles(["""{"a":1}""", patch], files =>
        {
            var (exitCode, output, _) = Run("apply", files[0], files[1], "--check");

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(expected));
                Assert.That(output, Is.Empty);
            });
        });
    }

    [Test]
    public void Apply_CheckWithOutput_IsAnError()
    {
        WithFiles(["""{"a":1}""", "[]"], files =>
        {
            var (exitCode, _, error) = Run("apply", files[0], files[1], "--check", "-o", files[0]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Error));
                Assert.That(error, Does.Contain("--output and --check cannot be combined."));
            });
        });
    }

    private const string ReplaceA = """[{"op":"replace","path":"/a","value":"ö"},{"op":"add","path":"/c","value":[1]}]""";

    [TestCase("{\r\n    \"a\": 1,\r\n    \"b\": {\r\n        \"x\": true\r\n    }\r\n}\r\n",
              "{\r\n    \"a\": \"ö\",\r\n    \"b\": {\r\n        \"x\": true\r\n    },\r\n    \"c\": [\r\n        1\r\n    ]\r\n}\r\n")]
    [TestCase("{\n\t\"a\": 1,\n\t\"b\": {}\n}", "{\n\t\"a\": \"ö\",\n\t\"b\": {},\n\t\"c\": [\n\t\t1\n\t]\n}")]
    [TestCase("{\"a\":1,\"b\":{}}\n", "{\"a\":\"ö\",\"b\":{},\"c\":[1]}\n")]
    [TestCase("{\n\"a\": 1,\n\"b\": {}\n}\n", "{\n  \"a\": \"ö\",\n  \"b\": {},\n  \"c\": [\n    1\n  ]\n}\n")]
    public void Apply_Output_WritesInTheTargetsStyle(string target, string expected)
    {
        WithFiles([target, ReplaceA], files =>
        {
            var (exitCode, output, error) = Run("apply", files[0], files[1], "-o", files[0]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Applied), error);
                Assert.That(output, Is.Empty);
                Assert.That(File.ReadAllText(files[0]), Is.EqualTo(expected));
            });
        });
    }

    [Test]
    public void Apply_Output_KeepsTheBom()
    {
        WithFiles(["{}", """[{"op":"add","path":"/a","value":"ö"}]"""], files =>
        {
            File.WriteAllText(files[0], "{}", new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            Run("apply", files[0], files[1], "-o", files[0]);

            Assert.That(File.ReadAllBytes(files[0]),
                Is.EqualTo((byte[])[0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes("""{"a":"ö"}""")]));
        });
    }

    [Test]
    public void Apply_OutputOnFailure_WritesNothing()
    {
        const string target = "{ \"a\": 1 }";
        WithFiles([target, """[{"op":"replace","path":"/a","value":2},{"op":"remove","path":"/x"}]"""], files =>
        {
            var (exitCode, _, _) = Run("apply", files[0], files[1], "-o", files[0]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.NotApplied));
                Assert.That(File.ReadAllText(files[0]), Is.EqualTo(target));
                Assert.That(Directory.GetFiles(Path.GetDirectoryName(files[0])!, $".{Path.GetFileName(files[0])}.*"), Is.Empty);
            });
        });
    }

    [Test]
    public void Apply_OutputToTheTarget_UnchangedDocument_LeavesTheFileUntouched()
    {
        const string target = "{\n  // keep me\n  \"a\": 1,\n}\n";
        WithFiles([target, """[{"op":"test","path":"/a","value":1},{"op":"move","from":"/a","path":"/a"}]"""], files =>
        {
            var (exitCode, _, _) = Run("apply", files[0], files[1], "-o", files[0]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Applied));
                Assert.That(File.ReadAllText(files[0]), Is.EqualTo(target));
            });
        });
    }

    [Test]
    public void Apply_OutputToTheTarget_NumberTextChange_IsWritten()
    {
        WithFiles(["""{"a":1}""", """[{"op":"replace","path":"/a","value":1.0}]"""], files =>
        {
            Run("apply", files[0], files[1], "-o", files[0]);

            Assert.That(File.ReadAllText(files[0]), Is.EqualTo("""{"a":1.0}"""));
        });
    }

    [Test]
    public void Apply_OutputToAnotherFile_OverwritesItInTheTargetsStyle()
    {
        WithFiles(["{\n    \"a\": 1\n}\n", "[]", "old content"], files =>
        {
            var (exitCode, _, _) = Run("apply", files[0], files[1], "-o", files[2]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Applied));
                Assert.That(File.ReadAllText(files[2]), Is.EqualTo("{\n    \"a\": 1\n}\n"));
            });
        });
    }

    [Test]
    public void Apply_Merge_GivesThePatchedDocument()
    {
        WithFiles(["""{"a":1,"b":{"c":2,"d":3}}""", """{"b":{"c":null,"e":4}}"""], files =>
        {
            var (exitCode, output, error) = Run("apply", files[0], files[1], "--merge");

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Applied), error);
                Assert.That(JsonNode.Parse(output)!.ToJsonString(), Is.EqualTo("""{"a":1,"b":{"d":3,"e":4}}"""));
            });
        });
    }

    [Test]
    public void Apply_MergeFromStdin_GivesThePatchedDocument()
    {
        WithFiles(["""{"a":1}"""], files =>
        {
            var (exitCode, output, _) = RunWithInput("""{"b":2}""", "apply", files[0], "-", "--merge");

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Applied));
                Assert.That(JsonNode.Parse(output)!.ToJsonString(), Is.EqualTo("""{"a":1,"b":2}"""));
            });
        });
    }

    [TestCase("""{"b":2}""", ExitCodes.Applied)]
    [TestCase("not json", ExitCodes.Error)]
    [TestCase("""[{"op":"remove","path":"/a"}]""", ExitCodes.Error)]
    public void Apply_MergeCheck_PrintsNothing(string patch, int expected)
    {
        WithFiles(["""{"a":1}""", patch], files =>
        {
            var (exitCode, output, _) = Run("apply", files[0], files[1], "--merge", "--check");

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(expected));
                Assert.That(output, Is.Empty);
            });
        });
    }

    [Test]
    public void Apply_MergeOutput_WritesInTheTargetsStyle()
    {
        WithFiles(["{\r\n    \"a\": 1,\r\n    \"b\": 2\r\n}\r\n", """{"a":"ö","b":null}"""], files =>
        {
            var (exitCode, output, error) = Run("apply", files[0], files[1], "--merge", "-o", files[0]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Applied), error);
                Assert.That(output, Is.Empty);
                Assert.That(File.ReadAllText(files[0]), Is.EqualTo("{\r\n    \"a\": \"ö\"\r\n}\r\n"));
            });
        });
    }

    [Test]
    public void Apply_MergeOutputToTheTarget_UnchangedDocument_LeavesTheFileUntouched()
    {
        const string target = "{\n  // keep me\n  \"a\": 1,\n}\n";
        WithFiles([target, """{"a":1,"x":null}"""], files =>
        {
            var (exitCode, _, _) = Run("apply", files[0], files[1], "--merge", "-o", files[0]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Applied));
                Assert.That(File.ReadAllText(files[0]), Is.EqualTo(target));
            });
        });
    }

    [Test]
    public void Apply_MergeWithAJsonPatch_IsAnErrorAndWritesNothing()
    {
        const string target = """{"a":1}""";
        WithFiles([target, """[{"op":"remove","path":"/a"}]"""], files =>
        {
            var (exitCode, _, error) = Run("apply", files[0], files[1], "--merge", "-o", files[0]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Error));
                Assert.That(error, Does.StartWith(files[1] + ": ").And.Contain("without --merge"));
                Assert.That(File.ReadAllText(files[0]), Is.EqualTo(target));
            });
        });
    }

    [TestCase("[]")]
    [TestCase("[1,2]")]
    [TestCase("""[{"op":"delete","path":"/a"}]""")]
    [TestCase("null")]
    public void Apply_MergeWithAnyOtherValue_ReplacesTheDocument(string patch)
    {
        WithFiles(["""{"a":1}""", patch, ""], files =>
        {
            var (exitCode, _, error) = Run("apply", files[0], files[1], "--merge", "-o", files[2]);

            Assert.Multiple(() =>
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Applied), error);
                Assert.That(File.ReadAllText(files[2]), Is.EqualTo(patch));
            });
        });
    }

    [Test]
    public void Apply_Help_ListsItsOptionsAndExitCodes()
    {
        var (exitCode, output, _) = Run("apply", "--help");

        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Identical));
            Assert.That(output, Does.Contain("--output").And.Contain("--check").And.Contain("--merge").And.Contain("1 does not apply"));
            Assert.That(output, Does.Not.Contain("--rules"));
        });
    }

    [Test]
    public void Help_ExitsWithZero()
    {
        var (exitCode, output, _) = Run("stats", "--help");

        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Identical));
            Assert.That(output, Does.Contain("--compare-numbers"));
        });
    }

    [Test]
    public void RootHelp_PointsToTheCommandsHelp()
    {
        var (exitCode, output, _) = Run("--help");

        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(ExitCodes.Identical));
            Assert.That(output, Does.Contain("jsondiff-cli <command> --help"));
        });
    }

    [Test]
    public void CommandHelp_DoesNotRepeatThePointer()
    {
        var (_, output, _) = Run("diff", "--help");

        Assert.That(output, Does.Not.Contain("<command> --help"));
    }

    [Test]
    [SetCulture("de-DE")]
    public void Help_ShowsDefaultsInvariantAndOptionValueNames()
    {
        var (_, output, _) = Run("diff", "--help");

        Assert.Multiple(() =>
        {
            Assert.That(output, Does.Contain("[default: 0.0005]"));
            Assert.That(output, Does.Contain("[default: 3]"));
            Assert.That(output, Does.Contain("--rules <file>"));
        });
    }

    [Test]
    [SetCulture("de-DE")]
    [SetUICulture("de-DE")]
    public void Run_RestoresTheThreadsCulture()
    {
        Run("stats", "--help");

        Assert.Multiple(() =>
        {
            Assert.That(CultureInfo.CurrentCulture.Name, Is.EqualTo("de-DE"));
            Assert.That(CultureInfo.CurrentUICulture.Name, Is.EqualTo("de-DE"));
        });
    }
}
