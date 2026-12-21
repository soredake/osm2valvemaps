# ADR-0003: Use MVVM, background conversion, and a read-only custom-drawn preview in v1

## Status

Accepted

## Date

2026-12-21

## Context

The GUI must stay usable while parsing, partitioning, validating, and exporting
OpenStreetMap data. The `ny_manhattan1.osm` fixture has 8,425 buildings and takes
about 3.4 seconds for a CLI `.map` export at `--scale 0.095`; larger files and VMF
exports can take longer. Doing that work on the UI thread would freeze the window,
prevent cancellation, and make the preview feel broken.

The GUI also needs a way to inspect the result before exporting: building
footprints, the computed shell, the player spawn, and the light position. The
converter produces geometry, not brush-edited or textured maps, so a full 3D view or
an embedded map editor would be a different product.

Avalonia supports XAML-like views, commands, and data binding via AXAML, and its
custom control rendering can draw 2D scenes without a browser or 3D engine.

## Decision

1. **Use MVVM with `CommunityToolkit.Mvvm`.** Views bind to view models using
   generated observable properties and commands. Code-behind is limited to view-only
   behaviour (pointer capture, focus, and adorner interactions). View models own
   workflow state and are tested without a display. Compose objects in
   `App.axaml.cs` by constructor injection; do not introduce a DI container yet.

2. **Run all Core work in the background with explicit state and cancellation.**
   Core exposes synchronous, stateless operations taking `CancellationToken` and
   optional `IProgress<ConversionProgress>`. The GUI wraps `Load`, `Analyze`, and
   `Convert` in `Task.Run` and updates bound state only on the UI thread. The main
   view model holds one active cancellation source; a new analysis cancels and
   supersedes the previous one, debounced by about 250 ms for slider/text edits.
   Exports show phase progress, can be cancelled between phases/buildings/formats,
   and report per-file results. Progress callbacks are coalesced so they never
   dominate conversion time.

3. **Use a read-only 2D preview drawn by a custom Avalonia control in v1.**
   `MapPreviewControl : Control` overrides `Render(DrawingContext)` and draws a
   top-down scene from Core's `ConversionPreview` data in local metres: shell
   footprint, clear area, building footprints (optionally shaded by height), spawn
   and light markers, grid/scale bar, and legend. The control supports pan, wheel
   zoom around the pointer, and Fit. It culls buildings by viewport bounds and caches
   geometry per analysis. If profiling shows that drawing is too slow during pan/zoom,
   cache the scene to a `RenderTargetBitmap`; direct SkiaSharp drawing is a later
   option only if measurements still require it. Core exposes no Avalonia types.

4. **Use one explicit profile in the GUI.** A single profile selector
   (`hl1`, `cs16`, `sven`, `xash`, `hl2`, starting at `hl2` to match the CLI's default
   VMF export) applies to every allowed format and to the preview and validation.
   Engine-appropriate formats are enforced: VMF is offered only for `hl2` (Source),
   MAP (Valve 220) only for GoldSrc profiles, and OBJ for any profile; switching
   profile family swaps an incompatible format for the family's primary format.
   The CLI keeps its format-aware defaults (`.map` uses `hl1`, VMF uses `hl2` unless
   `--profile` is given). The GUI does not offer an ambiguous "Auto" mode where the
   preview would have two different shells.

5. **Make expected failures part of the UI state.** Validation issues are shown
   inline and in a list; a world-limit issue includes an "Apply suggested scale"
   action. Export is disabled while errors exist or work is running. Before export,
   show output paths and ask for confirmation when any target already exists. The
   Core service handles temp-file cleanup; the view model reflects success, partial
   results, cancellation, or failure.

6. **Keep v1 scoped to conversion and inspection.** No 3D viewport, geometry/texture
   editing, WAD editing, or built-in map compiling. Those capabilities would require
   a separate design and ADR.

## Consequences

### Positive

