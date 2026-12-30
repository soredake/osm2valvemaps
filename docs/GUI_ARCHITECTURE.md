# Desktop GUI architecture

**Status:** Accepted and implemented · **Date:** 2026-12-21

The GUI is a cross-platform desktop front end for the converter described in the
[README](../README.md). It wraps the same conversion pipeline as the `osm2valvemaps` CLI
in an Avalonia application and adds a read-only map preview, structured validation
feedback, progress reporting, and cancellation.

Decisions are recorded separately:

- [ADR-0001: Use Avalonia for the desktop GUI](adr/0001-use-avalonia-for-desktop-gui.md)
- [ADR-0002: Split Core, CLI, and GUI around a shared conversion service](adr/0002-split-core-cli-gui-around-shared-conversion-service.md)
- [ADR-0003: Use MVVM, background conversion, and a read-only custom-drawn preview in v1](adr/0003-mvvm-background-conversion-and-preview.md)

## Requirements

### Functional (v1)

| ID | Requirement | Notes |
| --- | --- | --- |
| F1 | Open one `.osm` file from a native file picker. | Drag-and-drop is optional. Load off the UI thread. |
| F2 | Show what was loaded: OSM version, bounds, node/building counts, skipped buildings, derived bounds, and parser warnings. | Reuses the warnings produced by `OsmReader`. |
| F3 | Configure export: formats (VMF, MAP, OBJ), profile (`hl1`, `cs16`, `sven`, `xash`, `hl2`), scale, rotation, WAD value, and material overrides. | The GUI uses one explicit profile; VMF is offered only for `hl2` (Source), MAP only for GoldSrc profiles, and OBJ for any profile. |
| F4 | Preview the projected buildings, computed shell, player spawn, and light position in a pan/zoom 2D viewport. | Read-only; no editing or 3D rendering. |
| F5 | Validate before writing: profile world limits, GoldSrc texture-name rules, material overrides, and output paths. | Show errors inline; a world-limit error offers the suggested scale. |
| F6 | Export selected formats to an output directory, with progress and cancellation. | Default output directory is the input file's directory. Ask before overwriting existing files. |
| F7 | Report per-file results (path and summary) and keep the full warning list accessible after export. | A failed or cancelled run cleans up temporary files. |
| F8 | Keep CLI behavior and conversion semantics unchanged. | CLI flags, `osm2valvemaps` invocation name, format-aware profile defaults, output naming, and exit codes stay compatible. |
| F9 | Optionally compile the exported MAP/VMF with the selected profile's compiler toolchain. | Compiler tools, game directory, BSP output directory, VIS, and RAD settings are configurable and persisted. |
| F10 | Launch the newest compiled BSP in its target game. | Pass the BSP basename with `+map`; find common Steam installs by profile, allow common-folder/game-folder/executable overrides, and show launch errors in the issues panel. |
| F11 | Download map data from inside the GUI with **Get Map Data**. | Search a place (Nominatim), adjust the bounding box or radius, then download OpenStreetMap data (`.osm` via Overpass) and/or Overture Buildings (`.overture.geojson` via Overture PMTiles vector tiles) to a chosen folder. |
| F12 | Use Overture Buildings downloaded or picked in the GUI. | The chosen file is persisted in settings, applied automatically when an OSM map loads, and can be cleared to restore the base map before enrichment. |

### Out of scope for v1

- Editing OSM data, map geometry, or entities.
- Editing WAD files, editing map geometry/entities, or replacing a full map editor.
- Terrain elevation, photorealistic rendering, or a replacement for Hammer, J.A.C.K., or TrenchBroom. A lightweight building-only axonometric preview is available as an optional mode; the 2D view remains the default for large maps.
- Projects, batch conversion queues, or multi-document tabs.
- Telemetry, automatic update checks, or online services other than the explicit **Get Map Data** download.

### Accepted scope decisions

