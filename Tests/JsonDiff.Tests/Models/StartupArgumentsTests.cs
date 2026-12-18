using JsonDiff.Models;

namespace JsonDiff.Tests.Models;

[TestFixture]
public class StartupArgumentsTests
{
    [Test]
    public void Parse_Paths_AreFiles()
    {
        var arguments = StartupArguments.Parse(["a.json", "b.json"]);

        Assert.That(arguments, Is.EqualTo(new StartupArguments(["a.json", "b.json"])).Using<StartupArguments>(Same));
    }

    [TestCase("a.json", "--patch", "p.json")]
    [TestCase("--patch", "p.json", "a.json")]
    [TestCase("a.json", "--PATCH", "p.json")]
    public void Parse_Patch_BeforeOrAfterThePath(params string[] args)
    {
        var arguments = StartupArguments.Parse(args);

        Assert.Multiple(() =>
        {
            Assert.That(arguments.Error, Is.Null);
            Assert.That(arguments.Files, Is.EqualTo(new[] { "a.json" }));
            Assert.That(arguments.PatchPath, Is.EqualTo("p.json"));
        });
    }

    [TestCase(new[] { "--patch", "p.json" }, "exactly one JSON file")]
    [TestCase(new[] { "a.json", "b.json", "--patch", "p.json" }, "exactly one JSON file")]
    [TestCase(new[] { "a.json", "--patch" }, "needs the path of a patch file")]
    [TestCase(new[] { "a.json", "--patch", "p.json", "--patch", "q.json" }, "more than once")]
    public void Parse_InvalidPatch_IsAnErrorWithTheUsage(string[] args, string reason)
    {
        var arguments = StartupArguments.Parse(args);

        Assert.Multiple(() =>
        {
            Assert.That(arguments.Error, Does.Contain(reason).And.Contain(StartupArguments.Usage));
            Assert.That(arguments.Files, Is.Empty);
            Assert.That(arguments.PatchPath, Is.Null);
        });
    }

    private static bool Same(StartupArguments a, StartupArguments b) =>
        a.Files.SequenceEqual(b.Files) && a.PatchPath == b.PatchPath && a.Error == b.Error;
}
