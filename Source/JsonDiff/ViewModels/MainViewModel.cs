using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using JsonDiff.Core.Models;
using JsonDiff.Core.Services;
using JsonDiff.Models;
using JsonDiff.Services;

namespace JsonDiff.ViewModels;

/// <summary>Root view model: owns both panes, loads files into them and recomputes the diff.</summary>
public partial class MainViewModel : ObservableObject
{
    private readonly IDialogService _dialogs;
    private readonly IJsonFileLoader _loader;
    private readonly IMatchRulesLoader _rulesLoader;
    private readonly IThemeService _themes;
    private MatchRules _matchRules = MatchRules.Empty;

    public MainViewModel(IDialogService dialogs, IJsonFileLoader loader, IMatchRulesLoader rulesLoader,
        IThemeService themes, IExternalEditorService editor)
    {
        _dialogs = dialogs;
        Left = new("Left", editor, dialogs);
        Right = new("Right", editor, dialogs);
        _loader = loader;
        _rulesLoader = rulesLoader;
        _themes = themes;
        SortKeys = true;
        Left.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(FilePaneViewModel.TopRow) or nameof(FilePaneViewModel.ViewportRows))
                NotifyNavigationChanged();
        };
        Refresh();
    }

    public FilePaneViewModel Left { get; }

    public FilePaneViewModel Right { get; }

    [ObservableProperty]
    public partial bool SortKeys { get; set; }

    [ObservableProperty]
    public partial bool CompareNumbers { get; set; }

    /// <summary>The number tolerance as typed; '.' and ',' are both accepted as the decimal separator.</summary>
    [ObservableProperty]
    public partial string ToleranceText { get; set; } = "0.0005";

    /// <summary>False while <see cref="ToleranceText"/> is not a number ≥ 0; the last valid tolerance stays in effect.</summary>
    [ObservableProperty]
    public partial bool IsToleranceValid { get; private set; } = true;

    private decimal _tolerance = 0.0005m;

    /// <summary>Hide the unchanged rows away from the differences behind fold rows.</summary>
    [ObservableProperty]
    public partial bool ShowChangesOnly { get; set; }

    /// <summary>The number of unchanged rows shown around each difference, as typed.</summary>
    [ObservableProperty]
    public partial string ContextLinesText { get; set; } = "2";

    /// <summary>False while <see cref="ContextLinesText"/> is not a whole number from 0 to 99.</summary>
    [ObservableProperty]
    public partial bool IsContextLinesValid { get; private set; } = true;

    /// <summary>The last valid <see cref="ContextLinesText"/>.</summary>
    public int ContextLines { get; private set; } = 2;

    private const int MaxContextLines = 99;

    /// <summary>Show the overview bar of both sides' differences next to the panes.</summary>
    [ObservableProperty]
    public partial bool ShowOverview { get; set; } = true;

    /// <summary>Number the rows by their line in the source file instead of their line in the pane.</summary>
    [ObservableProperty]
    public partial bool ShowSourceLines { get; set; }

    partial void OnShowSourceLinesChanged(bool value) => Left.ShowSourceLines = Right.ShowSourceLines = value;

    /// <summary>The color theme; applied as soon as it changes.</summary>
    [ObservableProperty]
    public partial AppTheme Theme { get; set; } = AppTheme.System;

    partial void OnThemeChanged(AppTheme value) => _themes.Apply(value);

    [RelayCommand]
    private void SetTheme(AppTheme theme) => Theme = theme;

    private DiffResult? _result;
    private IReadOnlyList<DiffBlock> _blocks = [];
    private FoldedView? _view;

    /// <summary>The first full-diff rows of the folds the user expanded; reset whenever the folds change.</summary>
    private readonly HashSet<int> _expanded = [];

    /// <summary>The current diff's counts, or null unless both sides are loaded.</summary>
    [ObservableProperty]
    public partial DiffSummary? Summary { get; private set; }

    [ObservableProperty]
    public partial string StatusText { get; private set; } = "";

    /// <summary>
    /// The first change of the difference last moved to with Next/Previous Difference, e.g.
    /// <c>$.version changed: "1.0" → "1.1" (+2 more)</c>; empty until then and after the diff is recomputed.
    /// </summary>
    [ObservableProperty]
    public partial string CurrentChangeText { get; private set; } = "";

    private bool HasAnyDocument => Left.HasDocument || Right.HasDocument;

    partial void OnSortKeysChanged(bool value) => Refresh();

    partial void OnCompareNumbersChanged(bool value) => Refresh();

    partial void OnToleranceTextChanged(string value)
    {
        IsToleranceValid = TryParseTolerance(value, out var tolerance);
        if (!IsToleranceValid || tolerance == _tolerance)
            return;

        _tolerance = tolerance;
        if (CompareNumbers)
            Refresh();
    }

    partial void OnShowChangesOnlyChanged(bool value) => ApplyView();

    partial void OnContextLinesTextChanged(string value)
    {
        IsContextLinesValid = int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var lines) &&
                              lines <= MaxContextLines;
        if (!IsContextLinesValid || lines == ContextLines)
            return;

        ContextLines = lines;
        _expanded.Clear();
        if (ShowChangesOnly)
            ApplyView();
        else
            NotifyNavigationChanged();
    }

    private static bool TryParseTolerance(string text, out decimal tolerance) =>
        decimal.TryParse(text.Replace(',', '.'),
            NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite | NumberStyles.AllowDecimalPoint |
            NumberStyles.AllowExponent,
            CultureInfo.InvariantCulture, out tolerance);

    /// <summary>(Re)reads the match rules; on error the previous rules stay in effect.</summary>
    public void LoadMatchRules()
    {
        TryLoadMatchRules();
        Refresh();
    }

    /// <summary>Loads up to two paths, e.g. from the command line: the first into the left pane, the second into the right.</summary>
    public void LoadFiles(IReadOnlyList<string> paths)
    {
        if (paths.Count > 0)
            Load(Left, paths[0]);
        if (paths.Count > 1)
            Load(Right, paths[1]);
        Refresh();
    }

    /// <summary>Loads what the command line names; an invalid command line is shown as an error.</summary>
    public void Start(StartupArguments arguments)
    {
        if (arguments.Error is { } error)
            _dialogs.ShowError(error);
        else if (arguments.PatchPath is { } patchPath)
            LoadPatch(arguments.Files[0], patchPath);
        else if (arguments.Files.Count > 0)
            LoadFiles(arguments.Files);
    }

    /// <summary>
    /// Loads <paramref name="leftPath"/> into the left pane and shows it with the patch at
    /// <paramref name="patchPath"/> applied in the right pane, e.g. from the command line.
    /// </summary>
    public void LoadPatch(string leftPath, string patchPath)
    {
        if (TryLoad(Left, leftPath))
        {
            _patchPath = patchPath;
            TryApplyPatch();
        }
        Refresh();
    }

    /// <summary>
    /// The patch the right pane shows applied to the left file, or null in a plain comparison. Kept when the patch does
    /// not apply, so that Reload or another left file tries it again.
    /// </summary>
    private string? _patchPath;

    /// <summary>The applied patch in short for the status bar, e.g. "patch.json: 7 operations (2 tests passed)." or "patch.json: merge patch."</summary>
    private string _patchStatus = "";

    [RelayCommand(CanExecute = nameof(CanApplyPatch))]
    private void ApplyPatch()
    {
        var path = _dialogs.OpenJsonFile("Open Patch File");
        if (path is null)
            return;

        _patchPath = path;
        TryApplyPatch();
        Refresh();
    }

    private bool CanApplyPatch() => Left.HasDocument;

    /// <summary>
    /// Reads the patch and shows it applied to the left document in the right pane; on an error the right pane stays
    /// empty and the error is shown. An array is an RFC 6902 JSON Patch, anything else an RFC 7396 JSON Merge Patch: a
    /// merge patch may be an array too, but only to replace the whole document. The status bar tells which it is.
    /// </summary>
    private void TryApplyPatch()
    {
        var patchPath = _patchPath!;
        Right.Clear();
        _patchStatus = "";
        try
        {
            var name = Path.GetFileName(patchPath);
            var root = _loader.Load(patchPath).Root;
            if (root is JsonArray)
            {
                var patch = JsonPatchApplier.Parse(root);
                Right.SetPatchResult(Left.FilePath!, patchPath, JsonPatchApplier.Apply(Left.Document!, patch));
                _patchStatus = DescribePatch(name, patch);
            }
            else
            {
                Right.SetPatchResult(Left.FilePath!, patchPath, JsonMergePatchApplier.Apply(Left.Document!, root));
                _patchStatus = $"{name}: merge patch.";
            }
        }
        catch (JsonPatchApplyException ex)
        {
            _dialogs.ShowError(
                $"The patch '{patchPath}' does not apply to '{Left.FilePath}':\n\n{ex.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _dialogs.ShowError($"Could not load the patch '{patchPath}':\n\n{ex.Message}");
        }
    }

    private static string DescribePatch(string name, IReadOnlyList<JsonPatchOperation> patch)
    {
        var tests = patch.Count(op => op.Op == JsonPatchOperationKind.Test);
        var operations = patch.Count == 1 ? "1 operation" : $"{patch.Count} operations";
        return tests switch
        {
            0 => $"{name}: {operations}.",
            1 => $"{name}: {operations} (1 test passed).",
            _ => $"{name}: {operations} ({tests} tests passed).",
        };
    }

    [RelayCommand]
    private void OpenLeft() => Open(Left);

    [RelayCommand]
    private void OpenRight() => Open(Right);

    [RelayCommand]
    private void Exit() => _dialogs.RequestShutdown();

    [RelayCommand]
    private void About() => _dialogs.ShowAbout();

    /// <summary>Dropping two files fills both panes; a single file goes into the pane it was dropped on.</summary>
    [RelayCommand]
    private void DropLeft(string[]? files) => Drop(Left, files);

    [RelayCommand]
    private void DropRight(string[]? files) => Drop(Right, files);

    [RelayCommand(CanExecute = nameof(HasAnyDocument))]
    private void Reload()
    {
        TryLoadMatchRules();
        if (Left.FilePath is { } leftPath)
            TryLoad(Left, leftPath);
        if (_patchPath is not null)
            TryApplyPatch();
        else if (Right.FilePath is { } rightPath)
            TryLoad(Right, rightPath);
        Refresh();
    }

    /// <summary>Opens the rules file in effect in an editor, creating the user's file from the example if needed.</summary>
    [RelayCommand]
    private void EditMatchRules()
    {
        try
        {
            _dialogs.OpenInEditor(_rulesLoader.GetOrCreateFile());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dialogs.ShowError($"Could not create the match rules file:\n\n{ex.Message}");
        }
    }

    /// <summary>Not for a patch result: the patch applies to the left file only.</summary>
    private bool CanSwap() => HasAnyDocument && _patchPath is null;

    [RelayCommand(CanExecute = nameof(CanSwap))]
    private void Swap()
    {
        var (leftPath, leftDocument) = (Left.FilePath, Left.Document);
        var (rightPath, rightDocument) = (Right.FilePath, Right.Document);
        Assign(Left, rightPath, rightDocument);
        Assign(Right, leftPath, leftDocument);
        Refresh();

        static void Assign(FilePaneViewModel pane, string? path, ParsedJson? document)
        {
            if (path is null)
                pane.Clear();
            else
                pane.SetDocument(path, document!);
        }
    }

    [RelayCommand]
    private void ExpandFold(FoldLine? fold)
    {
        if (fold is null)
            return;

        _expanded.Add(fold.Start);
        ApplyView();
    }

    /// <summary>Scrolls the next difference below the top context rows to just below them.</summary>
    [RelayCommand(CanExecute = nameof(CanGoToNextDifference))]
    private void NextDifference()
    {
        if (NextDifferenceRow() is { } row)
            GoToDifference(row);
    }

    [RelayCommand(CanExecute = nameof(CanGoToPreviousDifference))]
    private void PreviousDifference()
    {
        if (PreviousDifferenceRow() is { } row)
            GoToDifference(row);
    }

    /// <summary>Scrolls to the difference starting at shown row <paramref name="row"/> and describes it.</summary>
    private void GoToDifference(int row)
    {
        ScrollTo(Math.Max(0, row - ContextLines));
        if (_result is null || _view is not { } view)
            return;

        var block = _blocks.First(b => view.ToShownRow(b.Start) == row);
        var changes = DiffHunks.ChangesIn(_result, block.Start, block.End);
        CurrentChangeText = changes.Count switch
        {
            0 => "",
            1 => changes[0].Describe(),
            _ => $"{changes[0].Describe()} (+{changes.Count - 1} more)",
        };
    }

    // Once the view cannot scroll further, every difference left in that direction is already visible.
    private bool CanGoToNextDifference() =>
        NextDifferenceRow() is not null && Left.TopRow < Left.Lines.Count - Left.ViewportRows;

    private bool CanGoToPreviousDifference() => PreviousDifferenceRow() is not null && Left.TopRow > 0;

    /// <summary>The shown row a difference starts at, measured from the row below the top context rows.</summary>
    private int? NextDifferenceRow() =>
        DifferenceRows().Where(row => row > Left.TopRow + ContextLines).Cast<int?>().FirstOrDefault();

    private int? PreviousDifferenceRow() =>
        DifferenceRows().Where(row => row < Left.TopRow + ContextLines).Cast<int?>().LastOrDefault();

    private IEnumerable<int> DifferenceRows() =>
        _view is { } view ? _blocks.Select(block => view.ToShownRow(block.Start)) : [];

    private void ScrollTo(int row)
    {
        Left.TopRow = row;
        Right.TopRow = row;
    }

    private void NotifyNavigationChanged()
    {
        NextDifferenceCommand.NotifyCanExecuteChanged();
        PreviousDifferenceCommand.NotifyCanExecuteChanged();
    }

    private void Open(FilePaneViewModel pane)
    {
        var path = _dialogs.OpenJsonFile($"Open {pane.Side} File");
        if (path is null)
            return;

        Load(pane, path);
        Refresh();
    }

    private void Drop(FilePaneViewModel pane, string[]? files)
    {
        if (files is null || files.Length == 0)
            return;

        if (files.Length >= 2)
        {
            LoadFiles(files);
            return;
        }

        Load(pane, files[0]);
        Refresh();
    }

    /// <summary>
    /// Loads a file the user chose into <paramref name="pane"/>: into the right pane it ends a patch review; into the
    /// left pane it gets the patch, if any, applied again.
    /// </summary>
    private void Load(FilePaneViewModel pane, string path)
    {
        if (!TryLoad(pane, path))
            return;

        if (pane == Right)
            _patchPath = null;
        else if (_patchPath is not null)
            TryApplyPatch();
    }

    private bool TryLoad(FilePaneViewModel pane, string path)
    {
        try
        {
            pane.SetDocument(path, _loader.Load(path));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _dialogs.ShowError($"Could not load '{path}':\n\n{ex.Message}");
            return false;
        }
    }

    private void TryLoadMatchRules()
    {
        try
        {
            _matchRules = _rulesLoader.Load();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _dialogs.ShowError($"Could not load the match rules:\n\n{ex.Message}");
        }
    }

    private void Refresh()
    {
        var options = new JsonDiffOptions(SortKeys)
        {
            ArrayKeyRules = _matchRules.ArrayKeys,
            IgnoreRules = _matchRules.IgnoreKeys,
            IgnoreElementRules = _matchRules.IgnoreElements,
            CompareNumbers = CompareNumbers,
            NumberTolerance = _tolerance,
        };

        CurrentChangeText = "";
        if (Left.HasDocument && Right.HasDocument)
        {
            _result = JsonDiffer.Diff(Left.Document!, Right.Document!, options);
            _blocks = DiffFolding.FindBlocks(_result);
            Summary = _result.Summary;
            StatusText = Right.IsPatchResult
                ? $"{_result.Summary.Describe().TrimEnd('.')} · {_patchStatus}"
                : _result.Summary.Describe();
        }
        else
        {
            _result = null;
            _blocks = [];
            Left.Lines = Left.HasDocument ? [.. JsonDiffer.Format(Left.Document!, options)] : [];
            Right.Lines = Right.HasDocument ? [.. JsonDiffer.Format(Right.Document!, options)] : [];
            Summary = null;
            StatusText = _patchPath is not null && Left.HasDocument
                ? $"The patch {Path.GetFileName(_patchPath)} could not be applied; fix it and reload (F5)."
                : HasAnyDocument
                    ? "Open or drop a second JSON file to compare."
                    : "Open or drop two JSON files to compare.";
        }

        _expanded.Clear();
        ResetSearch();
        ApplyView();
        RunSearch(jump: false);
        ReloadCommand.NotifyCanExecuteChanged();
        SwapCommand.NotifyCanExecuteChanged();
        ApplyPatchCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Shows the current diff in full or folded, keeping the row at the top in view.</summary>
    private void ApplyView()
    {
        var topFullRow = _view is { } old && Left.TopRow < old.FullRows.Count ? old.FullRows[Left.TopRow] : Left.TopRow;
        if (_result is null)
        {
            _view = null;
        }
        else
        {
            _view = ShowChangesOnly
                ? DiffFolding.Fold(_result, _blocks, ContextLines, _expanded)
                : DiffFolding.Unfolded(_result);
            Left.Lines = _view.Left;
            Right.Lines = _view.Right;
            ScrollTo(_view.ToContainingRow(topFullRow));
        }
        ShowSearch();
        NotifyNavigationChanged();
    }

}
