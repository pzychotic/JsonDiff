> [!NOTE]
> 🚧 Work in progress 🚧

# JsonDiff

[![GitHub License](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/pzychotic/JsonDiff/blob/main/LICENSE)
[![GitHub Release](https://img.shields.io/github/v/release/pzychotic/JsonDiff?color=blue)](https://github.com/pzychotic/JsonDiff/releases/latest)
[![NuGet Downloads](https://img.shields.io/nuget/dt/jsondiff-cli?logo=nuget&color=blue)](https://www.nuget.org/packages/jsondiff-cli)
[![CI](https://github.com/pzychotic/JsonDiff/actions/workflows/ci.yml/badge.svg)](https://github.com/pzychotic/JsonDiff/actions/workflows/ci.yml)

A JSON diff viewer.

![Screenshots](Docs/Screenshot.png)

See the [Changelog](Docs/Changelog.md) for release notes.

## Features

- Side-by-side diff of two JSON files, aligned row by row, with hatched gaps for content only on one side
- Highlights by kind: **red** only on one side, **yellow** different value, **purple** different type, **gray** ignored
- Object keys matched by name and optionally sorted; array elements aligned like a text diff
- Match rules to pair array objects by key values (so reordered items still line up) and to ignore members or whole elements
- Number comparison by value with a tolerance (`"0"`, `"0.0"` and `0` are equal)
- Changes-only view that folds unchanged lines, with adjustable context
- Overview bar showing all differences at a glance; click or drag to scroll
- Source line numbers of the file as written, or of the pretty-printed view
- Patch review: an RFC 6902 JSON Patch or RFC 7396 JSON Merge Patch applied to the left file in memory, shown as a diff
- Light, Dark and System themes
- `jsondiff-cli` for scripts and CI: stats, unified diff, one line per change, JSON; writes and applies RFC 6902 JSON Patches and RFC 7396 JSON Merge Patches
- An agent skill that teaches AI coding agents to use `jsondiff-cli`

## Installation

The app runs on Windows; the command line tool `jsondiff-cli` runs on Windows, Linux and macOS. Both need .NET 10 or
later.

**App and CLI (Windows):** download `JsonDiff-win-x64.zip` from the
[latest release](https://github.com/pzychotic/JsonDiff/releases/latest), extract it anywhere and run `JsonDiff.exe`.
`jsondiff-cli.exe` is in the same folder; add the folder to `PATH` to use it from any shell. Needs the
[.NET Desktop Runtime](https://dotnet.microsoft.com/download/dotnet) 10 or later.

**CLI as a dotnet tool (any OS):** needs the [.NET SDK](https://dotnet.microsoft.com/download/dotnet) 10 or later.

```
dotnet tool install -g jsondiff-cli
```

installs `jsondiff-cli` on the `PATH` for the current user; `dotnet tool update -g jsondiff-cli` updates it and
`dotnet tool uninstall -g jsondiff-cli` removes it.

To pin the version for a repository and its CI pipeline instead, install it into a tool manifest:

```
dotnet new tool-manifest
dotnet tool install jsondiff-cli
```

This records the version in `dotnet-tools.json` (in the repository root, or in `.config/` with older SDKs); commit
that file. After cloning, `dotnet tool restore` installs it and `dotnet jsondiff-cli stats left.json right.json` runs
it. To run it once without installing, use `dnx jsondiff-cli stats left.json right.json`; options that `dnx` has
itself, such as `--version` and `--help`, need a `--` first: `dnx jsondiff-cli -- --help`.

**Skill for AI coding agents:** the [`jsondiff-cli` skill](skills/jsondiff-cli/SKILL.md) teaches agents such as
Claude Code, Codex, Cursor or GitHub Copilot to install and run the CLI: comparing files, writing match rules,
creating and applying JSON Patches, and adding checks to CI. Install it with the [skills](https://skills.sh) CLI:

```
npx skills add pzychotic/JsonDiff
```

## User Guide

1. **Open two files:** *File ▸ Open Left…* / *Open Right…*, drop files on a pane (two at once fill both sides), or run `JsonDiff.exe left.json right.json`.
2. **Read the diff:** the colors mark each difference; the overview bar on the left shows where they all are.
3. **Navigate:** jump between differences with <kbd>F8</kbd> / <kbd>Shift</kbd>+<kbd>F8</kbd>; the status bar describes each one, e.g. `$.version changed: "1.0" → "1.1"`.
4. **Focus:** *View ▸ Show Changes Only* hides unchanged lines; click a "⋯ N unchanged lines" row to expand it. *View ▸ Compare Numbers* ignores small numeric differences up to the tolerance next to the toolbar button.
5. **Tune the matching:** *File ▸ Edit Match Rules…* opens the rules file; <kbd>F5</kbd> reloads files and rules.

View options and the theme are remembered between runs.

### Keyboard Shortcuts

| Shortcut | Action |
| --- | --- |
| <kbd>Ctrl</kbd>+<kbd>1</kbd> | Open the left file |
| <kbd>Ctrl</kbd>+<kbd>2</kbd> | Open the right file |
| <kbd>Ctrl</kbd>+<kbd>3</kbd> | Apply a JSON Patch or JSON Merge Patch to the left file and show the result on the right |
| <kbd>F5</kbd> | Reload both files and the match rules |
| <kbd>F8</kbd> / <kbd>Shift</kbd>+<kbd>F8</kbd> | Next / previous difference |
| <kbd>Ctrl</kbd>+<kbd>F</kbd> | Find |
| <kbd>F3</kbd> / <kbd>Shift</kbd>+<kbd>F3</kbd> | Find next / previous |

### Reviewing a Patch

The app also shows what an RFC 6902 JSON Patch does, which is easier to read than its operations, whether it comes
from `jsondiff-cli patch`, `kubectl patch --type json` or ASP.NET Core's `JsonPatchDocument`. Open the file it applies
to on the left, then *File ▸ Apply Patch…* (<kbd>Ctrl</kbd>+<kbd>3</kbd>), or run
`JsonDiff.exe left.json --patch patch.json`. The patch is applied in memory, never written, and the right pane, headed
`left.json + patch.json`, shows the result laid out as `jsondiff-cli apply -o` would write it, so its source line numbers
are those of that file. The status bar adds the number of operations and of `test`s, which pass or the patch does not
apply.

The diff shows what the patch changes, not how: a `move` shows as a removal and an addition, a `test` or a `copy` whose
value is already there shows nothing. The match rules apply as in any comparison. If the patch does not apply, an
error names the operation as `apply` does, and the right pane stays empty. <kbd>F5</kbd> reads the file and the patch
again, opening another left file applies the patch to it, and opening a right file ends the review. To write the result
to a file, use `jsondiff-cli apply`.

RFC 7396 JSON Merge Patches, as `kubectl patch --type merge` takes them, are reviewed the same way. The app tells the two
apart by their shape: an array is a JSON Patch, anything else a merge patch, for which the status bar says
`patch.json: merge patch` instead of the number of operations. A merge patch that is an array, which can only replace the
whole document, is therefore not supported here, only in `jsondiff-cli apply --merge`. Kubernetes' strategic merge
patches, the default of `kubectl patch`, are not supported: they look like merge patches, but merge some lists.

### Match Rules

Rules live in `%APPDATA%\JsonDiff\MatchRules.json` (or `MatchRules.json` next to `JsonDiff.exe`).
*File ▸ Edit Match Rules…* creates it from the shipped, commented `MatchRules.example.json` if needed.
On Linux and macOS, `jsondiff-cli` reads `~/.config/JsonDiff/MatchRules.json`; in CI, pass the file with `--rules`.

```jsonc
{
  "ArrayKeys": [
    // Pair array objects by these values; "When" limits the rule to matching objects.
    { "When": { "Type": ["Sensor", "Camera"] }, "Key": ["Type", "Fields[Name=Id].Value"] },
    { "Key": ["Type", "Name"] }
  ],
  "IgnoreKeys": [
    "Timestamp",                                              // in every object
    { "When": { "Type": "Sensor" }, "Keys": ["Revision"] }    // only in matching objects
  ],
  "IgnoreElements": [
    { "When": { "Type": "Scratch" } }                         // whole array elements
  ]
}
```

The first rule that applies wins. Paths are property names separated by dots; `[field=value]` selects an array element.
Ignored content is shown dimmed and never counts as a difference. The status bar, `stats` and `diff` still say how many
ignored members and elements differ between the files, e.g. `No differences; 2 hidden by ignore rules.`

### Command Line

```
jsondiff-cli stats left.json right.json [options]
jsondiff-cli diff  left.json right.json [options]
jsondiff-cli patch left.json right.json [options]
jsondiff-cli apply target.json patch.json [options]
```

`stats` prints the number of differences by kind and how many the ignore rules hide; `diff` prints a unified diff of
the pretty-printed files; `patch` prints a [JSON Patch](#json-patch) that turns the left file into the right one;
`apply` [applies](#applying-a-patch) a JSON Patch to a file. With `--merge`, both use a [JSON Merge Patch](#merge-patches)
instead.
Run `jsondiff-cli <command> --help` for the options of each command.

| Option | Commands | Description |
| --- | --- | --- |
| `-r`, `--rules <file>` | `stats`, `diff`, `patch` | Match rules file (default: as for the GUI); `patch` uses only its `ArrayKeys` |
| `--no-rules` | `stats`, `diff`, `patch` | Ignore all match rules |
| `-n`, `--compare-numbers` | `stats`, `diff` | Compare numbers by value |
| `-t`, `--tolerance <value>` | `stats`, `diff` | Tolerance for `--compare-numbers` (default `0.0005`) |
| `--json` | `stats`, `diff` | Machine-readable JSON output |
| `-U`, `--context <lines>` | `diff` | Context lines (default `3`) |
| `--changes` | `diff` | One line per change instead of hunks |
| `--test` | `patch` | A `test` of the old value before every `remove` and `replace` |
| `-o`, `--output <file>` | `patch`, `apply` | Write to a file instead of standard output; `apply` in the target's style |
| `--merge` | `patch`, `apply` | Write or apply an RFC 7396 JSON Merge Patch; for `patch` not with `--rules` or `--test` |
| `--check` | `apply` | Only check that the patch applies; write nothing |

Exit code of `stats`, `diff` and `patch`: `0` identical, `1` different, `2` error. Of `apply`: `0` applied, `1` the
patch does not apply (never with `--merge`), `2` error.

#### Output

Output to a file or pipe is UTF-8 without a BOM. The JSON output escapes all non-ASCII characters as `\uXXXX`;
only `-o` writes them as they are.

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
`summary.hidden` counts the ignored members and elements whose sides differ, one each; it is not part of `total`.
A line's `kind` is `unchanged`, `unmatched` (only on this side), `modified`, `typeChanged` or `ignored`; a change's is
`modified`, `typeChanged`, `leftOnly` or `rightOnly`. A change's `left` and `right` give an object or array only as
`{ "kind": "object", "count": 3 }` and are left out for the side without the value; its `rows` index into the hunk's
`rows`:

```json
{
  "left": "C:\\left.json", "right": "C:\\right.json", "identical": false,
  "summary": { "modified": 1, "typeChanged": 0, "leftOnly": 0, "rightOnly": 0, "total": 1, "hidden": 0 },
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

`Scripts\ConvertTo-DiffHtml.ps1` turns the JSON output into a static HTML page:

```
jsondiff-cli diff left.json right.json --json | .\Scripts\ConvertTo-DiffHtml.ps1 -OutputPath diff.html
```

#### JSON Patch

`patch` writes an [RFC 6902](https://datatracker.ietf.org/doc/html/rfc6902) JSON Patch for any JSON Patch library to
apply. Applied to the left file, it gives a document equal to the right file as JSON: the same values with the same
text (`1.0` stays `1.0`), and arrays in the same order. Only the order of object members is not kept, which JSON Patch
cannot express.

So that nothing is left out, `patch` compares exactly. Of the match rules, only `ArrayKeys` apply: they pair array
objects, so a changed member of a keyed element is one `replace` and a reordered element one `move`. Ignore rules do
not apply, and numbers compare by their text. Paths are JSON Pointers with explicit indices, each valid in the document
as the operations before it left it. With `--test`, every `remove` and `replace` is preceded by a `test` of the old
value, so the patch fails on any other file. Identical files give `[]` and exit code `0`.

The patch goes to standard output, with non-ASCII characters escaped. `-o` writes it to a file instead, as JSON
Patch files should be: UTF-8 without a BOM, non-ASCII characters as they are, indented by two spaces, with `\n` line
endings and a final newline on every system. Like redirecting, it writes `[]` for identical files, so no stale patch is
left behind, but nothing at all on an error, and it replaces the file at once. It may not name the left, right or
rules file.

```json
[
  { "op": "replace", "path": "/version", "value": "1.1.0" },
  { "op": "add", "path": "/keywords/1", "value": "compare" },
  { "op": "move", "from": "/items/0", "path": "/items/2" },
  { "op": "remove", "path": "/legacy" }
]
```

#### Applying a patch

`apply` applies an RFC 6902 JSON Patch to a file: all six operations, `add`, `remove`, `replace`, `move`, `copy` and
`test`, from `patch` or any other tool. The patch file may have comments and trailing commas; `-` reads it from
standard input. Together with `patch --test`, this closes the loop in CI: generate the patch, review it in the pull
request, apply it to the deployed file, where the tests make it fail if that file has changed since.

```
jsondiff-cli patch config.json config-new.json --test -o config.patch.json
jsondiff-cli apply deployed/config.json config.patch.json -o deployed/config.json
```

The patch applies all or nothing: if one operation does not fit, nothing is written, and the error names the
operation by its zero-based index, e.g. `patch[3] (test /version): expected "1.0.0", found "1.0.1"`. Exit code `1` means
the patch does not fit this file: a failed `test`, a missing path or array index, a `move` into its own child. Exit
code `2` means an error, including a patch that is not valid on its own: not an array, an unknown `op`, a missing
`path` or `value`, a `path` that is not a JSON Pointer.

A `test` compares as RFC 6902 says: numbers by value (`1.0` equals `1`), objects regardless of member order. A replaced
member keeps its place in its object; added, moved and copied members go at the end.

The result goes to standard output, as JSON output always does, with non-ASCII characters escaped. To update a file,
use `-o` rather than redirecting: `> config.json` would empty the file before `apply` reads it, and Windows PowerShell
re-encodes what it redirects. `-o` writes only when the whole patch applies, by replacing the file at once, and may
name the target itself. It writes UTF-8 without escaping, in the style of the target: its line endings, trailing
newline, byte order mark and indentation, or on one line if the target is. Comments and other formatting of the target
are not kept, so if the document does not change, `-o` onto the target leaves the file untouched. `--check` only
checks that the patch applies, with the same exit codes, and writes nothing.

#### Merge patches

With `--merge`, `patch` writes and `apply` applies an [RFC 7396](https://datatracker.ietf.org/doc/html/rfc7396) JSON
Merge Patch instead, the format of `kubectl patch --type merge` and of REST APIs that take
`application/merge-patch+json`: a partial document, in which objects merge recursively, `null` removes a member, and any
other value, arrays included, replaces.

```
jsondiff-cli patch deployment.json deployment-new.json --merge -o change.json
jsondiff-cli apply deployment.json change.json --merge -o deployment.json
```

`patch --merge` compares as exactly as `patch`, and its output and exit codes are the same. What differs comes from the
format:

- It cannot set an object member to `null`, as that removes it. If the right file has such a member, at any depth, that is
  not already `null` in the left one, `patch --merge` writes nothing, names every one by its JSON Pointer and exits with
  `2`; use `patch` without `--merge`. A `null` inside an array is no problem.
- A changed array is replaced as a whole, so match rules have nothing to do: `--rules` is an error with `--merge`, and the
  default rules file is not read.
- It has no tests, so `--test` is an error with `--merge`, and the patch applies to any file, changed since or not.
- Identical files give `{}`, or if they are not objects, the document itself, since `{}` would turn it into an object. So a
  merge patch between two JSON Patch files is a JSON Patch too, which `apply --merge` refuses, as described below.

For `apply`, the option is needed because the format cannot be told from the file for certain: any JSON value is a merge
patch. A merge patch always applies, so exit code `1` does not occur, and `--check` only finds files that cannot be read or
are not valid JSON. An RFC 6902 patch given with `--merge` is an error, exit code `2`, as it would replace the whole file
with its list of operations. All else, the output included, is as above.

## Project layout

- `Source/JsonDiff.Core`: the diff engine, file loaders and match rules; plain `net10.0`, no WPF.
- `Source/JsonDiff`: the WPF app.
- `Source/JsonDiff.Cli`: the command line tool.
- `skills/jsondiff-cli`: the agent skill for the command line tool.
- `Tests/JsonDiff.Core.Tests`: tests for the diff engine and the CLI; plain `net10.0`, run on Windows, Linux and macOS.
- `Tests/JsonDiff.Tests`: tests for the WPF app.
- `Tests/Data`: test data, e.g. the RFC 6902 and RFC 7396 examples.

## Build

### From the command line

Prerequisites:
- .NET SDK 10.0 or later - install from https://dotnet.microsoft.com/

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
