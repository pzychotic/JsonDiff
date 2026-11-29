using System.ComponentModel;
using JsonDiff.Services;

namespace JsonDiff.Tests.TestSupport;

/// <summary>Records the files and lines opened; <see cref="Error"/> makes opening fail like a missing editor.</summary>
internal sealed class FakeExternalEditorService : IExternalEditorService
{
    public string Name => "Fake Editor";

    public List<(string Path, int? Line)> Opened { get; } = [];

    public string? Error { get; set; }

    public void Open(string path, int? line)
    {
        if (Error is not null)
            throw new Win32Exception(Error);
        Opened.Add((path, line));
    }
}
