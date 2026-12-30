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

and run `dotnet tool restore` after cloning, then `dotnet jsondiff-cli …`. With the .NET SDK 10 or later, `dnx jsondiff-cli …`
runs it without installing; options that `dnx` has itself, such as `--version` and `--help`, need a `--` first:
`dnx jsondiff-cli -- --help`.

For AI coding agents, the repository has a skill that covers installing, comparing, patching and CI:
`npx skills add pzychotic/JsonDiff`.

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
With `--merge`, both use an RFC 7396 JSON Merge Patch instead.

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
| `--merge` | `patch`, `apply` | Write or apply an RFC 7396 JSON Merge Patch; for `patch` not with `--rules` or `--test` |
| `--check` | `apply` | Only check that the patch applies; write nothing |

Exit code of `stats`, `diff` and `patch`: `0` identical, `1` different, `2` error. Of `apply`: `0` applied, `1` the
patch does not apply (never with `--merge`), `2` error.

```
$ jsondiff-cli diff package-left.json package-right.json --changes
…
$.license added: "MIT"  (source -- +18)
…
$.version changed: "1.0.0" → "1.1.0"  (source -3 +2)
```

Each change is a location, JSONPath style, and its values: `changed`, `type changed`, `added` (only on the right) or
`removed` (only on the left). An element at different positions on the two sides is named `$.tags[2→3]`, one paired
by a match rule by its key, e.g. `$.items[id=42]`. `(source -L +R)` gives the lines in the files as written, `--` for
the side without the value. Objects and arrays are summarised as `{…} (5 members)` and `[…] (3 items)`.

Input files may have comments and trailing commas.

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

`apply --merge` applies an RFC 7396 JSON Merge Patch, as `kubectl patch --type merge` takes it: objects merge, `null`
removes a member, any other value, arrays included, replaces. It always applies, so exit code `1` does not occur. An RFC
6902 patch given with `--merge` is an error, exit code `2`. Kubernetes' strategic merge patches are not supported.

`patch --merge` writes one, as exact as a JSON Patch. If the right file has an object member that is `null` and was not
before, which a merge patch cannot set, it writes nothing, names every such member and exits with `2`. A changed array is
replaced as a whole, so no match rules are read. `--rules` and `--test` are errors with `--merge`. Identical files give
`{}`, or if they are not objects, the document itself.

## Match rules

Match rules pair array objects by key values, so reordered items still line up, and ignore members or whole elements.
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

- `ArrayKeys`: objects with equal key values are paired; without a rule, array elements are aligned by content. For
  each object the first rule that applies wins; a rule without `When` applies to objects that have one of its keys.
- `IgnoreKeys`: a property name, ignored in every object at any depth, or `Keys` ignored only where `When` holds.
- `IgnoreElements`: array elements, at any depth, where `When` holds.
- Paths are property names separated by dots; `[field=value]` selects the array element whose `field` is the string
  `value`. A condition is `path: value` or `path: [alternatives]`; all of a rule's conditions must hold.
- Rules apply by name and values, wherever an object is, not by its location in the document.

Ignored content never counts as a difference. All sections are optional, and comments and trailing commas are allowed.

Without `--rules`, the CLI reads `MatchRules.json` from the JsonDiff folder in the user's application data:
`%APPDATA%\JsonDiff` on Windows, `~/.config/JsonDiff` on Linux and macOS, so results can differ between machines.
In scripts and CI, pass `--rules` or `--no-rules`.

The JSON output of `stats` and `diff` is described in the
[JsonDiff README](https://github.com/pzychotic/JsonDiff#output).
