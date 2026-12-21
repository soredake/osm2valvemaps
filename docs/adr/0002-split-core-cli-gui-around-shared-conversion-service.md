# ADR-0002: Split Core, CLI, and GUI around a shared conversion service

## Status

Accepted

## Date

2026-12-21

## Context

The current solution is a single console project, `OSM_Parser`, with the reusable
pipeline already grouped into `Osm/`, `Geometry/`, `Mapping/`, and `Exporting/`
folders. `Program.cs` still owns argument parsing, format-aware profile defaults,
validation, temp-free file output, progress-free conversion, and exit codes. The
tests call `Program.Run` directly.

Adding a GUI exposes four problems with that structure:

- a GUI project must not drag in console orchestration or duplicate conversion logic;
- expected validation failures are currently thrown as exceptions or formatted only
  for console output, while the GUI needs field-level issues and suggested values;
- the GUI needs progress, cancellation, overwrite checks, and preview data that the
  CLI does not print;
- the GUI should parse a large OSM file once and reuse it while settings change,
  rather than running the CLI as a subprocess and scraping stdout.

## Decision

Reorganize the solution into four projects:

```text
src/Osm2ValveMaps.Core/     class library: Osm, Geometry, Mapping, Exporting, Conversion
src/Osm2ValveMaps.Cli/      console front end; AssemblyName remains osm2valvemaps
src/Osm2ValveMaps.Gui/      Avalonia desktop front end
tests/Osm2ValveMaps.Tests/  core, service, CLI, view-model, and headless UI tests
```

1. **Core** owns every conversion rule and depends only on the .NET base class
   library. It exposes `Load`, `Analyze`, and `Convert` through a conversion service,
   plus immutable request/result/issue records and a UI-agnostic preview read model.
2. **CLI** owns argument parsing, format-aware profile defaults (`.map` uses `hl1`
   and VMF uses `hl2` unless `--profile` is passed), usage/version text, stdout and
   stderr formatting, and exit codes. It builds `ConversionJob` records with the
   resolved options and calls Core. Its invocation name `osm2valvemaps`, flags, output
   naming, and exit behavior stay compatible.
3. **GUI** owns Avalonia views, view models, UI state, platform file pickers, and
   preview rendering. It builds every allowed selected job with one explicit profile
   (VMF only for `hl2`, MAP only for GoldSrc profiles, OBJ for any profile) and calls
   the same conversion service. It never calls exporters or validation helpers
   directly.
4. **Expected validation failures** (world limit exceeded, invalid GoldSrc texture
   name, output exists without overwrite permission) are returned as structured
   `ConversionIssue` records with stable codes, messages, related field, and an
   optional suggested scale. Unexpected IO or malformed-input failures remain
   exceptions caught at the front-end boundary. Both front ends render the same issue
   messages.
5. **Writes are validated and atomic per file.** `Convert` validates every job before
   creating output. Each exporter writes to a temporary sibling file, which is moved
   to the final path only on success. Failure or cancellation deletes the temporary
   file. Overwrite permission is explicit in the request: the CLI enables overwrite
   to preserve current behavior; the GUI enables it only after confirmation.
6. **Porting is behavior-preserving first.** Move existing folders and tests into the
   new projects, introduce the service behind the CLI, and keep all existing tests
   green before adding any GUI code.

The full contract, dependencies, and workflow are described in
[GUI_ARCHITECTURE.md](../GUI_ARCHITECTURE.md).

## Consequences

### Positive

- CLI and GUI cannot drift in geometry, validation, defaults, or exporter behavior
  because there is one implementation of each rule.
- Core stays testable with plain xUnit and has no Avalonia, console, or file-picker
  dependencies.
- The GUI gets structured issues, progress, cancellation, overwrite checks, and
  preview data without parsing CLI text or launching a process.
- Parsed OSM data and rotation-keyed layout can be reused while the user changes
  scale, profile, textures, or WAD.
- A future front end (for example a batch tool) can reuse the same service.

### Negative

- More projects and namespaces add solution and CI configuration work (including
  restore/build/test of the test project).
- Moving files and changing namespaces touches existing tests and release paths;
  this is done as a dedicated refactor before GUI work.
- Atomic temp-file writes require the destination directory to be writable and add
  test cases for cleanup, overwrite refusal, and cancellation.
- Structured issue codes and preview records become part of the internal contract
  between Core and the front ends and need updating when conversion rules change.

### Neutral

- The CLI binary and invocation name remain `osm2valvemaps`; only project and namespace
  names change.
- `Osm2ValveMaps.Gui` refers to Core; Core never refers to the GUI. Shared UI types
  are deliberately not introduced for an application this small.

## Alternatives Considered

### Have the GUI invoke the CLI as a subprocess

- Pros: no core refactor; the CLI already produces files.
- Cons: no structured issues or progress, fragile stdout parsing, a console window
  can appear on Windows, preview data is unavailable, cancellation kills the process
  and can leave partial files, and flag parsing must be duplicated.
- Rejected: it treats the UI as a launcher and prevents the live preview and
  validation feedback the GUI needs.

### Add Avalonia UI to the existing `OSM_Parser` project

- Pros: no new projects or namespaces; quickest first window.
- Cons: couples the CLI executable to desktop UI packages, bloats the CLI build and
  release archive, and makes unit-testing UI concerns against console entry points
  awkward.
- Rejected: a separate Core library is the smallest boundary that keeps the CLI
  lean and testable.

### Duplicate conversion/validation logic in the GUI

- Pros: no service contract to design.
- Cons: two copies of world limits, texture checks, shell math, defaults, and output
  paths will drift; fixing a bug twice is error-prone.
- Rejected: shared Core is the whole point of the split.

### Use a mediator/CQRS/DI framework inside Core

- Pros: familiar patterns in large applications; extensible for many handlers.
- Cons: only two front ends and a handful of operations exist; a container and
  dispatcher add indirection without reducing concepts.
- Rejected: a plain service and constructor composition root are enough. A DI
  container can be added later if the application composition grows.

### Keep the `OSM_Parser` project name for Core

- Pros: no rename in paths or namespaces.
- Cons: the name describes only one step of the pipeline, while the project also
  contains geometry, mapping, exporters, and conversion orchestration.
- Rejected: rename once during the dedicated refactor so the architecture matches
  product terminology. CLI behavior is unaffected.

## References

- [Desktop GUI architecture](../GUI_ARCHITECTURE.md)
- [ADR-0001: Use Avalonia for the desktop GUI](0001-use-avalonia-for-desktop-gui.md)
- [ADR-0003: MVVM, background conversion, and a read-only preview in v1](0003-mvvm-background-conversion-and-preview.md)
- [README: CLI usage and profiles](../../README.md)
