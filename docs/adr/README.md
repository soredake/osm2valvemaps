# Architecture decision records

These records capture why significant technical decisions were made. Read the
[desktop GUI architecture](../GUI_ARCHITECTURE.md) for the complete design that
these decisions support.

| ADR | Status | Decision |
| --- | --- | --- |
| [ADR-0001](0001-use-avalonia-for-desktop-gui.md) | Accepted | Use Avalonia UI on .NET 10 for the cross-platform desktop GUI. |
| [ADR-0002](0002-split-core-cli-gui-around-shared-conversion-service.md) | Accepted | Split Core, CLI, and GUI around a shared conversion service with structured issues and atomic file writes. |
| [ADR-0003](0003-mvvm-background-conversion-and-preview.md) | Accepted | Use MVVM, background cancellable conversion, an explicit GUI profile, and a read-only custom-drawn 2D preview in v1. |
| [ADR-0004](0004-in-app-map-data-acquisition.md) | Accepted | Add user-initiated in-app OpenStreetMap (Overpass) and Overture Buildings (PMTiles) downloads via **Get Map Data** and persisted Overture enrichment selection. |

## Conventions

- One file per decision, numbered sequentially as
  `NNNN-short-kebab-title.md` in this directory.
- Each record has status, date, context, decision, consequences, alternatives
  considered, and references links.
- Statuses are `Proposed`, `Accepted`, `Deprecated`, or `Superseded by ADR-NNNN`.
  Proposed records are awaiting review; do not implement them as settled decisions
  until accepted.
- Do not delete old records. When a decision changes, add a new record that
  supersedes the old one and update both statuses.

## Implementation status

The three GUI decisions are accepted and implemented on Windows and Linux. The review
decisions are recorded in
[GUI_ARCHITECTURE.md](../GUI_ARCHITECTURE.md#resolved-review-decisions). macOS
packaging and signing remain a follow-up.
