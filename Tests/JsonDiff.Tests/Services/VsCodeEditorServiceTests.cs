using JsonDiff.Services;

namespace JsonDiff.Tests.Services;

[TestFixture]
public class VsCodeEditorServiceTests
{
    [Test]
    public void BuildUri_AppendsTheLine()
    {
        Assert.That(VsCodeEditorService.BuildUri(@"D:\data\a.json", 42), Is.EqualTo("vscode://file/D:/data/a.json:42"));
    }

    [Test]
    public void BuildUri_WithoutALine_HasNoSuffix()
    {
        Assert.That(VsCodeEditorService.BuildUri(@"D:\data\a.json", null), Is.EqualTo("vscode://file/D:/data/a.json"));
    }

    [Test]
    public void BuildUri_EscapesSegmentsButNotTheDrive()
    {
        Assert.That(VsCodeEditorService.BuildUri(@"C:\my files\#1 ä.json", 1),
            Is.EqualTo("vscode://file/C:/my%20files/%231%20%C3%A4.json:1"));
    }

    [Test]
    public void BuildUri_UncPath_KeepsItsLeadingSlashes()
    {
        Assert.That(VsCodeEditorService.BuildUri(@"\\server\share\a.json", 3),
            Is.EqualTo("vscode://file///server/share/a.json:3"));
    }
}
