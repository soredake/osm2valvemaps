# `.map` and `.vmf` — Valve map source formats

This document covers the two editable map source formats the converter writes:
Valve 220 `.map` for GoldSrc profiles (`hl1`, `cs16`, `sven`, `xash`) and VMF
`.vmf` for Source (`hl2`). The exporter implementations are
`src/Osm2ValveMaps.Core/Exporting/MapExporter.cs` and `VmfExporter.cs`; shared
sizing is in `Mapping/RealisticDimensions.cs` and `Exporting/ExportHelpers.cs`.

## 1. Valve 220 `.map` grammar

A `.map` file is plain text. The converter writes a small comment header
(`// Game:`, `// Format: Valve`), a `{ ... }` block, a `{ ... }` world block,
then independent entity blocks. Sides and entities are separated by lines.

```text
// Game: Sven Co-op
// Format: Valve

{
"wad" ""
"classname" "worldspawn"
"mapversion" "220"
"skyname" "sky_day01_01"

{
( 2261 -54 0 ) ( 2073 -158 0 ) ( 2073 -158 90 ) C1A0_LABW7 [ -0.875 -0.484 0 0 ] [ 0 0 -1 0 ] 0 1.0 1.0
... five more face lines ...
}

... more brushes ...
}

{
"classname" "light_environment"
"origin" "0 0 364"
...
}

{
"classname" "info_player_start"
"origin" "-398 0 36"
...
}
```

- Coordinates are Hammer/GoldSrc units: `X east`, `Y north`, `Z up`.
- A brush is one `{ ... }` block with one plane line per face. Each face is
  three points `(x y z)` on the plane in clockwise order as seen from outside,
  followed by the texture name, the texture `[u-axis]` and `[v-axis]` with
  offset and scale, rotation, and U/V scale. The exporter writes the standard
  Valve 220 form `[ux uy uz uoffset] [vx vy vz voffset] 0 1.0 1.0`. In Valve
  220 the axes encode rotation, so the rotation token is informational (VHLT
  ignores it and forces 0). GoldSrc Valve 220 has no lightmap-scale field; do
  not add one. The old Worldcraft 2.1 form without brackets is only read when
  `mapversion` is below 220.
