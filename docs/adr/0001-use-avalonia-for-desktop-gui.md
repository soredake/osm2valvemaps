# ADR-0001: Use Avalonia for the desktop GUI

## Status

Accepted

## Date

2026-12-21

## Context

`osm2valvemaps` is currently a .NET 10 console converter. A desktop GUI should make
the converter easier to use for modders while keeping the CLI and its conversion
pipeline intact.

The GUI needs to:

- run on Windows now and on Linux and macOS later;
- reuse the existing OSM parsing, geometry, projection, validation, and exporters;
- render a custom 2D map preview with pan and zoom;
- remain a local, offline desktop tool with a small dependency footprint;
- fit a small team that can maintain one UI codebase.

The main alternatives are the Windows-only .NET desktop frameworks and
cross-platform UI frameworks.

## Decision

Build the GUI with **Avalonia UI** on .NET 10, pinned to a stable release compatible
with .NET 10. Use the desktop lifetime, the Fluent theme, and Avalonia's built-in
drawing APIs for the read-only map preview. Use `CommunityToolkit.Mvvm` for the
MVVM layer. Do not add SkiaSharp drawing, web views, or mobile/web heads unless a
measured need appears later.

The detailed GUI structure and project boundaries are in
[GUI_ARCHITECTURE.md](../GUI_ARCHITECTURE.md).

## Consequences

### Positive

- One UI codebase targets Windows, Linux, and macOS without a planned rewrite.
- Avalonia supports .NET 10, XAML-like AXAML markup, data binding, styles, and MVVM,
  which keeps the view model layer testable and familiar to WPF developers.
- Its renderer supports custom drawing through `DrawingContext`, so the map preview
  can be a lightweight native control instead of an embedded browser or 3D engine.
- The core framework is open source, and self-contained publishing gives users a
  single application without a separate .NET installation.
- Sorting, accessibility, high contrast, and keyboard navigation can use built-in
  Fluent theme controls rather than custom Win32 or GDI+ code.

### Negative

- The Avalonia control and third-party ecosystem is smaller than WPF's. Rich
  controls such as property grids or docking panels may not have a mature equivalent;
  v1 should stay with built-in controls and prove any third-party dependency first.
- Avalonia's custom drawing runs through its own renderer rather than WPF's visual
  tree. Very large previews may need culling or a cached bitmap, which is already
  planned in the architecture.
- Linux packaging has distribution-specific runtime details, and macOS distribution
  needs an app bundle and code signing/notarization. These are release engineering
  costs, not blockers to the framework choice.
- The team must learn Avalonia's APIs where they differ from WPF, especially file
  pickers (`StorageProvider`), rider/diagnostic tooling, and headless testing.

### Neutral

- The GUI is a desktop-only application for now. Avalonia can target other platforms
  later, but mobile or browser heads are not a current requirement.
- The CLI remains the automation and CI interface; Avalonia adds no runtime
  dependency to `Osm2ValveMaps.Core` or the CLI binary.

## Alternatives Considered

### WPF

- Pros: mature ecosystem, strong Visual Studio designer and third-party controls,
  familiar XAML, excellent Windows accessibility tooling.
- Cons: Windows-only. A Linux or macOS release would require a second UI or a
  rewrite, which contradicts the stated platform direction.
- Rejected: best Windows-only choice, but not aligned with likely cross-platform
  support.

### WinForms

- Pros: simplest for small forms, large legacy example base, straightforward
  designer-generated UI.
- Cons: Windows-only, legacy GDI+ drawing and styling, weaker high-DPI and theming
  behavior, and a dated custom-control story for a zoomable map preview.
- Rejected: choosing a legacy Windows-only toolkit for a new cross-platform tool
  creates the most future rework.

### .NET MAUI

- Pros: first-party Microsoft framework, XAML/MVVM, mobile and macOS support.
- Cons: mobile-first design; desktop support is uneven, and Linux desktop does not
  have an official supported target. Map-style custom drawing adds platform
  handler complexity.
- Rejected: weak fit for a desktop-first tool that expects Linux support.

### Uno Platform

- Pros: cross-platform WinUI-style XAML, can also target WebAssembly and mobile,
  active ecosystem.
- Cons: heavier platform surface for a small desktop utility, larger build and
  packaging complexity, and the extra web/mobile targets are not requirements.
- Rejected: more framework and platform surface than the product needs.

### Web UI in a desktop shell (WebView2, Photino, Electron, Tauri)

- Pros: web rendering makes a rich HTML canvas preview straightforward and allows
  familiar web UI patterns.
- Cons: introduces a second language/runtime stack or depends on platform webview
  availability; electron-sized bundles are disproportionate; interop between the
  .NET core and the UI adds complexity and new failure modes.
- Rejected: the C# core and map rendering fit a native .NET UI without a browser
  stack.

### Terminal UI (Terminal.Gui, Spectre.Console)

- Pros: very lightweight, keyboard-first, cross-platform.
- Cons: not a graphical desktop UI and not suitable for a pan/zoom map preview.
- Rejected: does not meet the GUI requirement.

## References

- [Desktop GUI architecture](../GUI_ARCHITECTURE.md)
- [ADR-0002: Split Core, CLI, and GUI around a shared conversion service](0002-split-core-cli-gui-around-shared-conversion-service.md)
- [ADR-0003: MVVM, background conversion, and a read-only preview in v1](0003-mvvm-background-conversion-and-preview.md)
- Avalonia UI: <https://avaloniaui.net/>
- Avalonia documentation: <https://docs.avaloniaui.net/>
- Avalonia source repository: <https://github.com/AvaloniaUI/Avalonia>