- The window stays responsive on large maps; users can cancel or change settings
  without waiting for a stalled export.
- State transitions and command rules are deterministic and unit-testable through
  view models; headless tests catch startup/XAML regressions in CI.
- The preview has no browser, WebGL, or 3D engine dependency and shares exact core
  math for shell and marker positions.
- Structured validation issues replace brittle exception-message parsing and give
  actionable feedback such as a suggested scale.
- The explicit GUI profile removes the mismatch between preview shell and selected
  output profile.

### Negative

- MVVM and async state add more code and ceremony than a small synchronous
  code-behind window; the testability and responsiveness justify it.
- Pan/zoom pointer handling and custom drawing live in the view, so a small amount
  of code-behind or control logic is unavoidable and should be kept isolated.
- Drawing thousands of polygons may need culling, geometry caching, or a bitmap
  cache; those optimizations are deferred until profiling proves a need.
- A read-only 2D preview cannot show textures, 3D brush shapes, or final lighting;
  users still verify those in a map editor/compiler.

### Neutral

- Core APIs are synchronous rather than async; callers choose whether to offload
  them. This keeps Core context-free and easy to test while CLI remains synchronous.
- The preview scene is derived data. It can be recomputed from the analysis cache
  and is not persisted.

## Alternatives Considered

### Synchronous conversion calls on the UI thread

- Pros: simplest code and no cancellation plumbing.
- Cons: freezes the window for seconds on the baseline fixture and much longer on
  larger maps; no responsive progress or cancel; poor accessibility.
- Rejected.

### Run the CLI in a background process

- Pros: isolates conversion and avoids moving core code.
- Cons: no structured progress, validation issues, or preview data; cancellation and
  cleanup are coarse; duplicates flag parsing.
- Rejected (see [ADR-0002](0002-split-core-cli-gui-around-shared-conversion-service.md)).

### Embed a web view with an HTML/Canvas or three.js preview

- Pros: familiar web map libraries and rich 2D/3D rendering.
- Cons: adds a web stack or platform webview dependency, IPC/serialization,
  potential online asset loading, larger packaging, and a second rendering model
  for data that already lives in C#.
- Rejected: the preview is a read-only top-down scene that native 2D drawing
  handles with less machinery.

### Draw with SkiaSharp or a 3D engine from the start

- Pros: fine-grained drawing control, GPU 3D capability, and explicit rendering of
  large scenes.
- Cons: extra dependency and lifetime/threading complexity for features v1 does not
  need; 3D editing/mapping is out of scope.
- Deferred: use Avalonia's `DrawingContext` first and adopt SkiaSharp only after
  measuring culling/caching on the Manhattan fixture.

### Keep CLI-style format-aware defaults in the GUI

- Pros: identical defaults to the CLI without an extra selector decision.
- Cons: a MAP + VMF export would have `hl1` and `hl2` shells and limits at the same
  time, so one preview and one issue list would be ambiguous.
- Rejected for the GUI; the CLI retains this behavior for compatibility.

### Make v1 a full map editor or 3D viewer

- Pros: more powerful, could replace editor visits for simple checks.
- Cons: requires editing history, picking, brush manipulation, texture mapping, and
  rendering responsibilities that are separate from conversion; delays the usable
  GUI indefinitely.
- Rejected: separate future ADR if ever needed.

## References

- [Desktop GUI architecture](../GUI_ARCHITECTURE.md)
- [ADR-0001: Use Avalonia for the desktop GUI](0001-use-avalonia-for-desktop-gui.md)
- [ADR-0002: Split Core, CLI, and GUI around a shared conversion service](0002-split-core-cli-gui-around-shared-conversion-service.md)
- [Engine and map limits](../ENGINE_LIMITS.md)
- CommunityToolkit.Mvvm: <https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/>
- Avalonia custom drawing: <https://docs.avaloniaui.net/docs/guides/custom-controls/>