- The texture axes are an orthonormal basis inside each face plane. The exporter
  projects the requested U/V directions onto the plane, so sloped faces such as
  tapered tree trunks and crowns are parallel-projected without shear instead of
  using a world-vertical V axis that lies outside the plane. The compiler
  requires the `[ ... ]` brackets; a missing bracket fails with
  `missing '['`/`missing ']' in texturedef.
- Brushes must be convex. Non-convex footprints are split into convex parts by
  `ConvexPartitioner` (Bayazit) before writing. Building prisms write side
  faces from the footprint, plus roof and ceiling planes computed from fixed
  triangles on the horizontal planes (the plane normal and texture axes define
  the infinite plane, so the triangle position only sets the plane).
- The converter writes coordinates rounded to 6 decimal places (trailing zeros
  trimmed, invariant decimal point; `Vec3.Format`), which removes float noise
  while keeping sub-millimetre precision. Parts that collapse after rounding are
  omitted and counted as "degenerate part(s)" in the CLI summary.
- A brush side with a sky texture is not a special entity; the engine uses the
  brush contents and the world `skyname` key. The sky shell uses the texture
  named by `--sky` (default `SKY`).
- A .map is Z-up like Quake: X is east, Y is north and Z is height. Anything that
  reads the file back (`bspinfo`, `mappreview`) must use Z as height.

### Valve 220 conformance checklist

Verified against the TWHL VERC MAP specification, VHLT-V34 `hlcsg/map.cpp`,
ericw-tools `qbsp/map.cc`, ericw-tools/Sledge writer output and the ZHLT common
mapping problems guide. Status is what `MapExporter.cs` emits today.

| Element | Requirement | Exporter status |
| --- | --- | --- |
| File framing | `//` comments to end of line; entities and brushes are `{ ... }` blocks; tokens are whitespace-delimited lines. | Writes `// Game:` / `// Format: Valve` header, blank line, then blocks (`MapExporter.Export`). Pass. |
| Worldspawn | Must be the first entity. Required keys `classname` = `worldspawn` and, for Valve 220 syntax, `mapversion` = `220`. VHLT selects the face parser from `mapversion`, so it must appear before any brush; keys after brushes are rejected with `Error: ParseEntity: Keyvalue comes after brushes.` | First block, `wad`/`classname`/`mapversion`/`skyname` before any brush (`MapExporter.Export`). Pass. |
| Worldspawn optional keys | `wad` (quoted WAD paths, `;`-separated), `skyname`, `sounds`, `MaxRange`; compiler keys such as `zhlt_*`. | Writes `wad` (may be empty) and `skyname`; omits `sounds`/`MaxRange`. Pass (optional). |
| Entity syntax | `"key" "value"` pairs, one per line or whitespace-separated. No escape sequences are defined by the parsers; values are quoted tokens. | Fixed strings; material/option validation rejects whitespace, quotes and backslashes in texture names (`MapOptions.ValidateMaterialName`). Pass. |
| Entity ordering | `worldspawn` first; point and brush entities independent afterwards. Brush entities use a unique `model` `*N` per brush entity. | `light_environment`, spawn, optional `func_buyzone` (`model *N`), campaign gate pairs. Pass. |
| Brush entity origin | ZHLT reads an `origin` key on entities; an `ORIGIN`-textured brush is the editor-native pivot. Static axis-aligned brush entities do not need one. | `func_buyzone` writes an `origin` key plus a solid brush (`MapExporter.Export`); compiles as a brush model. |
| Brush validity | Convex solid, at least four faces; every face has three distinct non-collinear points; faces wound clockwise seen from outside (outward normal). No coplanar/duplicate faces, no zero-area planes. | Convex partition (`ConvexPartitioner`); box/prism faces ordered outward; fixed roof triangles. Pass. |
| Face contents | All faces of one brush must use the same contents class (solid, water, slime, sky, origin); mixing fails with `mixed face contents`. Water brushes use only water textures. | Palette enforces one material per brush role; sky shell uses `SKY` on all faces; water uses `!WATER1` on all faces. Pass. |
| Coordinates | GoldSrc world units; Z up. Default limit ±4096 (`hl1`/`cs16`), profile-specific larger bounds otherwise. | Checked against profile bounds before writing; rounded to 6 decimals (`Vec3.Format`). Pass. |
| Face line | `( x y z ) ( x y z ) ( x y z ) TEXTURE [ ux uy uz ushift ] [ vx vy vz vshift ] rotation uscale vscale`. | `WriteFace` writes exactly this form (`MapExporter.WriteFace`). Pass. |
| Texture name | Single token, no whitespace, ≤15 characters for GoldSrc WAD3 names. | Enforced by `MaterialPalette.ValidateGoldSrcName` (`MapOptions.ValidateGoldSrcName`). Pass. |
| Texture axes | U/V axes in the face plane; GoldSrc Valve 220 projects along the face normal (parallel projection). Brackets are mandatory (`missing '['` / `missing ']'` compiler errors). | Orthonormal in-plane basis via Gram-Schmidt (`MapExporter.TextureAxes`); axes written with shift 0. Pass. |
| Trailing face numbers | `rotation uscale vscale`; rotation is ignored by VHLT for Valve 220 (axes encode rotation). There is no GoldSrc lightmap-scale field; extra Quake2 surface/contents tokens do not belong in GoldSrc maps. | Writes `0 1.0 1.0`; no extra fields. Pass. |
| Precision | Decimals accepted by `atof`; avoid sub-float noise. | 6 decimals, trailing zeros trimmed, invariant decimal point (`Vec3.Format`). Pass. |
| Face IDs / grouping | Valve 220 has no face IDs; visgroups/groups are editor metadata or compiler `zhlt_*` keys. | None written. Pass (not required). |

Known compiler-side constraints not enforced by the exporter: avoid extreme
texture scales (roughly >100 causes `Bad Surface Extents`), keep brushes inside
`±4096` on default profiles (`brush outside world`), and stay under
`MAX_MAP_PLANES`/`MAXPOINTS` by tiling. See "Known compilation errors and
fixes" below.