1. The GUI remains read-only for map geometry and entities; it provides preview, export, optional compilation, and game launch, but no 3D editor.
2. A single explicit profile selector (initially `hl2`, matching the default VMF export) applies to all selected formats allowed by that profile.
3. Windows and Linux desktop builds are the first packaging targets. The code stays cross-platform; macOS packaging and signing can follow.
4. One input map and one conversion at a time is sufficient. The latest compiled BSP can be launched in the matching target game.
5. Network access is user-initiated only. **Get Map Data** contacts Nominatim, Overpass, Overture Maps release metadata, and Overture PMTiles over HTTPS when the user searches or starts a download (see [ADR-0004](adr/0004-in-app-map-data-acquisition.md)). No telemetry or background network traffic is added.

### Non-functional requirements

| Area | Requirement |
| --- | --- |
| Platforms | Windows 10/11 x64, Linux x64 (X11/Wayland), and macOS x64/arm64 from one codebase. Exact minimum OS versions are set when packaging starts. |
| Performance | Keep the UI responsive during load, analysis, and export. The `testdata/ny_manhattan1.osm` fixture (8,425 buildings; about 3.4 s for a CLI MAP export at `--scale 0.095`) is the baseline performance workload. Target interactive pan/zoom on that fixture and under 500 MB working memory on development hardware. |
| Responsiveness | All parsing, projection/partitioning, validation, and file IO run outside the UI thread. Cancellation is observed between phases and between buildings or formats; the UI acknowledges a cancel request immediately. |
| Reliability | Validation errors never create output files. Each output is written to a temporary sibling file and moved into place only after it succeeds. Failures and cancellation remove temporary files and leave existing outputs untouched. |
| Security and privacy | Local and offline for conversion: no telemetry and no network calls except user-initiated **Get Map Data** searches and downloads over HTTPS. Downloaded OSM XML and Overture data remain untrusted input: OSM XML is parsed with DTD processing prohibited and no external resolver, and Overture features are validated while applying height/footprint enrichment. File paths go through .NET path APIs, downloads are written to temporary siblings and moved into place, and material/WAD values stay validated by the core. Compiler invocation remains the only subprocess execution. |
| Accessibility | Keyboard-reachable controls, visible focus, screen-reader names on inputs and the preview, high-contrast theme support, and status conveyed by text or icons as well as colour. |
| Maintainability | Core has no UI dependencies; CLI and GUI call the same conversion service. View models are unit-tested without a display. Existing core and CLI tests remain green. |
| Availability and scale | Single-user desktop tool with no server, database, or concurrent-user target. |

## System architecture

```mermaid
flowchart LR
    subgraph GUI["Osm2ValveMaps.Gui (Avalonia desktop)"]
        Views["Views and controls<br/>MainWindow, panels, MapPreviewControl"]
        VMs["ViewModels<br/>MainWindow, Settings, Preview, Outputs"]
        Views <-->|"bindings and commands"| VMs
    end

    subgraph CLI["Osm2ValveMaps.Cli"]
        Args["Argument parsing and text output"]
    end

    subgraph Core["Osm2ValveMaps.Core"]
        Service["ConversionService<br/>Load, Analyze, Convert"]
        Osm["Osm<br/>reader, models, measurements"]
        Geometry["Geometry<br/>Vec3, Polygon, ConvexPartitioner"]
        Mapping["Mapping<br/>projection, layout, shell, options"]
        Exporting["Exporting<br/>OBJ, VMF, MAP"]
        Service --> Osm
        Service --> Mapping
        Service --> Exporting
        Mapping --> Geometry
        Exporting --> Geometry
    end

    Files["Local .osm, .wad reference text,<br/>and output files"]
    VMs -->|"Analyze / Convert via Task.Run<br/>IProgress and CancellationToken"| Service
    Args --> Service
    Service <--> Files
```

### Project boundaries

