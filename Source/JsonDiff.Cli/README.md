# jsondiff-cli

Structural diff of two JSON files for scripts and CI. Objects are compared by key, array elements are aligned like a
text diff or paired by key values, and differences are reported with JSONPath-style locations.

`jsondiff-cli` is the command line part of [JsonDiff](https://github.com/pzychotic/JsonDiff), a side-by-side JSON diff
viewer for Windows. The CLI runs on Windows, Linux and macOS with .NET 10 or later.

## Install

```
dotnet tool install -g jsondiff-cli
```

Update with `dotnet tool update -g jsondiff-cli`. To pin the version for a repository and its CI instead:

```
dotnet new tool-manifest
dotnet tool install jsondiff-cli
```

and run `dotnet tool restore` after cloning, then `dotnet jsondiff-cli …`. With the .NET 10 SDK, `dnx jsondiff-cli …`
runs it without installing.

## Usage

```
jsondiff-cli stats left.json right.json [options]
jsondiff-cli diff  left.json right.json [options]
jsondiff-cli patch left.json right.json [options]
```

`stats` prints the number of differences by kind; `diff` prints a unified diff of the pretty-printed files; `patch`
prints an RFC 6902 JSON Patch that turns the left file into the right one, exactly: of the match rules it uses only
`ArrayKeys`, and numbers compare by their text.

| Option | Commands | Description |
| --- | --- | --- |
| `-r`, `--rules <file>` | all | Match rules file; `patch` uses only its `ArrayKeys` |
| `--no-rules` | all | Ignore all match rules |
| `-n`, `--compare-numbers` | `stats`, `diff` | Compare numbers by value |
| `-t`, `--tolerance <value>` | `stats`, `diff` | Tolerance for `--compare-numbers` (default `0.0005`) |
| `--json` | `stats`, `diff` | Machine-readable JSON output |
| `-U`, `--context <lines>` | `diff` | Context lines (default `3`) |
| `--changes` | `diff` | One line per change instead of hunks |
| `--test` | `patch` | A `test` of the old value before every `remove` and `replace` |

Exit code `0` means identical, `1` different, `2` error.

```
$ jsondiff-cli diff package-left.json package-right.json --changes
…
$.license added: "MIT"  (source -- +18)
…
$.version changed: "1.0.0" → "1.1.0"  (source -3 +2)
```

## Match rules

Match rules pair array objects by key values, so reordered items still line up, and ignore members or whole elements.
Without `--rules`, the CLI reads `MatchRules.json` from the JsonDiff folder in the user's application data:
`%APPDATA%\JsonDiff` on Windows, `~/.config/JsonDiff` on Linux and macOS. In CI, pass the file with `--rules`.

The rules format and the JSON output are described in the
[JsonDiff README](https://github.com/pzychotic/JsonDiff#match-rules).
