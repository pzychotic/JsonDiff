using System.Diagnostics;

namespace JsonDiff.Services;

/// <summary>
/// Opens files in Visual Studio Code through its <c>vscode://file/</c> URI handler, which the VS Code installer
/// registers; this works for user and system installs alike and needs no lookup of the executable.
/// </summary>
public sealed class VsCodeEditorService : IExternalEditorService
{
    public string Name => "VS Code";

    public void Open(string path, int? line) =>
        Process.Start(new ProcessStartInfo(BuildUri(path, line)) { UseShellExecute = true });

    /// <summary>
    /// The URI opening <paramref name="path"/> at <paramref name="line"/>, e.g. <c>vscode://file/D:/a%20b/c.json:42</c>.
    /// Each path segment is escaped, except the drive's colon.
    /// </summary>
    public static string BuildUri(string path, int? line)
    {
        var segments = path.Replace('\\', '/').Split('/');
        for (var i = 0; i < segments.Length; i++)
        {
            var isDrive = i == 0 && segments[i].Length == 2 && segments[i][1] == ':';
            if (!isDrive)
                segments[i] = Uri.EscapeDataString(segments[i]);
        }

        var uri = "vscode://file/" + string.Join('/', segments);
        return line is int n ? $"{uri}:{n}" : uri;
    }
}
