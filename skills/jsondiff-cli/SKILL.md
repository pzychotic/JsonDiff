---
name: jsondiff-cli
description: Compare two JSON files structurally and create or apply RFC 6902 JSON Patches or RFC 7396 JSON Merge Patches with the jsondiff-cli .NET tool. Use this skill whenever the user wants to know what changed between two JSON files (configs, appsettings, package.json, API responses, exported data, snapshots), wants a diff that ignores key order, array reordering, timestamps or float noise, wants a JSON Patch or JSON Merge Patch generated from two versions, wants to apply a JSON Patch or JSON Merge Patch (`application/merge-patch+json`, `kubectl patch --type merge`) to a file, or wants a CI step that fails when JSON drifts. Use it even if the user does not name jsondiff-cli, and prefer it over `diff`/`git diff` on JSON or ad-hoc scripts.
---

# jsondiff-cli

`jsondiff-cli` compares JSON by structure, not by text: objects by key, arrays aligned like a text diff or paired by
key values. It reports differences with JSONPath-style locations, writes RFC 6902 JSON Patches, and applies them all
or nothing. It also writes and applies RFC 7396 JSON Merge Patches. Runs on Windows, Linux and macOS with .NET 10 or later.

## 1. Get the tool

Check first: `jsondiff-cli --version`. If it is missing, pick by context:

| Situation | Command | Then run it as |
| --- | --- | --- |
| One-off use, .NET 10+ SDK present | nothing to install | `dotnet dnx jsondiff-cli <args>` (or `dnx jsondiff-cli <args>`) |
| A repository or CI should pin the version | `dotnet new tool-manifest` (only if there is no `dotnet-tools.json` in the repository root or `.config/`), then `dotnet tool install jsondiff-cli` | `dotnet jsondiff-cli <args>`; others run `dotnet tool restore` |
| The user wants it on their machine | `dotnet tool install -g jsondiff-cli` | `jsondiff-cli <args>` |

No .NET? `dotnet --version` fails or is below 10: tell the user to install the .NET SDK 10 or later (or runtime, for a global
tool) rather than installing it unasked. Prefer `dnx` or a tool manifest over a global install unless the user asked
for one, because those change nothing outside the task.

With `dnx`, options the `dnx` command knows itself (`--version`, `--help`, `--source`, …) are taken by `dnx`. Put `--`
before them to reach the tool: `dotnet dnx jsondiff-cli -- --help`.

`--merge` (JSON Merge Patches) needs version 0.13.0 or later. `Unrecognized command or argument '--merge'` means the tool
is older: update it with `dotnet tool update jsondiff-cli` (in a repository this changes the pinned version, so say so) or,
if it is installed globally, ask the user to run `dotnet tool update -g jsondiff-cli`. Do not drop `--merge` or merge by
hand instead.

`jsondiff-cli <command> --help` lists every option; this skill covers what the help does not say.

## 2. Choose the command

| Goal | Command |
| --- | --- |
| Are they equal? How many differences? | `stats left.json right.json` (add `--json` to parse it) |
| What changed, for a human | `diff left.json right.json --changes` (one line per change) |
| What changed, in context | `diff left.json right.json` (unified diff of the pretty-printed files, `-U <n>` context) |
| What changed, to process further | `diff left.json right.json --json` (see `references/output.md`) |
| Turn left into right as a patch | `patch left.json right.json -o change.patch.json` |
| Turn left into right as a JSON Merge Patch | `patch left.json right.json --merge -o change.json` |
| Apply a patch to a file | `apply target.json change.patch.json -o target.json` |
| Apply a JSON Merge Patch to a file | `apply target.json change.json --merge -o target.json` |
| Would a patch apply? | `apply target.json change.patch.json --check` |

For a summary to the user, `diff --changes` is usually the best first call: each line is a location and its values,
e.g. `$.version changed: "1.0.0" → "1.1.0"  (source -3 +2)`. Read `references/output.md` to interpret element
locations like `$.items[id=42]` or `$.tags[2→3]` and the `(source …)` line numbers.

## 3. Exit codes are results, not failures

| Command | `0` | `1` | `2` |
| --- | --- | --- | --- |
| `stats`, `diff`, `patch` | identical | different | error (missing file, invalid JSON, bad option; `patch --merge`: a `null` it cannot set) |
| `apply` | applied | patch does not fit this file (failed `test`, missing path); never with `--merge` | error (malformed patch, I/O) |

Exit code `1` from `diff` is the normal answer "they differ", so don't report it as a failure or retry. In shell
scripts with `set -e`, and in CI, handle `1` explicitly when differences are expected. Errors go to standard error.

## 4. Match rules decide what counts as a difference

Without `--rules`, the CLI silently loads the user's own rules file if it exists
(`%APPDATA%\JsonDiff\MatchRules.json` on Windows, `~/.config/JsonDiff/MatchRules.json` elsewhere; else a
`MatchRules.json` next to the executable). Results then depend on the machine. So:

- Pass `--no-rules` for a plain, reproducible comparison, and always in CI and in scripts you write for others.
- Pass `--rules <file>` when the comparison needs rules; write the file next to the inputs or into the repository.
- Use the user's default rules only when they ask for them ("with my rules").

Write a rules file when plain comparison gives noise the user doesn't care about:

- an array of objects was reordered or had an element inserted, and the elements have an identifier → `ArrayKeys`
- volatile members (timestamps, revision counters, generated ids) → `IgnoreKeys`
- whole array elements to leave out → `IgnoreElements`

```jsonc
{
  "ArrayKeys":      [ { "Key": ["id"] } ],          // pair array objects by their "id"
  "IgnoreKeys":     [ "lastModified" ],             // in every object, at any depth
  "IgnoreElements": [ { "When": { "kind": "temp" } } ]
}
```

Rules match by member name and by the values in the same object, not by location: `"IgnoreKeys": ["generatedAt"]`
ignores that name everywhere. To ignore it in one place only (say `info.generatedAt`), add a `When` on a value that
only that object has, e.g. `{ "When": { "title": "Shop" }, "Keys": ["generatedAt"] }`; there is no JSONPath
selector. Read `references/match-rules.md` for conditions, nested key paths and how rules combine.

Input files may contain comments and trailing commas (appsettings, tsconfig and the like are fine).

Float noise is separate from rules: `-n`/`--compare-numbers` compares numbers (and numeric strings) by value, within
`-t`/`--tolerance` (default `0.0005`). Only `stats` and `diff` take it.

## 5. Patches

`patch` writes an RFC 6902 JSON Patch that turns left into right exactly. It ignores `IgnoreKeys`,
`IgnoreElements` and `--compare-numbers` on purpose, so nothing is lost; of the rules it uses only `ArrayKeys`, which
make the patch smaller (a reordered keyed element becomes one `move`). Identical files give `[]`.

- `--test` puts a `test` of the old value before every `remove` and `replace`, so the patch refuses to apply to a
  file that has drifted. Use it whenever the patch will be applied to a file other than the left one (deployments,
  other environments, later).
- `-o <file>` writes the file as UTF-8 with `\n` line endings. Prefer it to `>`: Windows PowerShell re-encodes
  redirected output as UTF-16.

`apply` takes any RFC 6902 patch (all six operations, from any tool; `-` reads it from standard input).

- It is all or nothing. On exit code `1` nothing was written; the error names the failing operation by index:
  `target.json: patch[0] (test /version): expected "1.0.0", found "1.0.1"`. Report that to the user; do not edit the
  patch or the target to force it through unless they ask.
- To update a file in place, use `-o target.json`. Never `> target.json`: the shell empties the file before
  `apply` reads it. `-o` keeps the target's line endings, indentation and BOM, and leaves it untouched if nothing
  changes. Comments in the target are not kept.
- Without `-o` the patched document goes to standard output.

`apply --merge` takes an RFC 7396 JSON Merge Patch instead: a partial document in which objects merge, `null` removes a
member, and any other value, arrays included, replaces.

- Use `--merge` only when the patch is known to be a merge patch: the user says so, it is for `kubectl patch --type merge`
  or `application/merge-patch+json`. If unsure, ask. Every JSON value is a valid merge patch, so almost any wrong file is
  applied without complaint; only a valid, non-empty JSON Patch is refused (exit code `2`).
- Without `--merge`, an object as the patch is an error that suggests `--merge`. That only means the file is not a JSON
  Patch, not that it is a merge patch, so don't add `--merge` just to get past it.
- A Kubernetes strategic merge patch (the `kubectl patch` default) looks the same but merges some lists; it is not
  supported, and `--merge` would replace those lists.
- It cannot fail on a drifted file, so `--check` says nothing about the target. To see what it changes, write the result
  to another file and compare: `apply target.json change.json --merge -o preview.json`, then
  `diff target.json preview.json --changes --no-rules`.

`patch --merge` writes such a merge patch, as exact as a JSON Patch. Write one only when the user or the receiving API wants
that format; otherwise prefer a JSON Patch, which can express every change and has `--test`.

- It cannot set an object member to `null` (a `null` in an array, or one already there on the left, is fine). If it would
  have to, it exits with `2`, writes nothing and names every such member. Report that and offer `patch` without
  `--merge`; do not drop the `null`s to get past it unless the user agrees.
- `--rules` and `--test` are errors with it. A changed array is in the patch as a whole.
- Identical files give `{}`, or the document itself if it is not an object: check the exit code, not the text.

Typical review-then-deploy flow:

```
jsondiff-cli patch config.json config-new.json --test -o config.patch.json
jsondiff-cli apply deployed/config.json config.patch.json --check
jsondiff-cli apply deployed/config.json config.patch.json -o deployed/config.json
```

## 6. In CI

Pin the tool with a manifest (section 1), run `dotnet tool restore`, and call it as `dotnet jsondiff-cli`. Pass
`--no-rules` or a committed `--rules` file. Both `1` (differs) and `2` (error, e.g. the generated file is missing)
should fail the build, so the exit code can be used directly; `diff --changes` makes the log say what differs. Tell
the user how to accept an intended change (usually: copy the generated file over the snapshot and commit it).

```yaml
- run: dotnet tool restore
- name: Check snapshot
  run: |
    dotnet jsondiff-cli diff snapshots/schema.json generated/schema.json --rules snapshots/schema.rules.json --changes \
      || { code=$?; [ $code -eq 1 ] && echo "::error::schema changed; if intended, copy generated/schema.json to snapshots/"; exit $code; }
```