| Project | Responsibility | Depends on | Must not contain |
| --- | --- | --- | --- |
| `Osm2ValveMaps.Core` | OSM parsing, geometry and partitioning, projection/layout, shell and validation, exporters, conversion service, preview read model. | .NET base class library only. | Avalonia types, view models, console formatting, argument parsing. |
| `Osm2ValveMaps.Cli` | Argument parsing, format-aware defaults, usage/version text, stdout/stderr formatting, exit codes. | Core. | Conversion, validation, or file-writing logic. |
| `Osm2ValveMaps.Gui` | Avalonia views and controls, view models, UI state, file pickers, map preview rendering, composition root. | Core, Avalonia, CommunityToolkit.Mvvm. | Duplicate validation rules, direct exporter calls, conversion logic. |
| `Osm2ValveMaps.Tests` | Existing core/exporter/CLI tests, service tests, view-model tests, Avalonia headless smoke test. | Core, Cli, Gui (test project only). | Production behavior. |

Target layout:

```text
src/
  Osm2ValveMaps.Core/
    Conversion/
    Exporting/
    Geometry/
    Mapping/
    Osm/
  Osm2ValveMaps.Cli/          # AssemblyName remains osm2valvemaps
  Osm2ValveMaps.Gui/
    Assets/
    Controls/
    Services/
    ViewModels/
    Views/
tests/
  Osm2ValveMaps.Tests/
```

The move from the current `OSM_Parser/` project is a behavior-preserving refactor. The
CLI keeps its binary name `osm2valvemaps`, flags, output names, and exit-code behavior.

### Conversion service contract

The service is the only entry point the CLI and GUI use. Names may be adjusted
during implementation, but these capabilities and guarantees are the contract:

```csharp
namespace Osm2ValveMaps.Core.Conversion;

public enum ExportFormat { Vmf, Map, Obj }

public sealed record ConversionJob(ExportFormat Format, MapOptions Options, string OutputPath);

public sealed record ConversionRequest(IReadOnlyList<ConversionJob> Jobs, bool OverwriteExisting);

public enum IssueSeverity { Info, Warning, Error }

public sealed record ConversionIssue(
    IssueSeverity Severity,
    string Code,
    string Message,
    string? Field = null,
    double? SuggestedScale = null);

public interface IConversionService
{
    // Parse once. The result keeps the OsmMap, source summary, and parser warnings.
    LoadedMap Load(string inputPath, CancellationToken ct = default,
        IProgress<ConversionProgress>? progress = null);

    // Layout + preview + validation for the currently selected settings. No files written.
    ConversionAnalysis Analyze(LoadedMap map, MapOptions options, CancellationToken ct = default,
        IProgress<ConversionProgress>? progress = null);

    // Validate every job, then write selected formats. Returns files written and issues.
    ConversionResult Convert(LoadedMap map, ConversionRequest request, CancellationToken ct = default,
        IProgress<ConversionProgress>? progress = null);
}
```

Behavioral requirements of the service:

- **Parsed document reuse:** `Load` parses and validates the OSM XML once. Changing
  profile, scale, WAD, or materials reuses the `LoadedMap`. Layout is cached by
  document and rotation so only rotation or file changes trigger partitioning again.
- **Structured validation:** expected failures such as exceeding a profile's world
  limit, invalid GoldSrc texture names, missing nodes, or an existing output file
  (when overwrite is not allowed) are returned as `ConversionIssue` values. They are
  not inferred from exception text. Exceptions remain for unexpected IO or parser
  failures. CLI prints issue messages in its existing style; GUI binds issues to
  fields and shows the suggested scale as an action.
- **Preview read model:** `ConversionAnalysis` exposes a `ConversionPreview` in local
  real-world metres: building footprints and parts, heights, shell boxes, spawn
  point, light point, and bounds. Core converts from map units internally so the
  viewport never duplicates scale logic. Core references no Avalonia types.
- **Format-aware options:** each `ConversionJob` carries its own `MapOptions`.
  The CLI builds jobs with its existing defaults (MAP uses `hl1`, VMF uses `hl2`
  unless a profile is given). The GUI builds every selected job with the single
  profile chosen in its settings panel.
