# Research notes: making OSM-to-GoldSrc maps predictable

This note turns the current project evidence and primary-source OSM/GoldSrc references into a practical workflow. It does not claim that every OSM feature can or should become an in-game brush. The target should be a playable, recognizable map with explicit coverage and a bounded geometry budget.

## Executive answer

1. **Do not change the default from 30 to 39.37 HU/m as a general fix.** The project uses 30 HU/m as a design choice, not an engine constant. 39.37 HU/m is a convenient inch-based correspondence, but it makes the same geographic area 31% larger in engine coordinates and does not remove source features or simplify their topology. It is a per-project visual-scale choice; for GoldSrc choose the target area and engine first, then fit the scale to the coordinate box. See [ENGINE_LIMITS.md](ENGINE_LIMITS.md#units-and-scale), [Valve Hammer units](https://developer.valvesoftware.com/wiki/Hammer_units).
2. **Clipnodes are a geometry-complexity problem, not primarily a scale problem.** The GoldSrc compile limit is 32,767 clipnodes; six-sided brushes already have a nontrivial hull cost, and project measurements show dense exported geometry costs vary substantially by source planes. Keep `--tile auto` and its clipnode headroom; reduce brush planes only when tests and image comparison show the simplification preserves the feature. Avoid stripping collision from visible world geometry as a blind workaround. See [ENGINE_LIMITS.md](ENGINE_LIMITS.md#compiled-bsp-budgets), [TWHL compiler chart](https://twhl.info/wiki/page/Tutorial%3A_Compiler_charts_and_limits).
3. **“All layers” must mean a coverage contract, not every OSM tag becomes geometry.** OSM primitives are nodes, ordered ways, and role-bearing relations; an extract may omit referenced members. General multipolygon assembly and holes are a known parser gap. Make coverage observable: per feature/layer counts for input → recognized → placed → exported, plus reasons for unsupported/missing/filtered features. See [OSM_XML.md](OSM_XML.md#primitive-semantics), [OSM multipolygon relation](https://wiki.openstreetmap.org/wiki/Relation:multipolygon).
4. **Fix bad placement by correcting the feature classification and geometry owner, not by nudging objects after export.** A node can be topology for a way or an independently tagged POI; relation roles matter. An amenity/sign/stop node appearing on a road can be valid (e.g. a bus stop on the road), or can expose a classification/coordinate-frame bug. Each misplaced example needs its OSM ID, tags, source geometry, projected point, and expected placement to tell which. See [OSM elements](https://wiki.openstreetmap.org/wiki/Elements), [OSM XML](https://wiki.openstreetmap.org/wiki/OSM_XML).
5. **Automated visual verification is feasible without an agent playing the game.** The repo already has `mappreview` for top-down `.map` renders, `--stats`, BSP inspection (`bspinfo`), compile smoke tests and actual game launch. Add deterministic fixture/export/image or geometry assertions and a machine-readable QA report; use a game only as a final human/runtime check, not the only way to detect errors.

## Project evidence (not external guarantees)

- `docs/ENGINE_LIMITS.md` records vanilla GoldSrc world bounds at ±4,096 units, a 32,767 clipnode compile ceiling and measured clipnode cost spread of 1.5–4.7 per source face-plane on project extracts. Its default tiling budget is 24,575 (75% of the ceiling), designed for compiler headroom.
- `docs/VERIFICATION.md` records the Odessa extract compiled as one map failing with `Exceeded MAX_MAP_CLIPNODES`; the same source compiled as four tiles with `--tile auto`. The checked verification run reports successful full CSG/BSP/VIS/RAD for four tiles. The Odesa export test pins brush/plane/drop counts and per-texture faces. These are reproducible project measurements for the listed compiler versions and options, not universal constants.
- `docs/OSM_XML.md` explicitly documents current incomplete general multipolygon support. README lists eleven optional layers and notes buildings are always on. A layer being selected does not imply every tagged object is represented: feature recognition and relation topology still limit coverage.
- The local folder `C:\Users\ruruo\Downloads\osm2valvemaps` contains `odesa.osm`, `kaunas.osm`, `odesa.map`, `odesa.tiles.json`, and four `odesa_tile_00N.map` files. The manifest describes four tiles and their estimates/links. A direct XML inventory of `odesa.osm` found 2,295 nodes, 516 ways and 70 relations, including 8 `type=multipolygon` relations, 6 `route=tram`, 2 `route=trolleybus`, 2 `route=bus`, and 15 `type=restriction` relations. These are input counts, not a verified count of features expected to render; some relation members may not be supported by the current importer. No compiled BSP or log was present in that folder inventory, so those files alone cannot establish what the user saw in-game or identify a specific wrong object.

## A reliable scale workflow

GoldSrc’s coordinate space is the hard outer envelope. At 30 HU/m, ±4,096 permits roughly 273 m total side length (project docs). At 39.37 HU/m it permits only about 208 m. For a target extent of `L` metres and a safety inset of `m` engine units from the coordinate boundary, a scale must satisfy approximately `scale <= (2 * (4096 - m)) / L`; actual bounds must also account for vertical geometry and brush extents. This is a coordinate fit, not a realism score.

Recommended sequence:

- Select the intended game/runtime/compiler profile (vanilla HL/CS, Sven large-map mode, or Xash Big World) before tuning.
- Choose a recognizable geographic footprint and a player-scale reference (player hull, road lane/width, door/building height). Compare against the project’s `RealisticDimensions` defaults and tagged OSM widths/heights rather than tuning the whole city until it “looks right.”
- Derive or select a scale and state it in the run manifest. Keep dimensions in metres through parsing/layout; convert to HU at the export boundary.
- Validate world bounds after all brushes are built; reserve margin for shell and cross-tile geometry. Never infer that a smaller HU/m fixed clipnodes: it can alter compiler partitioning but does not delete faces or brushes.
- If the area cannot fit at the selected scale, crop or tile it. If a single tile still exceeds clipnode budget, simplify high-cost source geometry (dense centerlines, tiny decorative solids, excessive footprint vertices) with an explicit tolerance and before/after counts; maintain the less simplified representation for renders/analysis if useful.

## Layer coverage and placement contract

For every supported layer, define a testable mapping contract:

| Stage | Record | Example failure distinction |
| --- | --- | --- |
| Input | Primitive type/ID, tag keys, relation/member IDs and roles | Not in extract vs absent tag |
| Recognition | Layer and reason accepted/rejected | Unsupported tag combination vs parser gap |
| Geometry | Original coordinates, clipping/crop, repaired/simplified geometry | Missing node reference, invalid ring, collapsed width |
| Placement | Projected XY and chosen Z/offset/orientation | Coordinate transform vs classification vs intended roadside offset |
| Export | Brush/entity/model count and target format | Deliberately omitted vs accidentally dropped |

Then use one small fixture per mapping rule and one real extract regression fixture. Assert layer totals and representative geometry, not only “file exists.” For relation-derived areas include multiple outer/inner rings, out-of-order members, missing references, and relation tags. The OSM sources define relation roles and member topology; which tags to recognize remains the converter’s explicit product policy.

For an object reported on a road:

1. Capture its OSM element ID, type, all tags and relation memberships; inspect whether the node is shared with a highway way.
2. Determine the intended semantics from tag combination and geometry (point feature on road vs roadside installation vs linear feature). Do not classify every node in a road way as a prop.
3. Compare source lat/lon with projected XY and intended offset. If projected coordinate matches OSM, the error is likely feature policy/offset; if it does not, investigate coordinate ordering, projection, centroid, clipping or tile ownership.
4. Add a regression test using that exact supplied feature and assert placement (including side/offset and orientation) before changing the exporter.

## Agent context that reduces repeated wrong advice

Keep the canonical constraint here in repo-owned instructions/docs: read `README.md` for user-facing behavior, `docs/ENGINE_LIMITS.md` before any scale/limits/tiling recommendation, `docs/OSM_XML.md` before claims about input completeness/relations, `docs/VERIFICATION.md` before claims about compiled outputs, and the relevant source/tests before proposing a fix. Give an agent a bounded question and the actual input fixture/feature ID. Require each recommendation to label: **verified project fact**, **primary-source fact**, **hypothesis**, or **proposed experiment**. Require a testable observation that would distinguish competing causes; no “set scale to 39” or “skip the layer” without that check.

Every change to a claimed engine limit must cite its exact game/compiler baseline and source. Every change to layer meaning must update README’s layer table and CLI help together (per root `AGENTS.md`). Every geometry behavior fix should add a minimal regression fixture and compare the before/after stats or render.

## Validation loop without manually playing

Use these existing capabilities first:

1. **Parser/coverage:** tests around `OsmReader`, plus per-layer statistics and explicit “unhandled” reasons.
2. **Geometry:** exported map stats (`--stats`), bounds and placement assertions, spawn collision probe, and `mappreview <map> --out <png>`. Compare previews for the target fixture and a stable reference extract.
3. **Compiler:** compile the same fixed fixture with the intended toolchain and safe thread count; run VIS/RAD fast modes for routine verification, full quality only when that quality is the subject.
4. **BSP:** run `bspinfo` on every output; assert map limits, non-empty expected lumps, entity counts, and expected layer textures/materials. Preserve compiler logs and a run manifest containing source checksum, tool versions, flags, scale, enabled layers and per-tile outputs.
5. **Runtime:** the GUI’s Launch map integration can open the configured game executable. This can prove launch/startup when the engine is available, but it does not automatically judge visual realism. A later automated screenshot workflow may be possible with a supported engine/window capture harness; first verify stable headless rendering and a deterministic camera/spawn. Treat screenshot comparison as a regression signal, not semantic proof.

The existing project has a top-down `mappreview`; a strong next improvement is a QA bundle per fixture: input coverage table + preview PNG + stats + BSP report + compiler log. That gives agents concrete, inspectable artifacts without pretending the image alone can decide semantics.

## Primary references

- [OpenStreetMap XML](https://wiki.openstreetmap.org/wiki/OSM_XML) — serialized primitives and tags.
- [OSM Elements](https://wiki.openstreetmap.org/wiki/Elements), [Node](https://wiki.openstreetmap.org/wiki/Node), [Way](https://wiki.openstreetmap.org/wiki/Way), [Relation](https://wiki.openstreetmap.org/wiki/Relation) — geometry/reference semantics and member roles.
- [OSM multipolygon relation](https://wiki.openstreetmap.org/wiki/Relation:multipolygon) and [ring assembly algorithm](https://wiki.openstreetmap.org/wiki/Relation:multipolygon/Algorithm) — outer/inner ring construction and holes.
- [Project-specific parser limitations](OSM_XML.md#areas-multipolygons-and-holes) — current relation coverage, distinct from the upstream format.
- [Existing compile and BSP verification](VERIFICATION.md) — project-run commands, compiler baselines, tile evidence and layer measurements.
- [Valve Hammer units](https://developer.valvesoftware.com/wiki/Hammer_units) and [GoldSrc](https://developer.valvesoftware.com/wiki/GoldSrc) — unit convention and engine context; exact project baselines remain documented in `ENGINE_LIMITS.md` and `LINKS.md`.
- [ValveSoftware/halflife source](https://github.com/ValveSoftware/halflife), especially `utils/common/bspfile.h` — original tool limits; [TWHL compiler charts](https://twhl.info/wiki/page/Tutorial%3A_Compiler_charts_and_limits) describes modern tool chart values.
- [ZHLT common mapping problems](https://thederevtso.github.io/zhlt.info.mirror-unofficial/common-mapping-problems.html) — compiler error causes and geometry-oriented remedies. It is an unofficial mirror, already identified as such in `docs/LINKS.md`; use project-owned compiler measurements for quantitative claims.

## Unresolved questions / next experiments

- Which exact object is misplaced? Need element ID/tags or a marked screenshot and the matching OSM extract. The Downloads folder currently has no BSP to inspect.
- Which game and compiler is the desired final target? Vanilla HL/CS has much tighter bounds than Sven with `largemap_aware` or Xash Big World.
- “All layers” means all currently listed product layers, or broader OSM tag/relation coverage? These are different scopes; the latter requires an explicit support matrix and a long tail of OSM semantics.
- What should “realistic” optimize for: metric scale, playable streets, visual resemblance, or a simplified city overview? These can conflict in a 273 m vanilla GoldSrc map.
- No authoritative source can prescribe one correct HU/m for every GoldSrc map; this is a design choice constrained by player-scale references, chosen footprint and runtime bounds.

## Suggested order of work

1. Freeze one reproducible target: exact input checksum, region, target profile/compiler, scale, layers, flags.
2. Add coverage/placement report and isolate one misplaced object by ID; fix the producing classification/projection rule with a regression test.
3. For each layer, add a minimal fixture and expected counts/geometry; implement relation and unsupported-feature diagnostics before claiming comprehensive import.
4. Tune realism using metre-based dimension defaults and an in-game/player reference; keep 30 HU/m unless the target’s visual calibration demonstrates another value.
5. Reduce clipnodes only with plane/brush/layer contribution measurements and image-based confirmation; use tiling for area and geometric simplification for complexity.
6. Generate a saved preview + stats + compiler/BSP QA bundle automatically. Only then add optional game screenshot automation if it reveals issues those artifacts cannot detect.

This ordering attacks the most actionable causes first and prevents another broad scale change from masking a parsing or placement bug.
