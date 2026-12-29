---
layout: default
title: Changelog
---

# Changelog

All notable changes to JsonDiff are documented in this file.

## v0.13.0 - 2026-12-29

### User-Visible Changes

- CLI: `patch --merge` writes an RFC 7396 JSON Merge Patch that turns the left file into the right one
- CLI: `apply --merge` applies an RFC 7396 JSON Merge Patch
- App: patch review also takes RFC 7396 JSON Merge Patches, told apart from JSON Patches by their shape
- Skills: `jsondiff-cli` agent skill covers writing and applying JSON Merge Patches, which need v0.13.0 or later

### Internal Changes

- Core: `JsonMergePatchApplier` applies the merge patch
- Core: `JsonMergePatchBuilder` builds the merge patch
- Tests: RFC 7396 Appendix A examples

## v0.12.0 - 2026-12-20

### Internal Changes

- Core: marked trimmable and AOT-compatible; the DLL carries `IsTrimmable` and `IsAotCompatible` metadata
- CLI: marked trimmable and AOT-compatible; the `--json` output of `stats` and `diff` is built from `JsonNode`
- CI: a native AOT publish of the CLI fails on any trim or AOT warning
- Build: every DLL carries the `RepositoryUrl` metadata, not only the CLI

## v0.11.1 - 2026-12-19

### User-Visible Changes

- App: the status bar shows how many differences the ignore rules hide
- CLI: `stats` and `diff` report how many differences the ignore rules hide
- CLI: the package README covers the rules format and the `--changes` notation
- Skills: `jsondiff-cli` agent skill teaches AI coding agents to use the CLI
- Website: `llms.txt`, an index of the docs for language models

### Internal Changes

- Core: `DiffSummary.Hidden` counts the ignored members and elements whose sides differ

## v0.11.0 - 2026-12-18

### User-Visible Changes

- CLI: `patch` command writes an RFC 6902 JSON Patch
- CLI: `apply` command applies an RFC 6902 JSON Patch to a file, all or nothing
- App: review an RFC 6902 JSON Patch as a diff of the left file and the patched result

### Internal Changes

- Core: `JsonPatchBuilder` builds the patch
- Core: `JsonPatchApplier` applies the patch
- Core: `JsonTextStyle`, moved from the CLI
- Tests: apply patch with JsonPatch.Net to samples, focused cases and random document pairs
- Tests: RFC 6902 Appendix A examples and random patches checked against JsonPatch.Net

## v0.10.1 - 2026-12-17

### User-Visible Changes

- App and CLI: debug info is embedded in the DLLs

### Internal Changes

- Release builds on GitHub Actions are deterministic (`ContinuousIntegrationBuild`)

## v0.10.0 - 2026-12-16

### User-Visible Changes

- CLI: available as the dotnet tool `jsondiff-cli` on nuget.org for Windows, Linux and macOS: `dotnet tool install -g jsondiff-cli`
- App and CLI: start on newer major .NET runtimes when .NET 10 is not installed
- CLI: `--rules` help names the default rules location on every OS
- README: installation section for the ZIP and the dotnet tool

### Internal Changes

- Core and CLI tests moved to `JsonDiff.Core.Tests`, which CI also runs on Linux and macOS
- Release workflow packs the tool and pushes it to nuget.org via Trusted Publishing

### Dependency Updates

- Bumped Microsoft.NET.Test.Sdk from 18.12.0 to 18.13.0
- Bumped NUnit3TestAdapter from 6.3.1 to 6.4.0
- Bumped System.CommandLine from 3.0.0 to 3.0.1

## v0.9.1 - 2026-12-09

### User-Visible Changes

- CLI: `jsondiff-cli --help` points to `jsondiff-cli <command> --help`, which lists the options of each command
- CLI: help shows the `--tolerance` default like the `--context` one, and names the `--rules` value `<file>`
- Updated README

### Internal Changes

- CLI: runs in the invariant culture, like the GUI
- Added more tests

### Dependency Updates

- Bumped NUnit3TestAdapter from 6.3.1 to 6.4.0

## v0.9.0 - 2026-12-01

First pre-release.

---

[← Back to Home](./) · [Screenshots](Screenshots) · [GitHub Repository](https://github.com/pzychotic/JsonDiff) · [Releases](https://github.com/pzychotic/JsonDiff/releases)
