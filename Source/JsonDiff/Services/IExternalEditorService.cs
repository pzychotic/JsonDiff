namespace JsonDiff.Services;

/// <summary>Opens files in an external text editor at a given line.</summary>
public interface IExternalEditorService
{
    /// <summary>The editor's name for menu items, e.g. "VS Code".</summary>
    string Name { get; }

    /// <summary>Opens <paramref name="path"/> in the editor, at the 1-based <paramref name="line"/> when one is given.</summary>
    /// <exception cref="System.ComponentModel.Win32Exception">The editor could not be started.</exception>
    void Open(string path, int? line);
}
