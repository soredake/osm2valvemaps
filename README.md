# [OpenStreetMap](https://www.openstreetmap.org) to [Valve Map Format](https://developer.valvesoftware.com/wiki/Valve_Map_Format) converter

![Screenshot](res/Screenshot.png)

This project imports an [OpenStreetMap](https://wiki.openstreetmap.org/wiki/OSM_XML) extract — `.osm` XML or `.osm.pbf` binary — and exports [vmf](https://developer.valvesoftware.com/wiki/VMF_(Valve_Map_Format)), [obj](https://en.wikipedia.org/wiki/Wavefront_.obj_file), and [map](https://developer.valvesoftware.com/wiki/MAP_(file_format)) files. It includes a cross-platform desktop GUI and a command-line converter.

Since only convex polygons can be used in vmf/map, the program uses the [polygon decomposition algorithm created by Mark Bayazit](https://mpen.ca/406/bayazit).
Currently, it uses information only about buildings.

## Documentation

- [Engine and map limits](docs/ENGINE_LIMITS.md) — coordinate bounds, BSP lump limits, and entity budgets for Half-Life 1, Counter-Strike 1.6, Sven Co-op, Xash3D FWGS, and Half-Life 2.
- [Research workflow for predictable OSM-to-GoldSrc maps](docs/OSM_GOLDSRC_WORKFLOW.md) — scale choices, clipnode diagnosis, layer coverage, placement triage, agent context, and automated validation.
- [Links and references](docs/LINKS.md) — categorized primary sources for formats, engines, compilers, and limits.
- [OSM XML input format and parser notes](docs/OSM_XML.md) — OSM XML primitives, extract and relation caveats, and current parser coverage/gaps.
- [Getting OSM data](docs/OSM_EXPORT.md) — Export tab steps, measured API limits, Overpass queries, and large-extract conversion; `scripts/fetch-osm.ps1` wraps the download.
- [Format reference: `.osm`](docs/FORMATS_OSM.md) — input grammar, recognized tags, validation, and edge cases.
- [Format reference: `.map` / `.vmf`](docs/FORMATS_MAP.md) — source geometry grammar, exporter mapping, and compilation workflow.
- [Format reference: `.bsp`](docs/FORMATS_BSP.md) — compiled GoldSrc/Source structure, pipeline stages, and verification checks.
- [Format reference: `.wad`](docs/FORMATS_WAD.md) — GoldSrc texture archive structure and texture-resolution workflow.
- [GUI architecture](docs/GUI_ARCHITECTURE.md) — desktop GUI design, core/CLI/GUI boundaries, and delivery plan; decisions are recorded in [docs/adr/](docs/adr/README.md).

## Releasing

CI builds and smoke-tests pushes and pull requests. Publishing is a separate manual `Release` workflow, triggered by `scripts/release.ps1` through the GitHub CLI (`gh`).

1. Bump the assembly version in `src/Osm2ValveMaps.Cli/Properties/AssemblyInfo.cs`, commit, and push.
2. Create and push an annotated tag:
   ```bash
   git tag -a v1.0.0 -m "Release v1.0.0"
   git push origin v1.0.0
   ```
3. Trigger the release (run from the repository checkout with `gh` authenticated):
   ```powershell
   ./scripts/release.ps1 v1.0.0
   ```
   Add `-Watch` to wait for completion, or `-Draft` / `-Prerelease` to mark the release. The workflow builds the tagged commit for Linux and Windows, checks that the binary reports the tag's version, and publishes both archives on GitHub.

## Desktop GUI

Run `osm2valvemaps-gui` (or `osm2valvemaps-gui.exe` on Windows) from the release archive. The GUI opens an `.osm` or `.osm.pbf` file, shows a read-only 2D preview of the projected buildings and generated shell, validates the selected profile and textures, reports warnings, and exports the formats supported by the selected target.

- Use **Get Map Data** to download map sources without leaving the app: search for a place, adjust the bounding box or radius, choose a destination folder and file name, and select OpenStreetMap (`.osm`) and/or Overture Buildings (`.overture.geojson`). Only Search and Download contact the network (Nominatim, Overpass, and Overture Maps). A downloaded `.osm` loads immediately; the selected Overture file is applied automatically, persisted in settings, and can be changed or cleared in the Overture Buildings panel.
- The GUI starts with the `hl2` profile and VMF selected. VMF is available only with `hl2` (Source); MAP is available only with the GoldSrc profiles (`hl1`, `cs16`, `sven`, `xash`); OBJ works with any profile. Switching between Source and GoldSrc automatically unchecks the incompatible format and selects the family's primary format.
- The **Import layers** panel toggles the feature groups listed under **Import layers** below (all on by default; **All**/**None** buttons reset them). The selection persists in the settings file and applies to analysis, preview, and every export. Buildings are always imported; the legacy **Import roads** / **Import vegetation** checkboxes stay in sync with the `roads` and `trees`/`vegetation`/`grass` toggles.
- The selected profile applies to every allowed checked format, unlike the CLI's format-aware defaults.
- Output defaults to the input file's directory.
- Existing files prompt for confirmation. Tick **Remember my choice** in the dialog to skip later prompts; reset it any time under **Overwrite prompt → Reset remembered choice**.
- Settings are stored in `%APPDATA%/osm2valvemaps/gui-settings.json` on Windows (`~/.config/osm2valvemaps/gui-settings.json` on Linux).
- Turn on **Compile after export** to run the selected profile's compiler and produce a BSP. After a successful compile, **Launch map** opens that compiled BSP in the target game with `+map <name>`. Set **Compiler threads** to a positive whole number to pass `-threads <n>` to every compiler stage, or leave it empty to use all available logical processors.
- Map file names come from the input file name. Characters the engine's `+map` command cannot take (non-ASCII letters, spaces, punctuation) are folded to ASCII: Cyrillic, Greek, and Latin accents are transliterated (`Водограй парфумів.osm` → `Vodogray_parfumiv.*`), other separators become `_`, and a name with nothing foldable falls back to `map_<lat>_<lon>` from the extract bounds (or `map`). The original input name is kept in the `.map` and `.obj` comment headers. The CLI uses the same naming.
- For large areas that hit compiler limits (such as `MAX_WVERTS`), turn on **Tiling for large maps → Split into budget-aware tiles**. The GUI writes `<name>_tile_NNN.*` outputs and `<name>.tiles.json`, and compile-after-export compiles every tile. The face budget (default `4000`, including the 36-face shell) triggers splits only when needed; tiles that still exceed it are reported as warnings. **Link tiles as a campaign** adds paired `trigger_changelevel` and `info_landmark` entities on shared edges and requires a GoldSrc profile, MAP selected, and rotation 0.
- Launch detects Half-Life (`Half-Life/hl.exe`), Counter-Strike 1.6 (`Half-Life/hl.exe -game cstrike`), Sven Co-op (`Sven Co-op/svencoop.exe`), and Half-Life 2 (`Half-Life 2/hl2.exe`) under the configured Steam common directory. The default on Windows is `C:\Program Files (x86)\Steam\steamapps\common`; set a different common directory or executable path in **Launch compiled map** when needed. For Xash3D, set **Game directory** to its game folder (such as `valve`) and configure the executable path if the engine is not beside that folder.
- Windows and Linux x64 builds are packaged first. The code is cross-platform and macOS packaging is planned.

The GUI can also be run from source with `dotnet run --project src/Osm2ValveMaps.Gui`.

## How to use it

1. Export OSM data from <https://www.openstreetmap.org>, or download a `.osm.pbf` extract from a provider linked in `docs/OSM_EXPORT.md` (both are read directly).
2. Run `osm2valvemaps <input.osm|input.osm.pbf> [options]` (no arguments or `--help` prints the full option list):

   | Option | Meaning |
   | --- | --- |
   | `-obj` | Export Wavefront OBJ and MTL. |
   | `-map` | Export a Valve 220 `.map`. |
   | `-novmf` | Do not export VMF (use with `-obj` or `-map`). |
   | `--profile <name>` | Target `hl1`, `cs16`, `sven`, `xash`, or `hl2`. Applies to every exported format. |
   | `--scale <factor>` | Extra multiplier applied after the profile default (default `1.0`): Source uses 52.49 HU/m; GoldSrc uses 39.3675 HU/m (52.49 × 0.75). Lower values can help a region fit GoldSrc world bounds. |
   | `--rotation <degrees>` | Rotate the projected map counter-clockwise (default `0`). |
   | `--bounds <minLat,minLon,maxLat,maxLon>` | Crop to a geographic box before projecting. Defaults to the extract's `<bounds>` when present, so ways extending past the extract are clipped rather than exported whole. |
   | `--tile auto` | Split the region into a set of maps that each fit the face and clipnode budgets. |
   | `--tile-max-faces <n>` | Per-tile estimated face budget including the shell (default `4000`). |
   | `--tile-max-clipnodes <n>` | Per-tile GoldSrc collision-hull clipnode budget (default `24575`, 75% of the 32,767 ceiling). |
   | `--link campaign` | Link adjacent tiles with `trigger_changelevel` / `info_landmark` (requires `--tile auto`, `-map`, a GoldSrc profile, and `--rotation 0`). |
   | `--layers <list>` | Import layers to build: `all`, `none`, a comma-separated list, or `+name`/`-name` toggles (see **Import layers** below). |
   | `--no-layers` | Disable every import layer (buildings are always imported). |
   | `--overture <path>` | Overture Maps buildings GeoJSON/GeoJSONSeq file (repeatable). Enriches OSM buildings with missing heights and levels and can add footprints that are absent from OSM. |
   | `--overture-buildings <bool>` / `--no-overture-buildings` | Add Overture footprints missing from OSM (default true); `--no-overture-buildings` only enriches existing OSM buildings. |
   | `--import-roads <bool>` / `--no-import-roads`, `--import-vegetation <bool>` / `--no-import-vegetation` | Legacy toggles; they also switch the `roads` / `trees`+`vegetation`+`grass` layers. |
    | `--func-detail <bool>` / `--no-func-detail` | Source VMF only: write each building as a `func_detail` entity (default true) instead of world brushes. |
   | `--wad <value>` | Value written to the `.map` worldspawn `"wad"` key. |
   | `--wall`, `--roof`, `--ceiling`, `--ground`, `--sky`, `--road`, `--water`, `--grass`, `--rail-bed`, `--rail-steel`, `--fence`, `--route <name>` | Override a texture or material name. Defaults: GoldSrc walls `OUT_WALL1A`, roofs `OUT_ROOF4`, ceilings `C1A0_LABFLRB`, ground `OUT_GRAVEL`, roads `OUT_PAVE2`, grass `OUT_GRND1`, water `!WATER1` (liquids.wad), sky `SKY`, rail bed `OUT_GRAVEL`, rail steel `OUT_GALV1`, fence/barrier `OUT_WALL8`, route `OUT_PAVE1`, tree canopy `OUT_SHRB1`, tree trunk `TRRM_WOOD`; HL2 uses the matching `building_template/*`, `concrete/concretefloor*`, `concrete/concretefloor028c`, `nature/grassfloor002a`, `nature/water_canals_water_clear` and `tools/toolsskybox` materials. |
   | `--compile` | Compile the exported profile format to BSP. |
   | `--tools <dir>` | Override compiler tools directory (otherwise auto-detected). |
   | `--game-dir <dir>` | Override game directory (otherwise auto-detected where supported). |
   | `--maps-dir <dir>` | Override compiled BSP output directory. |
   | `--no-vis`, `--no-rad` | Skip visibility or lighting stages during compilation. |
   | `--threads <n>` | Threads passed to every compiler stage (default: all logical processors). |

   Without `--profile`, `.map` uses the `hl1` profile and VMF uses `hl2`.

   | Profile | Game | World limit | Spawn entity | Default textures/materials |
   | --- | --- | --- | --- | --- |
   | `hl1` | Half-Life | ±4096 | `info_player_start` | GoldSrc stock WAD names (`SKY`, `C1A0_*`) |
   | `cs16` | Counter-Strike 1.6 | ±4096 | `info_player_deathmatch` | GoldSrc stock WAD names (`SKY`, `C1A0_*`) |
   | `sven` | Sven Co-op | ±131072 | `info_player_start` | GoldSrc stock WAD names (`SKY`, `C1A0_*`) |
   | `xash` | Xash3D FWGS | ±16384 | `info_player_start` | GoldSrc stock WAD names (`SKY`, `C1A0_*`) |
   | `hl2` | Half-Life 2 | ±16384 | `info_player_start` | Source VMF materials (`building_template/*`, `tools/toolsskybox`) |

   GoldSrc texture overrides are limited to 15 characters (the engine's WAD texture name limit). Coordinates are validated against the selected profile's world limit before any file is written; if the map is too large the error suggests a smaller `--scale`. Sven Co-op maps larger than ±4096 need `largemap_aware` in `liblist.gam`, and Xash3D FWGS maps larger than ±4096 need Big World support.

   **Overture Maps:** like [Arnis](https://github.com/louis-e/arnis), `osm2valvemaps` can use Overture Maps building data exported as GeoJSON or GeoJSONSeq (Features with a `Polygon` geometry and Overture Buildings properties such as `height`, `min_height`, `num_floors`, `min_floor`, and `subtype`). Explicit OSM `height` and `building:levels` tags always win; Overture fills in missing heights or floor counts, derives missing minimum heights, and can add Overture footprints where OSM has no building. Enriched and added buildings carry `HeightSource = overture_maps` (matching Arnis's `arnis:height_source=overture_maps` convention). Pass the file with `--overture <path>`; it is applied before conversion, so tiled exports, previews, `.map`, `.vmf`, and `.obj` all see the enriched buildings.

   **Import layers:** buildings are always imported; every other feature group can be switched on or off with `--layers` (CLI) or the **Import layers** panel (GUI). Names accept spaces, underscores, or hyphens (`water bodies`, `water_bodies`, `water-bodies`). Examples: `--layers roads,trees`, `--layers -boundaries,-nodes`, `--no-layers`.

   | Layer | OSM features | Exported as |
   | --- | --- | --- |
   | `roads` | `highway=*` ribbons (width from `width`/`lanes`/type), `railway=rail/tram/...` tracks (gauge from `gauge`, default 1.435 m) | Road prisms; two steel rails, plus a ballast ribbon for anything except a street tram. `tunnel=*` highways are skipped because the exporter has no elevation/portal model |
   | `water bodies` | `natural=water`/`water=*` polygons, `waterway=river/stream/canal/...` | Water-textured slabs/ribbons (`!WATER1` in WADs, `nature/water_canals_water_clear` in VMF) |
   | `landuse` | `landuse=residential/commercial/industrial/...`, `leisure=park/garden/pitch/playground/...`, `amenity=parking/school/university/college/marketplace`, `highway=pedestrian` multipolygon areas | Ground patches: grass for parks, pitches and playgrounds, asphalt for parking and pedestrian areas, ground for the rest |
   | `trees` | `natural=tree` nodes | Tree brushes in `.map`, `prop_static` tree models in `.vmf` |
   | `vegetation` | `natural=wood`, `landuse=forest/meadow/...` areas | Ground patch plus scattered trees |
   | `amenities` | `amenity=*`, `tourism=*`, `historic=memorial/monument/wayside_cross/wayside_shrine/pyramid/obelisk`, `leisure=park/picnic_table/pavilion`, `shop=*`/`office=*`, `public_transport=stop_position`, bus/tram stops and platforms, `man_made=mast/tower/chimney/water_tower/silo/storage_tank/water_well/lighthouse/crane/flagpole/summit_cross`, `emergency=fire_hydrant`, `advertising=billboard/column/poster_box/flag` | Real-sized props: benches, cafe tables with chairs and parasols, memorials, artworks, toilets, waste bins, projecting shop signs, park boards, stop poles, drinking water, vending machines, ATMs, recycling containers, bicycle parking, shelters, fountains, picnic tables, masts, chimneys, water towers, silos, tanks, wells, lighthouses, cranes, wayside crosses/shrines, pyramids, fire hydrants, billboards, advertising columns, poster boxes, flagpoles, information boards and 1 m markers; a tagged `height` overrides the default on tall props |
   | `power lines` | `power=line/minor_line`, `trolley_wire=yes`, `power=pole`/`man_made=pole` nodes, `power=tower/pylon`, `power=generator` with `generator:source=wind/solar` | Overhead line ribbons at catenary height; pole, power tower, wind turbine and solar panel props |
   | `boundaries` | `boundary=*` ways/relations, `barrier=wall/fence/...`, bollard/block/kerb nodes, gates | Boundary ribbons, low wall/fence brushes and small barrier props |
   | `addresses` | `addr:street`, `addr:housenumber`, building `name` | Carried on buildings (shown in previews/reports) |
   | `indoor mapping` | `indoor=*` areas, `tunnel=building_passage`, `entrance=*` and `door=*` nodes | Floor slabs at their `level` height, passage ribbons and door/entrance props |
   | `relations` | `type=route` (bus/tram/...), `type=restriction` | Route ribbons over member roads and railway/tram tracks (relations with `removed:route`, `disused:route` or `abandoned:route` and no active `route` tag are ignored); restriction signs at the `via` node |
   | `nodes` | `highway=traffic_signals/crossing/give_way/stop/street_lamp`, railway crossings/switches | Sign/signal props (traffic-light poles, crossing and stop signs, street lamps) |
   | `grass` | grass/meadow vegetation areas | Grass-textured ground patches |

   Route relations reuse the member roads and railway/tram tracks (so tram routes follow the rails), and need the `roads` layer enabled to be placed. Multipolygon `inner` rings are cut out as holes for buildings, water bodies, landuse and vegetation areas; the converter warns if a hole cannot be applied. Polygons crossing `--bounds` or a tile edge are clipped at the edge and polygons completely outside are skipped silently.

   **Large areas:** when a single map hits compiler plane, vertex, or clipnode limits, add `--tile auto --link campaign`. The CLI writes `<input>_tile_NNN.map` (plus VMF/OBJ when selected) and `<input>.tiles.json`, which lists every tile's map name, geographic bounds, building count, estimated faces, solid brushes and clipnodes, and campaign links. Each tile is recentered on its own bounds, so a whole city can compile as a set of smaller maps. Campaign linking requires `-map`, a GoldSrc profile, and no rotation; it adds paired `trigger_changelevel` and `info_landmark` entities on shared tile edges. Start the game on one tile and walk across an edge to load its neighbor. `--tile-max-faces` is an estimate that includes the six shell boxes; a tile holding one unusually complex building can still exceed the budget and is reported as a warning. The clipnode budget is the binding one for real extracts: it is estimated from the source face-plane count at the worst measured cost, and the split follows road and barrier vertices as well as buildings, so a dense road network is divided rather than counted as free.

3. Open the generated `.vmf` in Hammer 4.x / Hammer++, the `.map` in VHE 3.x, J.A.C.K., or TrenchBroom, or the `.obj` in a 3D editor. The exporters add a sky/ground shell, a `light_environment`, and a player spawn; for the `cs16` profile a `func_buyzone` brush entity is also emitted at the spawn position so the map is playable in Counter-Strike 1.6. Buildings are written as `func_detail` entities in Source VMF output so their walls are merged into the world at compile time instead of splitting visleaves; `--no-func-detail` writes them as world brushes for a Hammer user who wants to group or edit them by hand. Buildings and the enabled import layers (roads, water, railways, vegetation, signs, power lines, boundaries, routes, indoor mapping — see **Import layers** above) are read from OSM at real-world scale: sizes come from tags such as `width`, `gauge`, `height`, and `voltage` where present, with realistic defaults otherwise, centralized in `RealisticDimensions` and `BuildingVerticalExtent` (buildings without `height`/`building:levels` use their `building=*` kind: `apartments` 15 m, `house` 6 m, `garage` 3 m); lane widths of 3.0 m (local) to 3.75 m (motorway/trunk), default carriageways from 6.5 m (residential) to 15 m (motorway), tree trunks/crowns scaled by the tagged or default 10 m height, flush rails and no ballast slab under a street tram but a full ballast prism under rail, 5.5–8 m overhead wires, and administrative boundaries drawn as painted ground lines rather than walls. `natural=tree` nodes become tree brushes in `.map` and `prop_static` entities in `.vmf`; `natural=wood` and forest areas get a ground patch plus trees scattered across the footprint. Street furniture uses real sizes from `RealisticDimensions`: a 1.8 m bench with a 0.45 m seat and back to 0.9 m, a cafe table with two chairs under a 2.6 m parasol, a 2.2 m memorial on a base, a 1.0 m pedestal with sculpture, a 1.6 m toilet kiosk, a based 2.8 m pole with an arm carrying a 0.7×0.5 m shop-sign plate, a park board on two 2.0 m posts, a 3.0 m stop pole, and 1.0 m bollards / 1.5×0.6 m blocks. Mirrored Arnis property families add drinking fountains, vending machines, ATMs, recycling containers, bicycle racks, shelters, fountains, picnic tables, masts, chimneys, water towers, silos, storage tanks, wells, lighthouses, cranes, wayside crosses and shrines, pyramids, fire hydrants, billboards, advertising columns, poster boxes, flagpoles, information boards, street lamps, power towers, wind turbines and solar panels, with a tagged `height` overriding the realistic default on tall structures. A multipolygon building's inner rings are cut out as courtyards, so a block with an enclosed yard has real walls around an open hole instead of a solid fill; OSM `ele` samples anchor buildings, roads, water, and props to a local ground datum, while a continuous terrain mesh is not generated yet.
   **Count the output:** add `--stats` to print a table of brushes, plane definitions and entities per source layer, and the face count of every texture, for each `.map` written. The totals match the summary line, so the numbers in `docs/VERIFICATION.md` come from one run instead of hand greps.

   **Preview a tile without the game:** `mappreview <tile>.map --out tile.png` draws the world brushes from above into a PNG. Each brush is filled with the colour of the texture on its top face, taller shapes are painted last so they cover what is under them, and sky brushes are left out so the image frames the map. The console prints the colour of every texture in the image, and `--width` sets the pixel width (default 1600). Use it to check shape and layout right after an export, without launching the game.

   **Inspect a compiled map:** `bspinfo <map.bsp>` auto-detects GoldSrc BSP30
   and Source VBSP v19/v20. It prints version, bounds, geometry/texture/entity
   stats, compressor warnings and an optional ASCII map; `--json` and
   `--entities` are supported for both formats. Corrupt or unsupported files
   report `error: ...` and exit with status 2. See
   [the BSP format reference](docs/FORMATS_BSP.md).

   **Spawn safety:** the exporter places the spawn at the centre of the shell interior, so it matches the middle of the map instead of a corner, then probes the player hull there against every world brush. If the centre lands inside a tree, pole or building, the spawn and the `cs16` `func_buyzone` move together to the nearest free point on expanding rings. A spawn inside solid geometry kills or traps the player on load, and a tiled run hides the bad tile among the good ones.

4. Compile and run the map with your game's tools. The `.map` files use stock GoldSrc texture names when the `hl1`/`cs16`/`sven`/`xash` profile is selected; set `--wad halflife.wad` (or your WAD list) in the worldspawn if your compiler expects it. Compiler stages receive `-threads <n>` using all available logical processors by default; override it with `--threads <n>` or the GUI's **Compiler threads** field. For Sven Co-op SDK, AVX2 compiler variants are selected automatically when the CPU supports AVX2 and those executables exist. Dense regions can still hit compiler plane, vertex, or collision-hull limits even when coordinates fit. Scale changes bounds and may change compiler splits, but does not remove source features; for complexity-limit failures, reduce the OSM area or building detail. See [engine limits](docs/ENGINE_LIMITS.md).

## Development

```bash
dotnet build Osm2ValveMaps.sln --configuration Release
dotnet test Osm2ValveMaps.sln --configuration Release
dotnet run --project src/Osm2ValveMaps.Gui
```

The test project writes `xunit.runner.json` into its output folder so a run uses
half of the logical cores (`maxParallelThreads`). Override it with
`dotnet test -p:TestThreads=4` or the `TEST_THREADS` environment variable.

The xUnit tests in `tests/Osm2ValveMaps.Tests` cover OSM parsing, measurement tags, convex partitioning, projection, shell bounds, each exporter, the CLI, the shared conversion service, GUI view-model behavior, settings persistence, and headless Avalonia rendering. CI restores, builds, runs the tests, publishes both the CLI and GUI as self-contained .NET NativeAOT native executables, smoke-tests the published CLI binary, and packages Linux/Windows archives containing both the CLI and GUI.
