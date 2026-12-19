# Reading jsondiff-cli output

## `diff --changes`: one line per change

```
$.version changed: "1.0.0" → "1.1.0"  (source -3 +2)
$.author type changed: object → string "pzychotic"  (source -5 +5)
$.license added: "MIT"  (source -- +18)
$.legacy removed: "remove me"  (source -9 +-)
$.Items[1] removed: {…} (5 members)  (source -5 +-)
```

- The location is JSONPath style: `$` is the root, `.name` a member (`['odd name']` when it is not identifier-like),
  `[3]` an array index.
- `[7→5]`: the same element sits at index 7 on the left and 5 on the right.
- `[id=42]`, `[Type="Door",Name="Door_02"]`: an array element paired by an `ArrayKeys` rule, named by its key values.
  `[Type="Marker",Name="Spawn"][7]` adds the index when several elements share the key.
- `changed` is a different value of the same type; `type changed` a different JSON type (`object → string`);
  `added` only on the right; `removed` only on the left.
- Objects and arrays are summarised as `{…} (5 members)` / `[…] (3 items)`; use `diff` or `--json` to see them.
- `(source -L +R)` gives the line in the left and right file as written: `--` or `-` for the side without the value.
  Use these to point the user at the lines.

## `diff`: unified diff

Line numbers and text are those of the **pretty-printed** files, not the files as written, so a one-line minified
file still diffs line by line. Each `@@ … @@` header is followed by the span in the files as written and the common
location of the hunk's changes, e.g. `@@ -27,3 +27,3 @@ source -14..16 +14..16 $.settings`.

## `stats`

Text: counts of `Modified`, `Type changed`, `Only in left`, `Only in right`, `Total`, and `Hidden by rules` (ignored
members and elements whose sides differ, one each; not part of `Total`, and do not make the files different). With
`--json`:

```json
{ "left": "…", "right": "…", "identical": false,
  "modified": 13, "typeChanged": 0, "leftOnly": 6, "rightOnly": 8, "total": 27, "hidden": 0 }
```

## `diff --json`

```json
{
  "left": "C:\\left.json", "right": "C:\\right.json", "identical": false,
  "summary": { "modified": 1, "typeChanged": 0, "leftOnly": 0, "rightOnly": 0, "total": 1, "hidden": 0 },
  "hunks": [
    {
      "left":  { "start": 27, "count": 3, "sourceFirst": 14, "sourceLast": 16 },
      "right": { "start": 27, "count": 3, "sourceFirst": 14, "sourceLast": 16 },
      "rows": [
        { "left":  { "kind": "modified", "displayLine": 28, "sourceLine": 15, "text": "  \"z\": 2.5" },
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

- To list changes, iterate `hunks[].changes[]`; `message` is the `--changes` line, `path` the display location,
  `segments` the structured path per side.
- `summary.hidden`: as in `stats`. Hidden differences appear only as this count, never as changes.
- A change's `kind`: `modified`, `typeChanged`, `leftOnly`, `rightOnly`. A row side's `kind`: `unchanged`,
  `unmatched` (only on this side), `modified`, `typeChanged`, `ignored`. A row side is `null` where that side has no
  line.
- A change's `left`/`right` is the value for scalars; objects and arrays appear as `{ "kind": "object", "count": 3 }`.
  The side without the value is left out.
- `rows.first`/`rows.last` index into the hunk's `rows`.
- All non-ASCII characters are escaped as `\uXXXX`.