- **Prevalidate everything before writing:** all jobs are checked before the first
  file is created. A validation error leaves no new outputs.
- **Per-file atomic writes:** exporters write to a temporary sibling file in the
  destination directory. On success it replaces the target (or fails if overwrite
  is not allowed and the target exists); on failure or cancellation the temporary
  file is deleted. Files already completed before a later job fails remain valid and
  are reported in the result.
- **Progress and cancellation:** each phase (`Loading`, `Partitioning`, `Validating`,
  `Exporting`) reports progress; export also reports format and item counts where
  available. Cancellation is checked between phases, between buildings, and between
  output formats.

### Conversion flow

1. **Open:** the view model asks the platform file picker for an `.osm` file. It
   starts a cancellable background `Load`; the UI enters `Loading`. Users can also
   open **Get Map Data** to search a place and download `.osm` and/or Overture
   Buildings files in-app; downloaded `.osm` files flow into this same Open path,
   while Overture files are applied after the OSM load.
2. **Loaded:** summary, warnings, and skipped-building count populate the input
   panel. Settings controls become available.
3. **Analyze:** any change to profile, scale, rotation, WAD, or materials cancels the
   previous analysis, debounces briefly (about 250 ms), and runs `Analyze` in the
   background. Frequent rotation or slider changes never block input.
4. **Preview and validation:** the map preview and issue list update when analysis
   completes. Errors disable Export; limit errors offer the suggested scale.
5. **Export:** the user confirms output paths and overwrite. The view model starts
   `Convert` in the background and shows phase progress plus Cancel.
6. **Result:** per-file summaries and warnings are shown. Cancellation or failure
   keeps the previous outputs intact and reports what was written, if anything.

## GUI design

### Views and controls

- **Main window:** toolbar with Open, Get Map Data, output directory, Export, and Cancel; a settings
  sidebar; the map preview in the centre; a lower/right panel for input summary,
  issues, and output results. No modal conversion loop; all long work is observable
  from the main window.
- **Settings panel:** format checkboxes (VMF, MAP, OBJ), profile selector, scale and
  rotation inputs, WAD text field, collapsible material overrides, output directory.
  VMF is enabled only for `hl2` (Source); MAP is enabled only for GoldSrc profiles;
  OBJ is always available. Switching profile family unchecks the incompatible format
  and selects the family's primary format. Controls are disabled while exporting and
  validated with clear inline messages.
- **Map preview control:** custom Avalonia control, pan by drag, zoom with wheel
  around the pointer, Fit button. Draws grid/scale, outer shell, clear inner area,
  building footprints (optionally shaded by height), spawn marker, and light marker,
  with a legend. A scale bar keeps real-world size legible at any zoom.
- **Issues and results:** warnings list (first items visible, full list scrollable),
  errors linked to the field they concern, and per-format export results with paths
  and counts.

### View models and state

- MVVM using `CommunityToolkit.Mvvm` source generators (`ObservableObject`,
  `[ObservableProperty]`, `[RelayCommand]`). Code-behind in views is limited to
  view-only behaviour such as pointer capture and focus handling.
- A simple composition root in `App.axaml.cs` creates `ConversionService`, view
  models, and the main window by constructor injection. A DI container is not needed
  for this size of application and can be added if the composition grows.
- `MainWindowViewModel` owns the workflow state:
  `Empty`, `Loading`, `Ready`, `Analyzing`, `Exporting`, `Completed`, `Failed`,
  `Cancelled`. It holds one active operation cancellation source; starting a new
  analysis or export cancels the previous operation. Commands expose
  `CanExecute` according to state (for example, Export requires a loaded map, at
  least one format, no validation errors, and no export in progress).
- Settings and preview state live in child view models. Conversion options are built
  only from view-model values into immutable Core `MapOptions`; view models never
  pass UI controls or Avalonia types into Core.