### Looking at a map without the game: `mappreview`

`mappreview <file.map> --out <image.png> [--width <pixels>]` draws the world
brushes from above. For each brush it takes the plane with the largest upward Z
normal, builds that face's polygon from the brush volume, fills it with the
colour of that texture and strokes the outline in a darker shade. Brushes are
painted from low Z to high Z, so a roof covers the walls under it. Sky brushes
are left out, so the image frames the map and not the shell. The image is drawn
at twice the requested width and box-filtered down, which softens the edges.
The PNG is written with stored deflate blocks, so it is larger than a normal PNG
(about 3 bytes per pixel) but needs no image library.

Colours are fixed per stock texture: `OUT_ROOF4` red-brown, `OUT_WALL1A` light
grey, `C1A0_LABFLRB` blue-grey, `OUT_GRAVEL` tan, `OUT_PAVE2` dark grey road,
`OUT_PAVE1` yellow route, `OUT_GALV1` steel, `OUT_SHRB1` green crown,
`TRRM_WOOD` brown trunk, `OUT_GRND1` grass. Any other texture gets a colour from
its name hash. The console prints the legend for the textures in the image.

### Brush geometry written by the converter

| Source layer | Brush shape | Materials |
| --- | --- | --- |
| Building part | Extruded convex footprint from `min_height` to `height`; non-flat `roof:shape` adds a pyramid cap brush per convex part | sides `--wall`, top `--roof`, bottom `--ceiling` |
| Shell | Six axis-aligned boxes: four sky side walls, roof, ground slab | `--sky`, ground `--ground` |
| Road / path | One box prism per centreline segment, width from `width`/`lanes`/type | top `--road`, sides `--wall`, bottom `--ground` (road colour from `--road`) |
| Railway | Ballast ribbon plus two steel rail ribbons at half gauge | `--rail-bed`, `--rail-steel` |
| Water body | Footprint prism or ribbon at `-0.2..0.02 m`; all faces use the water texture | `--water` |
| Landuse | Ground prism at `-0.05..0.04 m` | top `--grass` for grass surfaces (park, garden, pitch, playground, grass/meadow, nature reserve, stadium/sports centre), `--road` for `parking`, `--ground` otherwise; sides `--ground` for grass, `--wall` otherwise |
| Tree | Tapered octagonal trunk (45% of height) plus one tapering canopy cone (shape shared with the OBJ exporter, from `RealisticDimensions.TreeCrownFor`) | trunk `TRRM_WOOD`, canopy `OUT_SHRB1` (foliage) |
| Forest / grass / scrub | Convex partition of the polygon as a thin ground patch | `--ground` / `--grass` / wall |
| Power line | Thin suspended ribbon from `height-0.08 m` to `height` | `--roof` |
| Boundary | Painted ribbon `0.35 m` wide, `-0.03..0.03 m` | `--fence` |
| Barrier / fence | Ribbon `0.3 m` wide from ground to `height` | `--fence` |
| Route | Ribbon `1.2 m` wide at `0.12..0.2 m` over the member road | `--route` |
| Indoor passage | Floor slab and two side walls `2.8 m` high | `--ceiling`, `--wall` |
| Point features | Posts, sign plates, signal masts, zebra stripes, bus shelters, gates, poles, entrances, street lamps, and real-sized street furniture: bench (1.8 m seat at 0.45 m with back to 0.9 m), cafe table (0.8 m at 0.75 m) under a 2.6 m parasol at 2.2 m, memorial (1.2×0.3×2.2 m stele on a base), artwork (0.6 m sculpture on a 1.0 m pedestal), toilet kiosk (1.6 m booth, 2.4 m + roof), waste bin (0.5 m), shop sign (2.8 m pole, 0.7×0.5 m plate), park board (1.2×0.8 m on two 2.0 m posts), stop pole (3.0 m + 0.5 m flag), bollard/block/kerb; the remaining Arnis property families (drinking water, vending machine, ATM, recycling container, bicycle parking, shelter, fountain, picnic table, mast/tower, chimney, water tower, silo, storage tank, water well, lighthouse, crane, wayside cross/shrine, pyramid, summit cross, fire hydrant, billboard, advertising column, poster box, flagpole, information board, power tower, wind turbine, solar panel) share `PointPropBuilder` boxes and honour a tagged `height` on tall structures; oriented by `direction` or the nearest way tangent (`.map`/`.vmf`; OBJ places parts unrotated) | palette wall/roof/ground/ceiling (frames/posts `--wall`, seat/plate/canopy/pedestal top `--roof`); VMF uses `building_template` wall/roof materials, OBJ `wall_mat`/`roof_mat` |

