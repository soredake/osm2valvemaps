# OSM building heights and geometry for preview/export

**Status:** Research note · **Date:** 2026-12-23

This note separates three related but distinct problems: interpreting OSM building tags, creating a true 3D GUI preview, and positioning buildings relative to terrain. OSM height tags can improve building geometry, but they do not provide terrain elevation.

## What the attached conversation gets right—and what needs qualification

OSM building outlines are usually 2D ways or multipolygon relations with tags, rather than downloadable per-building meshes. The Simple 3D Buildings scheme adds semantic height and roof tags, and renderers derive geometry from them. However, the attached text overstates coverage and renderer behavior: do not assume that OsmAnd or Organic Maps support the entire Simple 3D Buildings schema, that `roof:shape` always produces a roof, or that an untagged building is always exactly `building:levels * 3–3.5 m`. Renderer-specific fallback rules must be checked in each application's current implementation.

Also, `height=*` conventionally describes total building height above ground to the roof top, while roof tags can separately describe roof geometry. `min_height=*` describes the lower edge of an elevated building part; it is not terrain altitude. `building:levels=*` is a fallback clue, not a precise measurement. Keep source tags and inferred heights distinguishable in UI/reporting.

## Project status

The OSM reader already parses `height`, `min_height`, and `building:levels` for building ways, with a fallback height based on a project default per-level height. `OsmBuilding` retains height, min-height, levels, and building-part status. Both MAP and OBJ exporters use height/min-height for extrusion, while the current GUI preview is a top-down 2D custom drawing that colors footprints by height bucket. The conversion preview read model already carries building footprints and heights, so these data can support a future 3D preview without changing the OSM model first.

`roof:shape` and `roof:height` are now represented on the building model and drive a pitched roof cap in MAP, VMF and OBJ. `roof:shape` selects the form: pyramid for hipped/pyramidal/cone/dome, a gable ridge for gabled/half-hipped/round, and a single slope for skillion/shed. `roof:angle` sets the rise from the footprint span when `roof:height` is absent, `roof:levels` feeds the same fallback, `roof:direction` and `roof:orientation` choose the ridge axis, and `building:min_level` raises the building base. The cap is always built from convex footprint parts, so irregular footprints fall back to a pyramid rather than a ridge.

Terrain is now modelled from explicit `ele` samples: `TerrainElevation` blends the nearest elevations by inverse distance with a least-squares drift plane, and every placed feature carries a sampled ground height and a per-node ground profile. Buildings, roads, railways, water, barriers, power lines and point props are offset by that ground, so a relief map is no longer flat. The model is a thin-plate-free interpolation of sparse OSM `ele` values, not a licensed DEM; dense elevation coverage still needs an external DEM input.

## Terrain from OSM elevations

`ele` tags (on nodes and ways) feed `TerrainElevation`. The sampler interpolates sparse
samples and a least-squares drift plane, so a tile with surveyed elevations gains relief
without an external DEM. `embankment` and `cutting` raise or lower the road ribbon by
`height` (1 m when absent). Bridges and tunnels still use the layer heuristic
(`RoadVerticalOffsetPerLayerMeters`, `TunnelRoadSurfaceDepthMeters`), not a surveyed grade.
A real DEM (SRTM/Copernicus) is not bundled: add it as an opt-in input before claiming
survey-grade terrain.

## Terrain is separate

Building height is relative to local ground in ordinary OSM use. It does not supply an absolute elevation or ground surface model. Better placement of an entire compiled map in vertical space requires an explicit elevation source (for example, a DEM), a vertical datum/units policy, sampling/interpolation, and a decision about how to turn terrain into GoldSrc/Source-compatible geometry. This should be a separate feature from building extrusion; do not infer terrain from `height` or `min_height`.

## Recommended implementation sequence

1. **Tag semantics and tests:** Define a documented precedence/validation policy for explicit `height`, `building:levels`, `min_height`, and building-part relations. Preserve raw source values or provenance so the UI can distinguish explicit and inferred height. Add fixtures for valid, absent, malformed, and contradictory tags.
2. **Roof-aware geometry:** Add only a small, explicit subset of roof shapes initially (for example flat and gabled), and define how roof height combines with `height`. Make MAP, VMF, OBJ, and preview agree through shared core geometry rather than separate heuristics. Unsupported shapes should fall back predictably and report a warning rather than silently misrepresenting them.
3. **3D preview prototype:** Keep the existing 2D preview as the scalable default. Prototype a selectable 3D view using the existing preview model; render at a decimated/partitioned level for large datasets, with explicit camera controls and accessible equivalent height information. Benchmark on the documented 8,425-building workload before replacing or defaulting to 3D.
4. **Terrain follow-up:** Research DEM licenses, vertical datum, resolution and offline packaging before implementing elevation. Make terrain an opt-in data input and validate its coverage against the selected OSM bounds.

## Primary references

- [OSM Simple 3D Buildings](https://wiki.openstreetmap.org/wiki/Simple_3D_buildings) — tag scheme and geometry semantics.
- [OSM `height`](https://wiki.openstreetmap.org/wiki/Key:height) — building/feature height tagging.
- [OSM `building:levels`](https://wiki.openstreetmap.org/wiki/Key:building:levels) — above-ground level count.
- [OSM `min_height`](https://wiki.openstreetmap.org/wiki/Key:min_height) — elevated feature base height.
- [OSM `roof:shape`](https://wiki.openstreetmap.org/wiki/Key:roof:shape) and [roof height](https://wiki.openstreetmap.org/wiki/Key:roof:height) — roof tagging.
- [OsmAnd 3D buildings documentation](https://osmand.net/docs/user/map/3d-map/) — OsmAnd user-facing renderer behavior (verify current support before adopting its fallbacks).
- [Organic Maps repository](https://github.com/organicmaps/organicmaps) — primary implementation source; inspect its current renderer/style code before asserting exact tag/fallback behavior.
- Project [GUI architecture](GUI_ARCHITECTURE.md) — current 2D-only preview decision and performance workload.
- Project [OSM XML notes](OSM_XML.md) — parser/model scope and OSM primitive semantics.
- Project [links index](LINKS.md) — repository's categorized format references.

## Local implementation files checked

- `src/Osm2ValveMaps.Core/Osm/OsmReader.cs` — building height/min-height/levels parsing and fallback.
- `src/Osm2ValveMaps.Core/Osm/OsmModels.cs` — `OsmBuilding` model.
- `src/Osm2ValveMaps.Core/Mapping/MapLayout.cs` — placed building height projection.
- `src/Osm2ValveMaps.Core/Exporting/MapExporter.cs` and `ObjExporter.cs` — current height extrusion.
- `src/Osm2ValveMaps.Gui/Controls/MapPreviewControl.cs` — current top-down 2D height-bucket rendering.
- `docs/GUI_ARCHITECTURE.md` — preview scope and 8,425-building performance baseline.

This is an evidence-backed scoping note, not an implementation of 3D rendering or terrain elevation.
