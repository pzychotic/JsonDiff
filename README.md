> [!NOTE]
> 🚧 Work in progress 🚧

# JsonDiff

[![GitHub License](https://badgen.net/github/license/pzychotic/JsonDiff)](https://github.com/pzychotic/JsonDiff/blob/main/LICENSE)
[![CI](https://github.com/pzychotic/JsonDiff/actions/workflows/ci.yml/badge.svg)](https://github.com/pzychotic/JsonDiff/actions/workflows/ci.yml)

A JSON diff viewer.

![Screenshots](Docs/Screenshot.png)

See the [Changelog](Docs/Changelog.md) for release notes.

## Usage

Open two JSON files side by side (File ▸ Open Left/Right, drag & drop, or `JsonDiff.exe left.json right.json`).
Dropping two files at once fills both sides.

- **Red**: only on this side; the other side shows a hatched gap so both stay aligned.
- **Yellow**: same key, different value.
- **Purple**: same key, different type (e.g. a number vs. an object).
- **Gray**: ignored by a match rule; shown dimmed and never counted as a difference.

Object keys are matched by name and shown alphabetically by default (View ▸ Sort Keys turns this off).
Array elements are aligned like a text diff; a changed element is compared field by field.
Objects in an array that a match rule identifies are matched by their key values instead, so reordered or edited
items still line up; they are shown sorted by those values (or in the left file's order when Sort Keys is off).
Items with the same values are paired in order of appearance.

### Changes only

View ▸ Show Changes Only (or the toolbar's Changes Only button) hides the unchanged lines away from the differences,
keeping the number of lines next to the button (default 2) above and below each one. Each hidden stretch shows as a
"⋯ N unchanged lines (a–b)" row with the range of lines it hides, numbered as the gutter is; click it to
show those lines. Next/Prev (F8 / Shift+F8) jump between differences in
either view, and the status bar describes the difference jumped to, e.g. `$.version changed: "1.0" → "1.1"`;
ignored lines are not differences. The choice and the number of lines are remembered.

### Overview bar

The bar left of the panes maps all shown rows of both files, the left file in its left column and the right file in
its right one, with a mark in the diff colors for each difference. When several rows share a pixel, the strongest
kind wins (different type, then different value, then only on one side, then ignored), and every difference stays at
least 2 pixels tall. A frame marks the rows in view. Click to center the view there, drag to scroll, or use the
mouse wheel. View ▸ Show Overview hides it; the choice is remembered.

### Line numbers

The gutter numbers the rows of the pretty-printed panes consecutively. View ▸ Show Source Line Numbers shows the line
each row comes from in the file as written instead: a member's key, an array element's value, or a closing bracket.
Rows of a compact file may share a line, and sorted keys or reordered array items make the numbers jump. The choice
is remembered.

### Themes

View ▸ Theme switches between Light and Dark, or System (the default), which follows the Windows app mode, also while
JsonDiff runs. The choice is remembered.

Each theme is a palette of named colors in `Source/JsonDiff/Themes` (`Light.xaml`, `Dark.xaml`); all brushes and
control styles are built on those names. To change a color, edit it in the palette. To add a theme, copy a palette,
change its colors, and register it in `AppTheme` and `ThemeService`.

### Number comparison

View ▸ Compare Numbers (or the toolbar's Numbers button) compares numbers, and strings that parse as numbers, by
value: `"0"`, `"0.0"` and `0` are equal. Two values that differ by at most the tolerance next to the button (default
`0.0005`, enough for a file rounded to 3 decimals) are not counted as a difference; both are still shown as written.
Numeric strings use `.` as the decimal separator; text such as `"NaN"`, `"1,5"` or `" 1"` is compared as text.

### Match rules

The rules are read from `%APPDATA%\JsonDiff\MatchRules.json`, or else from `MatchRules.json` next to
`JsonDiff.exe`. File ▸ Edit Match Rules opens the file in use; when there is none, it creates the one in
`%APPDATA%\JsonDiff` from the shipped `MatchRules.example.json`, a commented example without rules. Release archives
only contain the example, so extracting a new version never overwrites your rules. File ▸ Reload rereads the rules.

```jsonc
{
  "ArrayKeys": [
    {
      // Optional: the rule applies only when all conditions hold; a list means "any of these".
      "When": { "Type": ["Sensor", "Camera"] },
      // The values that identify an object, here e.g. { "Type": "Sensor", "Fields": [{ "Name": "Id", "Value": "s1" }] }.
      "Key": ["Type", "Fields[Name=Id].Value"]
    },
    // Without "When", a rule applies to objects that have at least one of its key values.
    { "Key": ["Type", "Name"] }
  ],
  "IgnoreKeys": [
    // A property name is ignored in every object, at any depth.
    "Timestamp",
    // With "When", only in objects where all conditions hold.
    { "When": { "Type": "Sensor" }, "Keys": ["Revision"] }
  ],
  "IgnoreElements": [
    // Whole objects inside arrays, at any depth, for which all conditions hold.
    { "When": { "Type": "Scratch" } }
  ]
}
```

Ignored members and elements are still shown, dimmed, but never count as a difference, and array elements that
differ only in ignored members or elements are aligned as equal. An ignored element keeps its place: it is paired by
its key as usual, and the pair is ignored when either side is ignored; otherwise it is only ever aligned with another
ignored element.

The first rule that applies to an object wins. Paths are property names separated by dots; `[field=value]` after an
array property selects the element whose `field` is the string `value`.

### Command line

`jsondiff-cli` compares two files without the GUI, using the same diff engine and match rules:

```
jsondiff-cli <command> left.json right.json [options]
```

| Command | Prints |
|---|---|
| `stats` | The number of differences by kind. |
| `diff` | The differing parts as a unified diff of the pretty-printed files (as `diff -u`), as JSON, or as one line per change. |

| Option | Short | Commands | Description |
|---|---|---|---|
| `--rules <file>` | `-r` | all | Match rules file. Default: found as for the GUI. Not with `--no-rules`. |
| `--no-rules` | | all | Ignore all match rules. |
| `--compare-numbers` | `-n` | all | Compare numbers and numeric strings by value. |
| `--tolerance <value>` | `-t` | all | Largest difference at which two numbers are still equal (with `--compare-numbers`). Default: `0.0005`. |
| `--context <lines>` | `-U` | `diff` | Lines to show before and after each difference. Default: `3`. |
| `--json` | | all | Write the result as JSON for other programs. Not with `--changes`. |
| `--changes` | | `diff` | Print one line per change instead of the hunks. Not with `--json`. |

| Exit code | Meaning |
|---|---|
| `0` | The files are identical. |
| `1` | The files differ. |
| `2` | An error: invalid arguments, an unreadable file, invalid JSON or match rules. |

Output to a file or pipe is UTF-8 without a BOM. The JSON output escapes all non-ASCII characters as `\uXXXX`, so it
reads the same whatever code page a shell decodes it with, e.g. when piped into a script in Windows PowerShell.

Each change is described by its location, JSONPath style, and its values. Array elements matched by a match rule are
named by their key, e.g. `$.items[id=42]`, and an element at different positions on the two sides as `$.tags[2→3]`:

```
$.version changed: "1.0.0" → "1.1.0"  (source -3 +2)
$.author type changed: object → string "pzychotic"  (source -5 +5)
$.license added: "MIT"  (source -- +18)
```

In the unified diff, line numbers and text are those of the pretty-printed files, as the GUI shows them. Each
`@@ … @@` header is followed by a heading that patch tools ignore: the span of the hunk's lines in the files as written,
and the location all its changes lie in, e.g. `@@ -27,3 +27,3 @@ source -14..16 +14..16 $.settings`.

`diff --json` writes the hunks with the aligned rows of both sides (`null` for a side without a line) and their changes.
A line's `kind` is `unchanged`, `unmatched` (only on this side), `modified`, `typeChanged` or `ignored`; a change's is
`modified`, `typeChanged`, `leftOnly` or `rightOnly`. A change's `left` and `right` give an object or array only as
`{ "kind": "object", "count": 3 }` and are left out for the side without the value; its `rows` index into the hunk's
`rows`:

```json
{
  "left": "C:\\left.json", "right": "C:\\right.json", "identical": false,
  "summary": { "modified": 1, "typeChanged": 0, "leftOnly": 0, "rightOnly": 0, "total": 1 },
  "hunks": [
    {
      "left": { "start": 27, "count": 3, "sourceFirst": 14, "sourceLast": 16 },
      "right": { "start": 27, "count": 3, "sourceFirst": 14, "sourceLast": 16 },
      "rows": [
        { "left": { "kind": "modified", "displayLine": 28, "sourceLine": 15, "text": "  \"z\": 2.5" },
          "right": { "kind": "modified", "displayLine": 28, "sourceLine": 15, "text": "  \"z\": 2.75" } }
      ],
      "changes": [
        { "kind": "modified", "path": "$.z", "leftPath": "$.z", "rightPath": "$.z",
          "segments": { "left": [{ "property": "z" }], "right": [{ "property": "z" }] },
          "left": 2.5, "right": 2.75, "message": "$.z changed: 2.5 → 2.75", "rows": { "first": 0, "last": 0 } }
      ]
    }
  ]
}
```

`Scripts\ConvertTo-DiffHtml.ps1` turns that JSON into a static HTML page. Hovering a changed line shows its change, and
hovering a section's header lists all of its changes:

```
jsondiff-cli diff left.json right.json --json | .\Scripts\ConvertTo-DiffHtml.ps1 -OutputPath diff.html
```

## Project layout

- `Source/JsonDiff.Core`: the diff engine, file loaders and match rules; plain `net10.0`, no WPF.
- `Source/JsonDiff`: the WPF app.
- `Source/JsonDiff.Cli`: the command line tool.
- `Tests/JsonDiff.Tests`: tests for all three.

## Build

### From the command line

Prerequisites:
- .NET SDK 10.0 - install from https://dotnet.microsoft.com/

Build and run:
1. Build:
   ```
   dotnet build
   ```
2. Test (optional):
   ```
   dotnet test
   ```
3. Run:
   ```
   dotnet run --project Source\JsonDiff\JsonDiff.csproj
   ```
   or the command line tool:
   ```
   dotnet run --project Source\JsonDiff.Cli -- stats Samples\items-left.json Samples\items-right.json
   ```

### From Visual Studio 2026

Prerequisites:
- .Net Desktop development workload
- .Net 10.0 Runtime
- .Net SDK

Just open ```JsonDiff.slnx``` build and run.

## Dependencies

- [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet)
- [Microsoft.Xaml.Behaviors.Wpf](https://github.com/microsoft/XamlBehaviorsWpf)
- [System.CommandLine](https://github.com/dotnet/command-line-api)

## References

- AppIcon created with [TinyIcon](https://github.com/pzychotic/TinyIcon)