- File pickers use Avalonia `TopLevel.StorageProvider`. GUI file work uses full
  paths from the platform picker; nothing is constructed by string replacement of
  extensions.

### Threading rules

- Core APIs are synchronous, stateless CPU/IO operations that accept
  `CancellationToken` and optional `IProgress<T>`. The GUI calls them inside
  `Task.Run`; the CLI calls them directly.
- Progress objects are created on the UI thread so callbacks resume there. Only the
  UI thread mutates observable collections and bound properties. Worker code returns
  plain Core records.
- Analysis requests are debounced and superseded requests are cancelled. Export is
  never started until the analyses for the selected settings have no errors.
- A progress report is emitted per phase and at coarse intervals (for example, every
  few hundred buildings or exported faces) so progress reporting never dominates
  conversion time.

### Map preview rendering

- `MapPreviewControl` derives from Avalonia `Control` and overrides `Render` with a
  `DrawingContext`. The viewport is a pan/zoom transform applied through
  `DrawingContext.PushTransform`; pointer input updates only the viewport state.
- Drawing uses projected building footprints, not the convex output parts, unless a
  debug toggle is enabled. The scene converts Core's local-metre preview data to
  screen coordinates; Core remains the single source of truth for coordinates,
  scale, shell bounds, and marker positions.
- Geometry is built once per analysis into cached immutable structures. Each render
  culls buildings by viewport bounds and draws only visible footprints. If profiling
  shows pan/zoom below the target frame rate on the Manhattan fixture, cache the
  current scene to a `RenderTargetBitmap` during gestures; direct SkiaSharp drawing is
  a later option if that is still insufficient.
- Preview is deliberately 2D and read-only in v1. The 3D result, texture mapping, and
  brush editing belong to editors, not this tool.

## Quality and delivery

### Testing

- **Core and CLI:** keep the existing 104 tests green. Add tests for
  `ConversionService`: load-once/reuse, structured limit and texture issues,
  suggested scale, validation-before-write, atomic write and cleanup on failure and
  cancellation, overwrite refusal, per-job explicit profile behavior, and preview
  coordinate conversion.
- **View models:** plain xUnit tests with a fake `IConversionService` verify command
  enablement, state transitions, settings validation, cancellation of superseded
  analysis, progress updates, warning/error presentation, overwrite confirmation,
  and result formatting.
- **UI smoke:** an Avalonia headless test (`Avalonia.Headless.XUnit`) constructs the
  app/main window, loads a small fixture, and completes a conversion without a
  display. This catches XAML/resource/binding startup errors on CI.
- **Manual verification:** run the GUI on Windows at minimum for each UI slice; check
  Linux/macOS when packaging is added. Measure startup, Manhattan fixture conversion,
  preview interaction, and memory against the NFR targets.

### CI and packaging

- The solution includes the GUI project. CI restores, builds, and runs headless
  tests on the existing Linux and Windows matrix; the CLI build/publish/smoke steps
  and manual release workflow continue to ship `osm2valvemaps` archives unchanged.
- Add GUI publish profiles per runtime identifier (`win-x64`, `linux-x64`,
  `osx-x64`, `osx-arm64`) as a follow-up release slice. The GUI is self-contained so
  users do not need a separate .NET installation.
- Packaging differences are handled where they belong: Windows executable/zip,
  Linux tar.gz with executable permissions, macOS `.app` bundle. Code signing and
  notarization are release-hardening tasks, not prerequisites for development builds.
- Avalonia, CommunityToolkit.Mvvm, and headless test packages are the only planned
  new dependencies. Dependabot continues to update NuGet and action pins; review
  each dependency change against its changelog and the test suite.

## Risks and mitigations

