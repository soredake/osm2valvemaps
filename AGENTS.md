# osm2valvemaps agent guide

## Documentation map

- **Limits** — Before changing or advising on map bounds, scale, brush budgets, entity counts, or target-engine support, read `docs/ENGINE_LIMITS.md`. It owns the verified numbers and the source baseline each applies to.
- **Links** — When checking a map format, compiler behavior, entity definition, or engine limit against primary sources, start with `docs/LINKS.md`. Add the source there after verifying a new one.
- **Usage and scope** — Read `README.md` before changing command-line flags, export formats, or supported OSM features.
- **Getting OSM data** — `docs/OSM_EXPORT.md` owns how to download a `.osm` extract: the openstreetmap.org Export tab, the measured API ceilings (0.25 sq°, 50,000 nodes), Overpass queries, and PBF conversion. Read it before scripting a download or changing `scripts/fetch-osm.ps1`.
- **Architecture** — Before changing project layout, GUI framework, UI boundaries, or the conversion-service contract, read `docs/GUI_ARCHITECTURE.md` and the decisions in `docs/adr/README.md`.
- **Import layers** — The layer list (`roads`, `water bodies`, `landuse`, `trees`, `vegetation`, `amenities`, `power lines`, `boundaries`, `addresses`, `indoor mapping`, `relations`, `nodes`, `grass`) is owned by `OsmLayers`/`OsmLayerSet` in `OsmModels.cs`; buildings are always imported and are not a layer. Parser classification lives in `OsmReader.cs`, placement in `MapLayout.cs`, and per-format geometry in the exporters. When a layer's meaning changes, update the **Import layers** table in `README.md` and the CLI `--layers` help together.
- **Real-world sizes** — Metre defaults for features without explicit OSM size tags (lane/road widths, tree trunk/crown scaling, track ballast) are owned by `RealisticDimensions` in `Mapping/RealisticDimensions.cs`, shared by `MapLayout` and all three exporters. Keep the values physical (metres as built), not engine-unit guesses; the 30 u/m base scale in `MapOptions` is a deliberate tool default documented in `docs/ENGINE_LIMITS.md`.
- **Machine load** — The machine runs the user's work too, so use half of the logical cores by default. Half of `NUMBER_OF_PROCESSORS` on the current 16-core machine is 8.
  - Tests: the test project already writes `xunit.runner.json` with `maxParallelThreads` = half of the cores. Override with `dotnet test -p:TestThreads=N` or `TEST_THREADS=N`.
    - Compilation, VIS and RAD: pass `--threads N` with N = half of the cores (`--threads 8` here). The flag reaches CSG, BSP, VIS and RAD, so one value covers the whole chain. The same number goes into the GUI **Compiler threads** field.
  - Long runs go to the background with a log file, not to a foreground command.
  - VIS and RAD in a test or verification run use `--fast-vis --fast-rad` by default. Full-quality `SC-VIS` ran more than 15 minutes on one Odessa tile (8 threads) and produced no result, while `-fast` finishes the same map in seconds. Fast stages still exercise the whole pipeline: BSP lumps, entity linking, texture and light data. Override to full quality only when the check is about visibility or lighting quality itself, and then only on one small map (`--fast-vis`/`--fast-rad` omitted). The tool's own default stays full quality; the fast flags are opt-in.

When a verified fact changes, update the document that owns it.