After the world block is written, the exporter reads it back and drops every
brush that another solid brush fully covers: exact duplicates from OSM (several
stops at one node, a route drawn twice) and features that land inside the ground
or sky shell. Such a brush is never drawn and adds nothing to collision. The
count of dropped brushes is reported as `dropped N hidden brush(es)`.
`MapExportResult.HiddenBrushesRemoved` carries it for callers.

Default GoldSrc palette (all names ≤ 15 characters, checked by
`MaterialPalette.ValidateGoldSrcName`):

| Slot | Default | Notes |
| --- | --- | --- |
| wall | `OUT_WALL1A` | halflife.wad, brick wall |
| roof | `OUT_ROOF4` | halflife.wad, dark flat roof |
| ceiling | `C1A0_LABFLRB` | halflife.wad, interior ceiling panel |
| ground | `OUT_GRAVEL` | halflife.wad, grey gravel terrain |
| sky | `SKY` | halflife.wad / engine sky |
| water | `!WATER1` | liquids.wad, WAD3 type 0x43; all faces of a water brush must use a water texture or CSG fails with "mixed face contents" |
| grass | `OUT_GRND1` | halflife.wad, grass/soil ground |
| road | `OUT_PAVE2` | halflife.wad, dark asphalt |
| rail bed | `OUT_GRAVEL` | halflife.wad, gravel ballast |
| rail steel | `OUT_GALV1` | halflife.wad, galvanized steel |
| fence / barrier | `OUT_WALL8` | halflife.wad, concrete barrier |
| route ribbon | `OUT_PAVE1` | halflife.wad, lighter asphalt overlay |
| tree canopy | `OUT_SHRB1` | halflife.wad, green foliage |
| tree trunk | `TRRM_WOOD` | halflife.wad, bark/wood |

### Entities written

| Entity | Keys | Notes |
| --- | --- | --- |
| `worldspawn` | `wad`, `mapversion` 220, `skyname`, palette keys used by tests | Always the first block. `"wad"` is the `--wad` value; the compiler stage resolves relative entries against its WAD search directories and appends auto-detected WADs in the staged copy. |
| `light_environment` | `origin`, `angles` `0 345 0`, `pitch` `-60`, `_light`, `_ambient` | GoldSrc accepts these keys through ZHLT/VHLT compilers. |
| `info_player_start` | `origin` above the ground | GoldSrc player origin is centred on the hull (`+36` units above ground); Source uses feet height (`+1`). CS 1.6 profiles use `info_player_deathmatch`. |
| `func_buyzone` | `origin`, `angles` `0 0 0`, `model` `*N` | Written only for the `cs16` profile. A 256×256×128 unit brush entity centred on the player spawn; AAATRIGGER material. Team is left at the default so both teams can buy. |
| `info_landmark`, `trigger_changelevel` | campaign link pair per shared tile edge | Written only with `--tile auto --link campaign`. |

## 2. VMF (`.vmf`) grammar

VMF is Valve's key-value text format with nested `{ }` blocks. Format 100
VMFs use a `versioninfo` block (`"editorversion" "400"`, `"editorbuild"`,
`"mapversion"`, `"formatversion" "100"`, and `"prefab" "0"` for a map or
`"1"` for a prefab). Other top-level blocks found in Hammer VMFs include
`visgroups`, `viewsettings`, `world`, `entity`, `hidden`, `cameras`, and
either `cordon` (pre-L4D single-cordon form) or `cordons` (post-L4D plural
block with multiple cordons; a real L4D2 sample has `"active" "0"`). The
Source SDK 2013 VBSP baseline only registers root handlers for `world` and
`entity` and ignores other root keys; it applies cordons only from a `.vmm`
manifest, not from a normal `.vmf`. Hammer still expects the metadata above.