| Risk | Impact | Mitigation |
| --- | --- | --- |
| UI thread stalls on large maps | Frozen window, duplicated clicks, lost work | All core work in background; single active-operation cancellation; progress throttling; performance test on the Manhattan fixture. |
| Conversion behavior drifts between CLI and GUI | Same input gives different maps or validation results | Both front ends call `ConversionService`; no exporters or validation in GUI/CLI; service and exporter tests cover shared behavior. |
| Preview becomes slow with thousands of footprints | Poor pan/zoom responsiveness | Draw footprints only, cull to viewport, cache scene geometry, benchmark 8.4k buildings before adding more layers; use `RenderTargetBitmap` or SkiaSharp only if measurements require it. |
| Avalonia ecosystem lacks a desired control or behaves differently per OS | UI rework or platform bugs | Use built-in controls for v1 (lists, text boxes, combo boxes, custom preview); validate any third-party control with a small proof of concept before adopting it; headless tests plus manual OS checks. |
| Cross-platform file paths, fonts, and dialogs differ | Failing exports or unreadable UI on Linux/macOS | Use `StorageProvider` and .NET path APIs, invariant formatting in Core, a bundled UI font, CI on Linux and Windows, and manual macOS checks before publishing it. |
| Cancellation leaves partial files or confusing state | Corrupt outputs or lost trust | Temp-file writes with cleanup; complete files validated first; state machine and service tests simulate cancel during load, analysis, and export. |
| Scope creep into a full map editor | Delayed release and architecture bloat | Keep v1 read-only and single-document; editing and 3D require a new ADR and separate design. |
| Malformed or untrusted OSM input crashes the GUI | Data loss or poor security posture | Existing secure XML reader and tests; catch parser/IO exceptions at the service boundary; present actionable errors instead of terminating the app. |
| Packaging and signing cost on three platforms | Release delays | Separate the core GUI slice from release hardening; ship unsigned development artifacts first and add signing/notarization per platform when distribution starts. |

## Delivery slices

1. **Extract Core and CLI.** Move existing modules into `Osm2ValveMaps.Core`,
   introduce `ConversionService` load/analyze/convert, port the CLI to it, and add
   service tests for validation, atomic writes, and the existing tests. No
   behavior change. **Implemented.**
2. **Avalonia shell and export workflow.** Create the GUI project, main window,
   settings panel, file pickers, background load/analyze/export, progress, cancel,
   warnings, overwrite confirmation, and headless smoke test. **Implemented.**
3. **Map preview and validation UX.** Add the Core preview read model, custom-drawn
   viewport with pan/zoom/fit, shell/buildings/spawn/light markers, suggested-scale
   action, and view-model tests for the full state machine. **Implemented.**
4. **Packaging and release hardening.** Add GUI publish profiles, artifact names,
   multi-OS CI/headless tests, and platform packaging/signing follow-ups; update the
   README and accept the ADRs once reviewed. **Implemented for Windows and Linux;
   macOS packaging and signing remain a follow-up.**

## Resolved review decisions

1. v1 is limited to exporter controls, validation, and a read-only 2D preview; it has
   no editing or 3D view.
2. The GUI starts with profile `hl2` and VMF selected, and applies that single explicit
   profile to every allowed selected format. VMF is limited to `hl2` (Source), MAP to
   GoldSrc profiles, and OBJ is available for any profile. The GUI does not reproduce
   the CLI's format-aware defaults.
3. Windows and Linux are the first packaged targets. macOS packaging and signing are
   deferred while the code stays cross-platform.
4. Existing files prompt for confirmation before export. The dialog offers a
   **Remember my choice** option, and Settings can reset the remembered choice. Output
   defaults to the input file's directory.
5. After compilation, **Launch map** starts the newest BSP with the target game's
   `+map` command. Steam `common` and executable paths are editable. Xash3D uses the
   configured game directory for its `-game` argument and working directory; the
   executable can be overridden because Xash3D is installed separately from Steam.
   Exported map names are folded to ASCII by `MapNaming` before any file is written so
   the BSP basename is always launchable; the original input name is kept in the
   `.map` and `.obj` headers, and launch still refuses an older non-ASCII BSP with a
   message naming the re-export it would produce.
