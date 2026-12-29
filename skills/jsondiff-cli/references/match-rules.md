# Match rules

A rules file is JSON with comments and trailing commas allowed. All three sections are optional.

```jsonc
{
  "ArrayKeys": [
    // Sensors and cameras carry their id in a nested field: { "Type": "Sensor", "Fields": [ { "Name": "Id", "Value": "s1" } ] }
    { "When": { "Type": ["Sensor", "Camera"] }, "Key": ["Type", "Fields[Name=Id].Value"] },
    // Exists only once.
    { "When": { "Type": "Clock" }, "Key": ["Type"] },
    // Everything else that has a Type or a Name.
    { "Key": ["Type", "Name"] }
  ],
  "IgnoreKeys": [
    "Timestamp",                                              // in every object, at any depth
    { "When": { "Type": "Sensor" }, "Keys": ["Revision"] }    // only in objects where When holds
  ],
  "IgnoreElements": [
    { "When": { "Type": "Scratch" } }                         // whole array elements, at any depth
  ]
}
```

## `ArrayKeys`: pair array objects by identity

Without it, array elements are aligned by content like lines in a text diff; a reordered list or one inserted element
then shows up as many changes. With a key, elements with equal key values are paired wherever they are, and a change
inside an element is reported on that element.

- `Key`: paths to the values that identify an object. Objects with equal values are paired; several with the same key
  are paired in order of appearance.
- `When` (optional): conditions that must all hold for the rule to apply. A rule without `When` applies to objects
  that have at least one of its key values.
- For each object the first rule that applies wins, so put specific rules before general ones.
- Rules apply to arrays at any depth; there is no per-array path. Use `When` to tell element types apart.

## `IgnoreKeys`: members that never count

Each entry is either a property name, ignored in every object at any depth, or `{ "When": …, "Keys": [ … ] }` to
ignore the names only in objects where `When` holds.

## `IgnoreElements`: array elements that never count

Each entry is `{ "When": … }` (required). Matching elements keep their place but are left out of the comparison;
elements paired by `ArrayKeys` are ignored when either one is.

## Paths and conditions

- A path is property names separated by dots: `Meta.Id`.
- `[field=value]` after an array property selects the element whose `field` is the string `value`:
  `Fields[Name=Id].Value`.
- A condition is `path: value` or `path: [alternatives]`: `{ "Type": "Door" }`, `{ "Type": ["Sensor", "Camera"] }`.

## Effect per command

- `stats`, `diff`: all rules.
- `patch`: only `ArrayKeys` (to make the patch smaller); ignore rules never apply, so the patch is exact.
  With `--merge` none apply, and `--rules` is an error.
- `apply`: none.

## Where rules come from

`--rules <file>` uses that file; `--no-rules` uses none. Without either, the CLI reads the user's own
`MatchRules.json` from `%APPDATA%\JsonDiff` (Windows) or `~/.config/JsonDiff` (Linux, macOS), else one next to the
executable, if present. Rules select by member name and object values, never by JSONPath location. Ignored
content is still shown in `diff` (row kind `ignored`) but never counts as a difference.