The exporter writes:

- `versioninfo` with `"editorversion" "400"`, `"editorbuild" "8860"`,
  `"mapversion" "1"`, `"formatversion" "100"`, `"prefab" "0"`.
- `visgroups`, `viewsettings` (`bSnapToGrid`, `bShowGrid`,
  `bShowLogicalGrid`, `nGridSpacing`, `bShow3DGrid`), and `world` with
  `id`, `classname` `worldspawn`, `mapversion`, `skyname` and `solid`
  blocks. Source profiles also write `detailvbsp` (`detail.vbsp`) and
  `detailmaterial` (`detail/detailsprites`) on worldspawn so VBSP can scatter
  detail sprites on materials whose VMT declares `%detailtype`; this adds no
  brushes or entities. Each solid has an `id`; side blocks carry `plane` (three points),
  `material`, `uaxis`, `vaxis`, and `lightmapscale`. The Source SDK 2013
  VBSP side parser reads `plane`, `material`, `uaxis`, `vaxis`,
  `lightmapscale`, `contents`, `flags`, `id`, `smoothing_groups`, and
  `dispinfo` (the exporter writes the geometry subset it needs).
- Entity blocks with `id`, `classname`, `origin` / `angles` / `spawnflags`,
  and key/value properties. HL2 profiles use Source materials
  (`building_template/*`, `concrete/*`, `nature/grassfloor002a`,
  `concrete/concretefloor028c`, `nature/water_canals_water_clear`,
  `tools/toolsskybox`) and
  write `prop_static` for trees. Point props use the same wall/roof materials
  as buildings, and the shared `PointPropBuilder` geometry (including tagged
  heights) is emitted as world brushes in both `.map` and `.vmf`; landuse areas
  use grass (`nature/grassfloor002a`), road
  (`concrete/concretefloor028c`) or ground (`concrete/concretefloor005a`).
  HL2 ships `nature/grassfloor001a.vtf` without a matching `.vmt`, so
  `grassfloor002a` is used as the default valid grass material; `asphalt_001a`
  and `water/water_grey01` are not shipped either, so `concretefloor028c`
  (City 17 street asphalt) and `water_canals_water_clear` are used instead.
- VMF is also validated in tests by parsing it back and by the Avalonia preview.

### Target notes: Synergy and Left 4 Dead 2

- **Synergy:** mounts HL2 content (`|hl2_root|` in `synergy/gameinfo.txt`), so
  `sky_day01_01`, HL2 materials, and `prop_static` tree models are available.
  Synergy's `bin/GameConfig.txt` sets `info_player_coop` as Hammer's default
  point entity and `func_detail` as the default solid entity; all 21 shipped
  Synergy maps are BSP v20, with 14 containing `info_player_coop` and 12
  containing `info_player_start`. There is no separate `synergy` export
  profile; the `hl2` profile's VMF targets content Synergy mounts.
- **Left 4 Dead 2:** L4D2 VMFs are also format 100, but L4D2 does not mount HL2
  content. A real L4D2 Hammer sample (`editorbuild 9520`) uses
  `skyname "sky_l4d_rural02_hdr"`, uppercase L4D2 materials such as
  `DEV/DEV_WATER2` and `CONCRETE/BLACKTOP_EXT_04`, and
  `info_survivor_position`; the current `hl2` exporter's sky, materials, and
  tree model are not valid L4D2 assets. Initial player spawning in L4D2 uses
  `info_player_start`; `info_survivor_position` is only for intro/finale or
  forced survivor placement. A playable L4D2 map additionally needs a
  navigation mesh with `PLAYER_START` for campaign starts (the Director also
  needs a nav mesh to spawn infected). Do not treat the current VMF output as
  L4D2-playable without retargeting. Compiler lump baselines and BSP v21
  differences are in `docs/ENGINE_LIMITS.md` and `docs/FORMATS_BSP.md`.

VMF is only valid for the `hl2` profile in the CLI; `-map` writes `.map` and is
not allowed for `hl2`. The GUI enforces the same rule.

## 3. Scale, bounds and profiles

