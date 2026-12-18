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
jsondiff-cli apply target.json patch.json [options]
```

`stats` prints the number of differences by kind; `diff` prints a unified diff of the pretty-printed files; `patch`
prints an RFC 6902 JSON Patch that turns the left file into the right one, exactly: of the match rules it uses only
`ArrayKeys`, and numbers compare by their text. `apply` applies an RFC 6902 JSON Patch to a file, all or nothing.

| Option | Commands | Description |
| --- | --- | --- |
| `-r`, `--rules <file>` | `stats`, `diff`, `patch` | Match rules file; `patch` uses only its `ArrayKeys` |
| `--no-rules` | `stats`, `diff`, `patch` | Ignore all match rules |
| `-n`, `--compare-numbers` | `stats`, `diff` | Compare numbers by value |
| `-t`, `--tolerance <value>` | `stats`, `diff` | Tolerance for `--compare-numbers` (default `0.0005`) |
| `--json` | `stats`, `diff` | Machine-readable JSON output |
| `-U`, `--context <lines>` | `diff` | Context lines (default `3`) |
| `--changes` | `diff` | One line per change instead of hunks |
| `--test` | `patch` | A `test` of the old value before every `remove` and `replace` |
| `-o`, `--output <file>` | `patch`, `apply` | Write to a file instead of standard output; `apply` in the target's style |
| `--check` | `apply` | Only check that the patch applies; write nothing |

Exit code of `stats`, `diff` and `patch`: `0` identical, `1` different, `2` error. Of `apply`: `0` applied, `1` the
patch does not apply, `2` error.

```
$ jsondiff-cli diff package-left.json package-right.json --changes
…
$.license added: "MIT"  (source -- +18)
…
$.version changed: "1.0.0" → "1.1.0"  (source -3 +2)
```

## Patch and apply in CI

Generate a patch with tests of the old values, review it in the pull request, then apply it to the deployed file:

```
jsondiff-cli patch config.json config-new.json --test -o config.patch.json
jsondiff-cli apply deployed/config.json config.patch.json -o deployed/config.json
```

`apply` takes all six RFC 6902 operations, from any tool; `-` reads the patch from standard input. If one operation
does not fit, nothing is written, the exit code is `1`, and the error names the operation by its zero-based index:

```
deployed/config.json: patch[0] (test /version): expected "1.0.0", found "1.0.1"
```

A patch that is not valid on its own (not an array, an unknown `op`, a `path` that is not a JSON Pointer) is an error,
exit code `2`. A `test` compares numbers by value and objects regardless of member order.

`patch -o` writes the patch as UTF-8 without escaping non-ASCII characters, with `\n` line endings on every system;
`[]` for identical files, nothing on an error. It may not name the left, right or rules file.

Use `-o` rather than redirecting standard output: `> config.json` empties the file before `apply` reads it. `-o` writes
only when the whole patch applies, replacing the file at once, as UTF-8 in the target's line endings, indentation and
byte order mark. Comments in the target are not kept; if nothing changes, `-o` onto the target leaves it untouched.
`--check` only checks that the patch applies, with the same exit codes.

## Match rules

Match rules pair array objects by key values, so reordered items still line up, and ignore members or whole elements.
Without `--rules`, the CLI reads `MatchRules.json` from the JsonDiff folder in the user's application data:
`%APPDATA%\JsonDiff` on Windows, `~/.config/JsonDiff` on Linux and macOS. In CI, pass the file with `--rules`.

The rules format and the JSON output are described in the
[JsonDiff README](https://github.com/pzychotic/JsonDiff#match-rules).