- `--scale <factor>` multiplies the profile default: 52.49 HU/m for Source and 39.3675 HU/m for GoldSrc (`MapOptions.UnitsPerMeter`, before applying the multiplier).
  A feature tagged `width=7` metres becomes `7 × 30 × scale` units.
- Coordinates are validated against the profile's world limit before writing:
  `hl1`/`cs16` ±4096, `sven` ±131072 (needs `largemap_aware`), `xash` ±16384
  (Big World), `hl2` ±16384. An error suggests a smaller `--scale`.
- Real-world defaults live in `RealisticDimensions` (lane widths 3.0–3.75 m,
  carriageways 1.8–16 m, tree height 12 m default / 1–40 m, trunk radius
  1.7% of height clamped to 0.05–0.45 m, canopy radius 25% of height
  clamped to 0.7–6.5 m, ballast gauge + 1.2 m for tram/subway or + 2.8 m for rail).
- `--bounds minLat,minLon,maxLat,maxLon` crops before projection: polygons are
  clipped to the rectangle edge and recentres the projection on the crop. Tile
  exports use each tile's bounds as their projection centre, so every tile map
  is centred near `(0,0,0)`.

## 4. Tiling and campaign links

`--tile auto` calls `TilePlanner.Plan` with two budgets:

| Budget | Default | Meaning |
| --- | --- | --- |
| `--tile-max-faces` | 4000 | Estimated source face definitions per tile, including the 36 shell faces. |
| `--tile-max-clipnodes` | 24575 | Estimated GoldSrc collision-hull clipnodes (75% of the 32,767 ceiling). |

`TileCostEstimator` counts every placed feature that becomes world geometry:
building parts, road segments, water, landuse, railways, barriers, power lines,
boundaries, routes (per segment), indoor passages/areas, points, restrictions,
and vegetation (trees = 4 brushes / 40 planes each, patches = convex partition).
Line features are assigned to the tile containing their middle vertex, matching
`MapLayout`'s region filter. Route ribbons are split per edge and filtered by
each edge midpoint, so a bus route that crosses a tile boundary is cut there
instead of copying the whole way into one tile. Linear layers (roads, waterways,
railways, barriers, power lines, boundaries, indoor passages, route members) are
clipped to the tile rectangle with Liang–Barsky in geographic degrees, so long
ways do not stretch a tile into its neighbours. Polygons (buildings, water,
landuse, vegetation, indoor areas) are clipped at the tile edge with
Sutherland–Hodgman in degrees; a polygon completely outside the tile is skipped
silently. A building's area-weighted ring centroid, computed from coordinates
shifted by the first vertex, keeps the raw lon/lat shoelace formula precise at
longitudes near ±70° (a small building’s centroid can jump hundreds of metres
and land in the wrong tile, which made hlbsp crash on NYC tile 75).
Scattered forest trees are
filtered by each tree's geographic position, so they do not duplicate across
tiles.

`TilePlanner` splits a region by the positional median of feature positions
on the axis the failing cost spreads along (latitude or longitude), recursively
until both budgets fit or no interior split is possible. A leaf that still
exceeds a budget is reported with `warning: tile ...` and recorded in the
manifest.

Outputs: `<stem>_tile_NNN.map` (plus `.vmf`/`.obj` if requested) and
`<stem>.tiles.json`. The manifest records `faceBudget`, `clipnodeBudget`,
each tile's bounds, building count, estimated faces/brushes/clipnodes, and
campaign links. `--link campaign` adds paired `trigger_changelevel` and
`info_landmark` entities on shared edges (requires GoldSrc, `-map`, rotation 0).
Compilers need `largemap_aware` in `liblist.gam` for Sven maps beyond ±4096.

## 5. Compilation pipeline

The CLI (`--compile`) resolves compilers in `Compiling/ToolchainResolver.cs`:

| Profile | Toolchain | Stages |
| --- | --- | --- |
| `hl1`, `cs16`, `xash` | SDHLT (`sdHLCSG`, `sdHLBSP`, `sdHLVIS`, `sdHLRAD`, x64 preferred, `_x64.exe`) | CSG → BSP → VIS → RAD |
| `sven` | Sven Co-op SDK compilers (`SC-CSG`, `SC-BSP`, `SC-VIS`, `SC-RAD`; AVX2 builds preferred when the CPU supports AVX2) | CSG → BSP → VIS → RAD |
| `hl2` | Source SDK 2013 (`vbsp`, `vvis`, `vrad`) | VBSP → VVIS → VRAD |

For Synergy, point VBSP at the folder containing `gameinfo.txt` with
`-game "<Synergy>\synergy"`; running `Synergy\bin\vbsp.exe` without
arguments falls back to auto-detection and fails with `Unable to find
gameinfo.txt.` plus that `-game` hint. Left 4 Dead 2 compile tools were not
available for local verification; see `docs/ENGINE_LIMITS.md` for the
provisional shared baseline.

Tool search uses `--tools`, environment variables (`SDHLT_DIR`, `SVEN_SDK_DIR`),
Steam common directories (`Sven Co-op SDK/mapping/compilers`, `Half-Life 2/bin`),
`PATH` and the current directory. A missing stage is an error naming every
missing executable. SDHLT builds ship `sdhlt.wad`; the Sven SDK ships the
`SC-*` tools. For SDHLT the `-worldextent` option is passed for `xash`.

GoldSrc CSG is called as `-threads N [-console 0] -nowadtextures [switches] <staged>.map`.
BSP/VIS/RAD run on the same base name in a temporary staging directory. WAD
search paths come from the explicit `--game-dir`, auto-detected game folders
(`Half-Life/valve`, `Half-Life/cstrike`, `Sven Co-op/svencoop`), the map's
folder and the tool folder. Auto WADs for GoldSrc include `halflife.wad`,
`liquids.wad`, `cstrike.wad` (cs16), `svencoop.wad`/`svencoop1.wad` (sven),
`zhlt.wad` and `sdhlt.wad`. Before CSG the staged copy rewrites the worldspawn
`"wad"` key to absolute paths of existing WADs. A missing texture in the
readable WADs produces a warning; CSG itself fails with "texture X not found"
when the texture is referenced and absent from the staged WAD list.

`--no-vis`/`--no-rad` skip stages; `--fast-vis`/`--fast-rad` pass `-fast`.
`--only-ents` and `--incremental-rad` copy the existing destination BSP into
staging first and pass `-onlyents`/`-incremental`. `--threads` defaults to all
logical processors. The finished BSP is copied atomically to `--maps-dir`, the
game folder's `maps` directory, or next to the source.

## 6. Known compilation errors and fixes

| Error | Cause | Fix |
| --- | --- | --- |
| `Exceeded MAX_INTERNAL_MAP_PLANES` | Too many source face planes (dense roads/layers) | `--tile auto`, drop layers (`--no-layers`/`--layers ...`) or use `--no-import-roads` |
| `Exceeded MAX_MAP_CLIPNODES` / `MAX_LEAF_FACES` | Tile too dense for collision hulls or one leaf has too many faces | Smaller `--tile-max-clipnodes`, `--tile auto`, less area, or `--no-import-roads` |
| `texture X not found` | Texture absent from all WADs passed to CSG | Add the WAD (`--wad`), point `--game-dir` at the game, or override `--water/--wall/...` |
| `mixed face contents` | One brush mixes water (or other special) texture with solid texture | All faces of a water brush must use the water texture (the exporter does this) |
| `brush outside world` | Coordinates exceed the profile's bounds | Smaller `--scale`, smaller `--bounds`, or a larger-world profile (`sven` with `largemap_aware`) |
| VIS/RAD very slow on open city tiles | Many sunlight lightmap patches on large open ground/sky faces | `--fast-vis --fast-rad`, `--no-vis`/`--no-rad` for geometry-only checks, or more tiles |

## 7. Inspecting the result

After compile, run `bspinfo <map.bsp>` (see `docs/FORMATS_BSP.md`). It lists the
world dimensions in units and metres, entity counts and positions, texture
names with pixel size in metres estimated at the conventional 30 HU/m, per-texture face counts and area,
and a top-down ASCII view. Use it to check that roads, water, trees, rails and
signs appear at realistic sizes and with the expected materials.
