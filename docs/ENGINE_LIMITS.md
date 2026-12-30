# Engine and map limits

Reference for the coordinate bounds, compiled-map budgets, and entity limits that
matter when `osm2valvemaps` turns OpenStreetMap geometry into a playable map.
Limits depend on the game, the engine branch, and the compile tools, so every
number below is tied to the baseline it applies to.

Last checked: 2026-12-30.

## Quick comparison

| Target | World geometry bounds (per axis) | Side length at profile default | Default edicts | Hard entity ceiling | Entities in BSP lump | Textures | Map models |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **Half-Life 1** (vanilla GoldSrc) | ±4,096 | 208 m | 1,200 (900 before Nov 2023) | 2,048 | 1,024 (legacy tools) | 512 | 512 (legacy tools: 400) |
| **Counter-Strike 1.6** (vanilla GoldSrc) | ±4,096 | 208 m | 1,800 | 2,048 | 1,024 (legacy tools) | 512 | 512 (legacy tools: 400) |
| **Sven Co-op 5.x** (Svengine) | ±131,072 with `largemap_aware` | 6.66 km | 8,192 (unstable past ~2,500) | 8,192 | n/a (8,192-edict cap) | 2,048 | 4,096 |
| **Xash3D FWGS** | ±4,096 default; Big World can carry roughly ±16k–±32k | 208 m default | 1,200 default | 8,192 | 8,192 (network limit) | 2,048 | 2,048 |
| **Half-Life 2** (Source SDK 2013) | ±16,384 | 625 m | 4,096 total (2,048 networked + 2,048 non-networked) | 4,096 in the HL2 branch | 8,192 (`MAX_MAP_ENTITIES`) | 1,024 | 1,024 |
| **Synergy** (Steam app 17520; custom Source build, BSP v20) | ±16,384 (HL2/Source 2013 baseline; not independently verified in the Synergy engine) | 625 m | HL2 4,096 total is a conservative baseline; Synergy cap not published | Not verified; 32 players since 2024, 64 since Dec 2026 | 8,192 shared baseline (not verified in Synergy tools) | 1,024 shared baseline | 1,024 shared baseline |
| **Left 4 Dead 2** (Left 4 Dead engine branch, BSP v21) | ±16,384 (shared Source 2009 baseline; provisional, no local tools) | 625 m | 2,048 networked + 2,048 internal server-only (4,096 table) | 2,048 networked (vanilla protocol) | 8,192 shared Source 2009 baseline (provisional) | 1,024 shared baseline | 1,024 shared baseline |

Notes:

- Side lengths use each profile's default conversion: GoldSrc targets use 39.37 HU/m (52.49 × 0.75); Source uses 52.49 HU/m. The optional `--scale` multiplier changes these values proportionally. For comparison, at the old 30 HU/m scale the same spans were larger; at 39.37 HU/m they are about 208 m, 416 m, 6.66 km, and 1.66 km for the targets above.
- Edicts are runtime entity slots, not the number of entity blocks in the
  `.map`. Lights, spawn points, brush entities, and entities spawned by the
  game all share the same pool.
- The `.map` source format has no map-wide size clamp of its own. The bounds
  are enforced by the compile tools and the engine's BSP loader and network
  protocol.

## Units and scale

GoldSrc, Xash3D, and Source all use Hammer/Quake units. Valve's documentation
describes a unit as *loosely* about 1 inch (2.54 cm), with the usual caveat
that the scale is not metrically exact; treat units-per-metre as an explicit
project setting rather than an engine fact. For reference:

- A standing player hull is 32 × 32 × 72 units in GoldSrc and Half-Life 2.
- Source's coordinate space is 32,768 units wide but its network coordinates
  are sent with 1/32-unit precision in single-player (see below).
- When converting OSM metres, check generated geometry against the bounds
  **after** scaling. A city centre chosen as origin does not move the engine's
  world bounds; they stay centred on `(0, 0, 0)` of the compiled map.

# GoldSrc family

## Half-Life 1 and Counter-Strike 1.6 (vanilla GoldSrc)

### Coordinates

- World geometry is limited to **±4,096 units** on X, Y, and Z, an 8,192-unit
  cube. Brushes outside that range are clipped by the compiler or fail with a
  "brush outside world" style error.
- Stock client/server coordinates are written as signed 16-bit values scaled
  by 8 (`value * 8`), which is where the ±4,096-unit limit comes from.
- The stock delta rules allow **players** to move out to about ±8,192 units;
  this is a special case for the player entity, not usable map space.
- With the 39.37 HU/m GoldSrc profile default the usable span is about **208 m** per axis.
  A 1 km × 1 km city area cannot fit without either rescaling, splitting into
  several maps, or targeting an engine with extended coordinates.

### Edicts

| Game | Default `MAX_EDICTS` | Notes |
| :--- | :--- | :--- |
| Half-Life 1 | 1,200 | Raised from 900 by the November 2023 25th Anniversary update; 900 on older/WON builds. |
| Counter-Strike 1.6 | 1,800 | Set through `liblist.gam`; older GoldSrc baselines used 900. |
| Any stock GoldSrc game | 2,048 | Protocol ceiling: an 11-bit entity index. Do not design against more. |

The 2,048 ceiling is shared by all stock GoldSrc games. A CS 1.6 map that
spends its 1,800 slots on lights and decoration can still run out once players,
weapons, dropped items, and map logic spawn.

### Compiled BSP budgets

Compile-tool limits differ between the original HLSDK tools and modern
VHLT/SDHLT builds. The table shows TWHL's current compiler-chart limits (the
usual baseline for modern VHLT compiles) next to the original HLSDK tool
arrays for comparison. Sven Co-op's changelog independently lists 8,192
brushes and 8,192 leaves as the stock values it replaced, so do not treat the
higher figures as guaranteed on every vanilla engine build.

| Resource | Modern VHLT / TWHL chart | Original HLSDK tools |
| :--- | :--- | :--- |
| Map brushes | 8,192 | 4,096 |
| Embedded models (`MAX_MAP_MODELS`; brush entities count) | 512 | 400 |
| Planes | 32,768 | 32,767 |
| Nodes | 32,767 | 32,767 |
| Clipnodes | 32,767 | 32,767 |
| Leafs (total) | 32,760 | 8,192 |
| World leaves | 8,192 | 8,192 |
| Faces | 65,535 | 65,535 |
| World faces | 32,768 | — |
| Marksurfaces | 65,535 | — |
| Vertexes | 65,535 | 65,535 |
| Edges | 256,000 | 256,000 |
| Surface edges | 512,000 | 512,000 |
| Texinfo entries | 32,767 | 8,192 |
| Textures | 512 | 512 |
| Texture data (texdata) | 32 MiB | — |
| Entity data (`entdata`) | 2 MiB | 128 KiB |
| Lighting data | 48 MiB | 2 MiB |
| Visibility data | 8 MiB | 2 MiB |

Other limits:

- Entity key names: **32 characters**; entity values: **1,024 characters**
  (stock).
- `worldspawn` always occupies the first model slot even when the map contains
  no brush entities. World brushes are merged into `worldspawn`, so simple
  building geometry costs one model, not one per brush.
- A simple six-sided brush produces **18 clipnodes** in the compiler chart's
  sample (six planes × three collision hulls). Clipnodes therefore run out
  much sooner than raw brush counts suggest.
- Clipnode cost is **quadratic in the brush count** of a single map, not linear:
  the collision compilers split each brush against its neighbours in the same
  hull cells, so densely packed geometry costs more per brush. Measured on real
  OSM exports with SC-CSG/SC-BSP x64: 400 buildings ≈ 5,829 clipnodes, 800 ≈
  14,265, 1,200 ≈ 25,974, and the 32,768 ceiling breaks at roughly **1,300
  buildings**.
- Production maps are better predicted by **source face-plane count** than by
  brush count, because the exporter emits roads, barriers and layer prisms with
  far more planes per brush. Measured cost on one city extract spans
  **1.5–4.7 clipnodes per face plane** (sparse large shells are cheapest, dense
  thin road prisms are most expensive). A 21,427-plane map overflowed the
  ceiling; a 15,288-plane map compiled at 25,341.
- `osm2valvemaps` therefore budgets tiles on planes, at the **worst measured**
  cost: `estimate = 1.1 · 4.7 · planes`, keeping each tile under **75 %** of the
  ceiling (`--tile-max-clipnodes`, default 24,575). The split boundary is chosen
  on whichever budget is actually exceeded, and the feature list includes road
  and other centreline vertices, not just building centroids. Pre-compile
  warnings instead use the **cheapest** measured cost (1.5/plane), so a map that
  does compile is not reported as doomed. The compiler's own explanation of the
  failure and its fixes is in
  [ZHLT: Common Mapping Problems](https://thederevtso.github.io/zhlt.info.mirror-unofficial/common-mapping-problems.html)
  (see `docs/LINKS.md`).
- Faces are subdivided for lightmaps by the compile tools, and leaf splitting
  multiplies faces, marksurfaces, and surfedges. Budgets based only on `6 ×
  buildings` are optimistic.
- The lightmap atlas (`AllocBlock`) has 64 blocks; large untextured or
  sky-facing surfaces can exhaust it independently of the face budget.

### Counter-Strike 1.6 specifics

- CS 1.6 uses the same GoldSrc geometry and BSP limits as Half-Life 1.
- A playable map needs at least one `info_player_deathmatch` or
  `info_player_start`, lighting entities, and game-mode entities such as
  `func_buyzone`. Those all consume edicts from the same pool.
- CS 1.6 shares Half-Life 1's ±4,096-unit world bounds and BSP limits. The
  November 2023 25th Anniversary engine update raised GoldSrc edict defaults
  but did not extend world geometry bounds.

## Sven Co-op 5.x (Svengine)

Sven Co-op runs a licensed, heavily modified GoldSrc engine. Version 5.0 and
later raise both compile-time and runtime limits. The official changelog lists
the old value each limit was raised from, which also makes it a useful record
of the stock baseline.

| Limit | Stock baseline | Sven Co-op 5.x |
| :--- | :--- | :--- |
| World size | ±4,096 | **±131,072** (only with `largemap_aware` in `liblist.gam`) |
| Brushes | 8,192 | 32,767 |
| Edicts | 1,024 (Sven's baseline) | 8,192, unstable beyond roughly 2,500 active entities |
| Entity key size | 32 | 256 |
| Entity value size | 1,024 | 4,096 |
| Entity data size | 128 KiB | 1 MiB |
| Leafs | 8,192 | 65,536 |
| Models | 400 | 4,096 |
| Nodes | 32,767 | 65,536 |
| Planes | 32,767 | 65,536 |
| Textures | 512 | 2,048 |
| Light data | 16 MiB | 64 MiB |
| Lightmaps | 64 | 512 |
| Light styles | 32 | 256 |
| Visibility data | 16 MiB | 64 MiB |

Compiler side (Sven Co-op SDK):

- Sven ships a **custom fork of ZHLT 3.4**, based on Vluzacn's build 34, in
  32- and 64-bit builds. Use those tools for maps that rely on the raised
  limits.
- Compiler texinfo limit: 32,737 (raised from 8,192).
- Compiler light names: 256 (from 64); light styles: 256 (from 32).
- Final BSP lump caps are not a guarantee that a source map fits every compiler's
  stage-specific limits. Sven's CSG can report internal `MAX_INTERNAL_MAP_PLANES`;
  HLBSP can report the internal `MAX_WVERTS` working-buffer limit, the final
  `MAX_MAP_VERTS` lump limit, or `MAX_MAP_CLIPNODES` for collision hulls. These
  depend on generated geometry and are distinct budgets. Scale changes coordinate
  bounds and may change compiler splits, but it does not remove source features.
  For plane, vertex, or clipnode failures, reduce the OSM area or footprint detail;
  consider compiling a smaller region.
- The Hammer editor's coordinate boundary was raised to ±131,072, and the
  custom compiler's `largemap_aware` flag is what tells the engine to use the
  wider coordinate types.

For a generator, `±131,072` units at the GoldSrc profile default of 39.37 HU/m gives about 6.66 km per axis, and
32,767 brushes is roughly 5,460 plain six-sided building boxes before leaf,
node, and plane budgets are considered. The edict warning matters: plan for
at most ~2,500 active entities even though the hard cap is 8,192.

## Xash3D FWGS

Xash3D FWGS is a community GoldSrc-compatible engine. Its defaults match
GoldSrc, but it adds a Big World mode, a larger protocol entity pool, and
extended BSP limits. The source files referenced below are from the FWGS
repository (`FWGS/xash3d-fwgs`), inspected 2026-12-21.

### Coordinates and Big World

- Default coordinate encoding is GoldSrc-compatible: signed 16-bit values
  scaled by 8, giving the usual **±4,096-unit** world.
- With the **`ENGINE_WRITE_LARGE_COORD`** feature (`Big World Support`), the
  engine writes coordinates as rounded 16-bit integers instead of `value * 8`.
  That changes the representable range to the signed-short range
  **−32,768 to +32,767 units**, at 1-unit precision instead of 1/8-unit
  precision. See `engine/common/net_buffer.c` (`MSG_WriteCoord` /
  `MSG_ReadCoord`) and `common/enginefeatures.h`.
- The feature is negotiated between the game/server and client
  (`SV_CheckFeatures` in `engine/server/sv_phys.c`, checked in
  `engine/server/sv_init.c`). A stock client, a mod that does not advertise the
  feature, or a protocol that does not agree on it will keep the old ±4,096
  behaviour.
- FWGS announces large-map support of up to roughly **±16,384 units** per
  axis for maps that enable Big World; the wire format itself can carry values
  up to ±32,767. For generated content, ±16,384 is the safer design target
  unless you control both client and server.
- Xash3D loads both GoldSrc BSP v30 and its extended BSP2 format. BSP2 widens
  indices to escape the 16-bit limits; a map compiled as classic v30 is still
  bounded by the v30 index widths.

### Edicts and runtime

| Runtime limit | Value | Source / note |
| :--- | :--- | :--- |
| Default edicts | 1,200 | `common/defaults.h` (`DEFAULT_MAX_EDICTS`, "was 900 before HL25") |
| Configurable edicts | 64–8,192 | `gameinfo.txt` key `max_edicts`, clamped in `filesystem/gameinfo.c` |
| Protocol edict ceiling | 8,192 | 13-bit entity index, `common/protocol.h` |
| Visible entities per frame | 2,048 | Was 256 in stock HL1 |
| Models | 4,096 | 12-bit model index |
| Sounds | 2,048 | 11-bit sound index |
| Events | 1,024 | Same as the original Half-Life budget |
| Light styles | 256 | Raised from 64 |
| User messages | 197 | Engine reserves the low message numbers |
| Decals | 4,096 | — |

### Extended BSP limits

From `common/bspfile.h`. The source comments note that several of these
constants are used for map statistics rather than enforced by the model
loader, and that BSP2 files have different on-disk widths; treat them as
FWGS's reference budgets for extended maps rather than as hard compile-time
promises from every GoldSrc compiler.

| Resource | FWGS limit |
| :--- | :--- |
| Embedded models | 2,048 |
| Entity string (`MAX_MAP_ENTSTRING`) | 2 MiB |
| Planes | 131,072 |
| Nodes | 262,144 |
| Clipnodes | 32,767 (HLBSP) / 524,288 (BSP2) |
| Leafs | 131,072 |
| Vertexes | 524,288 |
| Faces | 262,144 |
| Marksurfaces | 524,288 |
| Texinfo | 262,144 (equals the face limit) |
| Edges | 1,048,576 |
| Surface edges | 2,097,152 |
| Textures | 2,048 |
| Texture (miptex) data | 32 MiB |
| Lighting | 32 MiB |
| Visibility | 16 MiB |
| Face info (Xash extra lump) | 8,192 |

The `.map` compiler is separate from the engine. A stock GoldSrc compiler
still rejects geometry outside its own world extent, so producing valid
coordinates is a prerequisite; nothing in Xash3D makes an out-of-bounds
`.map` compile by itself.

# Half-Life 2 (Source engine)

## Scope

Half-Life 2 uses Source and compiles VMF source maps into BSP version 20
with VBSP, VVIS, and VRAD. The numbers here are for the **Half-Life 2 /
Source SDK 2013 single-player and multiplayer branch**.

The Source SDK 2013 repository's `master` branch was synced from Team
Fortress 2 in late 2026 and now carries TF2's much larger limits. The
Half-Life 2 baseline is the last pre-TF2-sync revision, commit `44f8f18c`
(2025-02-18, "Move `mp` to the root directory"); the files
`src/public/bspfile.h`, `worldsize.h`, `coordsize.h`, and `const.h` at that
revision are the source for this section. Do not assume current `master`
constants apply to HL2 maps.

## World bounds and coordinates

- Geometry is limited to **±16,384 units** on each axis: a 32,768-unit cube
  (`MAX_COORD_INTEGER 16384` in `src/public/worldsize.h`).
- Source's network coordinate format stores a sign, an integer part, and a
  fraction. Single-player coordinates carry 1/32-unit resolution and span
  about ±16,384.94 units; multiplayer props can opt into a lower-precision
  coordinate encoding, so do not rely on sub-unit precision for entity
  positions.
- `worldsize.h` warns that increasing the bound beyond 16,384 would stop disk
  nodes and leaves from storing their bounds in 16-bit values.
- At the Source profile default of 52.49 HU/m, the 32,768-unit span is about **625 m** per axis (about 832 m at the GoldSrc 39.37 HU/m scale). Hammer's grid also stops at
  ±16,384.
- The standard player collision hull is again 32 × 32 × 72 units.

## Entities

| Limit | Value | Notes |
| :--- | :--- | :--- |
| Engine edicts per map | 4,096 total | Split into two groups of **2,048**: networked entities and non-networked/server-only entities. Creating a 2,049th entity in either group triggers an engine error (`MAX_EDICT_BITS` is 11). |
| BSP entity lump | 8,192 | `MAX_MAP_ENTITIES` in the HL2-branch `bspfile.h`. Independent of the runtime 4,096-edict cap; the engine cap is reached first. |
| Entity key / value | 32 / 1,024 characters | `MAX_KEY` / `MAX_VALUE`. |
| Networked-entity index | 11 bits (2,048) | `const.h` in the HL2 branch; later TF2 SDK code widens related index values. |

Practical consequences:

- World brushes compiled into `worldspawn` are not edicts. Brush entities
  (`func_detail` is removed into world geometry at compile time, but
  `func_wall`, `func_brush`, triggers, and moving brushes are entities) do
  consume edicts and models.
- Point entities such as `info_player_start`, `light`, `light_environment`,
  `env_sun`, `env_cubemap`, `prop_static`, and `logic_*` count toward the
  4,096 total. HL2 maps often reserve a large part of the non-networked group
  for game logic and spawned objects.
- If generated lighting uses many individual light entities, budget them
  explicitly; `light_environment` alone is one entity, while dozens of
  building light entities can consume hundreds of slots.

## BSP lump limits (Half-Life 2 branch)

From `src/public/bspfile.h` at commit `44f8f18c` (HL2 / Source SDK 2013
before the TF2 sync). The header notes that leaf faces, leaf brushes, planes,
and verts are still bounded by 16-bit index widths even where the named
constant is 65,536; the constants are the array bounds, not a promise that
every index can hold 65,536 distinct entries.

| Lump / constant | Limit |
| :--- | :--- |
| BSP version | 20 (`MINBSPVERSION` 19, `BSPVERSION` 20) |
| Models (`MAX_MAP_MODELS`) | 1,024 |
| Brushes (`MAX_MAP_BRUSHES`) | 8,192 |
| Brush sides (`MAX_MAP_BRUSHSIDES`) | 65,536 |
| Entities (`MAX_MAP_ENTITIES`) | 8,192 |
| Planes (`MAX_MAP_PLANES`) | 65,536 |
| Nodes (`MAX_MAP_NODES`) | 65,536 |
| Leafs (`MAX_MAP_LEAFS`) | 65,536 |
| Vertexes (`MAX_MAP_VERTS`) | 65,536 |
| Faces (`MAX_MAP_FACES`) | 65,536 |
| Leaf faces (`MAX_MAP_LEAFFACES`) | 65,536 |
| Leaf brushes (`MAX_MAP_LEAFBRUSHES`) | 65,536 |
| Portals (`MAX_MAP_PORTALS`) | 65,536 |
| Clusters (`MAX_MAP_CLUSTERS`) | 65,536 |
| Edges (`MAX_MAP_EDGES`) | 256,000 |
| Surface edges (`MAX_MAP_SURFEDGES`) | 512,000 |
| Texinfo (`MAX_MAP_TEXINFO`) | 12,288 |
| Texdata (`MAX_MAP_TEXDATA`) | 2,048 |
| Texdata string data (`MAX_MAP_TEXDATA_STRING_DATA`) | 256,000 bytes |
| Texdata string table (`MAX_MAP_TEXDATA_STRING_TABLE`) | 65,536 |
| Textures (`MAX_MAP_TEXTURES`) | 1,024 |
| Lighting data (`MAX_MAP_LIGHTING`) | 16 MiB (`0x1000000`) |
| Visibility data (`MAX_MAP_VISIBILITY`) | 16 MiB (`0x1000000`) |
| World lights (`MAX_MAP_WORLDLIGHTS`) | 8,192 |
| Cubemap samples (`MAX_MAP_CUBEMAPSAMPLES`) | 1,024 |
| Overlays (`MAX_MAP_OVERLAYS`) | 512 |
| Water overlays (`MAX_MAP_WATEROVERLAYS`) | 16,384 |
| Areas / area portals | 256 / 1,024 |
| Portal vertices (`MAX_MAP_PORTALVERTS`) | 128,000 |
| Primitives / primitive verts / primitive indices | 32,768 / 65,536 / 65,536 |
| Lightmaps per face (`MAXLIGHTMAPS`) | 4 |
| Light styles (`MAX_LIGHTSTYLES`) | 64 |

### Displacements

| Limit | Value |
| :--- | :--- |
| Displacement count (`MAX_MAP_DISPINFO`) | 2,048 |
| Displacement power | 2–4 (5×5 up to 17×17 vertices per displacement) |
| Vertices per displacement (power 4) | 289 |
| Triangles per displacement (power 4) | 512 |
| Total displacement vertices (`MAX_MAP_DISP_VERTS`) | 591,872 (2,048 × 289) |
| Total displacement triangles (`MAX_MAP_DISP_TRIS`) | 1,048,576 (2,048 × 512) |

Displacements are terrain surfaces attached to brush faces; they do not
increase the 8,192-brush budget, but they do use the displacement lump and
the same face, vertex, and lighting budgets.

### What changed in the TF2-synced headers

For awareness only: at the time of writing, Source SDK 2013 `master` (commit
`f7095e38`, 2026-12-15) reflects a later Team Fortress 2 sync and raises
several constants, for example `MAX_MAP_BRUSHES` to 32,768,
`MAX_MAP_ENTITIES` to 65,536, `MAX_MAP_TEXINFO` to 32,768, and
`MAX_MAP_BRUSHSIDES` to 655,360. Those are TF2-branch limits and should not
be assumed to work in Half-Life 2. Profile Source targets separately.

# Synergy (Source standalone co-op mod)

## Scope and local verification

Synergy is Steam app 17520, a standalone Source mod that requires Half-Life 2
and mounts HL2's content through `|hl2_root|` in `synergy/gameinfo.txt`. The
local install at `C:\Program Files (x86)\Steam\steamapps\common\Synergy`
was inspected on 2026-12-30:

- `synergy/steam.inf`: `AppID=17520`, `ProductName=synergy`,
  `ServerVersion=4300`, `PatchVersion=1.0.0.0`.
- `synergy/gameinfo.txt`: `SteamAppId 17520`, `GameData "../synergy/SDK/synergy.fgd"`
  (comments say Hammer uses `hammer_only` paths; the install has
  `bin/synergy.fgd`), and it mounts `|hl2_root|hl2/*.vpk` plus HL2's platform
  paths. Half-Life 2 is required to launch Synergy.
- `bin/GameConfig.txt`: `MapFormat "4"`, `SDKVersion "5"`, default point entity
  `info_player_coop`, default solid entity `func_detail`, tools
  `vbsp.exe`/`vvis.exe`/`vrad.exe`, game data `synergy.fgd`.
- `bin/` ships the full Source tool set, including `vbsp.exe`,
  `vbspinfo.exe`, `vvis.exe`, `vrad.exe`, and `hammer.exe`.

Synergy's engine is its own customized Source build, not a stock HL2 binary.
Its player cap was raised to 32 in 2024 and to 64 in the December 2026 update,
and the project has announced ongoing 64-bit engine and Source SDK work. Use
HL2/Source SDK 2013 numbers as a conservative baseline, and treat Synergy's
runtime edict ceiling as unverified until the installed engine is checked.

## BSP and entity evidence from the local install

- All **21** shipped maps in `synergy/maps/*.bsp` are `VBSP` **version 20**
  with the standard 1036-byte, 64-lump header. This is the same BSP generation
  as Half-Life 2 / Source SDK 2013.
- An entity-lump scan of those maps found `info_player_coop` in 14/21 maps
  (52 placements), `info_player_start` in 12/21 maps (16 placements), and 30
  `info_player_deathmatch` placements. Both HL2 spawn classes and Synergy's
  co-op class occur in shipped maps; `info_player_coop` is the configured
  Hammer default point entity.
- Worldspawn keys: `skyname` (21 maps), `detailvbsp`/`detailmaterial`
  (20), `maxpropscreenwidth` (21), `world_mins`/`world_maxs` (21), plus
  `mapversion`/`hammerid` in 16. Sample `syn_desolate.bsp` uses
  `skyname "sky_day01_01"`, so the HL2 sky and material palette is valid
  because HL2's VPKs are mounted.

## Limits and use in osm2valvemaps

- **World bounds:** use **±16,384 units** per axis as the HL2/Source 2013
  baseline (32,768-unit cube, 625 m per axis at 52.49 HU/m). Shared BSP v20
  structures match the shipped maps.
- **Compile budgets:** use the Half-Life 2 BSP lump table above
  (`MAX_MAP_BRUSHES` 8,192, `MAX_MAP_ENTITIES` 8,192, faces 65,536,
  texinfo 12,288, models 1,024) as the baseline. These are shared Source 2013
  arrays, not independently verified against Synergy's shipped tools.
- **Runtime entities:** budget against HL2's **4,096 total edicts**
  (2,048 networked + 2,048 non-networked) until Synergy's engine limit is
  verified. The higher player caps do not by themselves raise the edict pool.
- **VMF target:** `sky_day01_01`, HL2 materials, and `info_player_start`
  target content Synergy mounts; shipped maps also contain `info_player_coop`.
  There is no separate `synergy` export profile yet. For the local install,
  compile with `vbsp.exe -game "C:\Program Files (x86)\Steam\steamapps\common\Synergy\synergy"`;
  running `vbsp.exe` without arguments prints `Unable to find gameinfo.txt.`
  and asks for that `-game` path. On 2026-12-30 a tiny `hl2`-profile VMF
  exported with the standard `versioninfo`/`visgroups`/`viewsettings`
  metadata compiled with Synergy's VBSP using that `-game` path and produced
  a VBSP v20 BSP (exit 0).

# Left 4 Dead 2 (Left 4 Dead engine branch, BSP v21)

## Scope and evidence status

Left 4 Dead 2 runs on an updated version of the Left 4 Dead engine branch and
compiles maps to **BSP version 21**. No Left 4 Dead 2 installation, compile
tools, or shipped BSPs were available on the research machine, so below:

- VMF/content facts come from a real L4D2 Hammer VMF sample and L4D2 mapping
  documentation.
- BSP layout facts come from ValveBSP, bsp_tool, a L4D2 HexEdit structure
  definition, and independent parser issue reports (details in
  `docs/FORMATS_BSP.md`).
- Compiler lump limits are the **shared Source 2009 / Source SDK 2013
  baseline** and are **provisional** until checked against L4D2's own
  `vbsp.exe`/`vbspinfo.exe`.

## VMF, content, and gameplay requirements

- L4D2 VMFs are format 100 with `prefab 0`. A real L4D2 sample
  (`editorbuild 9520`) has `visgroups`, `viewsettings`, worldspawn keys
  `detailmaterial`, `detailvbsp`, `maxpropscreenwidth`, `musicpostfix`,
  `skyname "sky_l4d_rural02_hdr"`, uppercase L4D2 materials
  (`DEV/DEV_WATER2`, `CONCRETE/BLACKTOP_EXT_04`), and
  `info_survivor_position`.
- Post-L4D Hammer uses plural `cordons { "active" "0" }` and supports
  multiple cordons; the older single `cordon` block is the pre-L4D form.
- L4D2 does **not** mount HL2 content. The current VMF exporter's
  `sky_day01_01`, HL2 materials, and HL2 tree model are not L4D2 assets, so
  its output is not L4D2-playable without retargeting. There is no `l4d2`
  profile yet.
- Initial player spawning uses `info_player_start` (it is in the L4D2 FGD).
  `info_survivor_position` is for intro/finale/forced survivor placement,
  not routine spawns.
- A playable L4D2 map also requires a **navigation mesh** (`.nav`, built
  with `nav_analyze` or the nav mesh editor). Campaign starts need the
  `PLAYER_START` nav attribute, and the Director needs a nav mesh to spawn
  infected. A compiled VMF/BSP alone is not a playable L4D2 map.

## Runtime entities, bounds, and provisional compiler limits

- **Vanilla networked edict ceiling: 2,048.** L4D2's network protocol carries
  11-bit entity indices (0..2047); reaching the pool produces
  `ED_Alloc: no free edicts` around 2,048 entities. The internal entity table
  has 4,096 slots, matching Source's 2,048 networked + 2,048 non-networked
  split. Map lights, props, logic, and Director-spawned infected/props all
  share the pool. Do not design maps above 2,048 networked entities.
- The community **L4D2-4096** patch is an unofficial, build-pinned expansion
  (network indices 0..4095, internal table 8,192 slots). Vanilla clients
  cannot decode indices ≥ 2048; do not treat it as a supported baseline.
- **World bounds:** use **±16,384 units** per axis as the shared Source 2009
  baseline (provisional for L4D2 tools).
- **Compiler lump limits (provisional):** the Half-Life 2 table above at
  Source SDK 2013 commit `44f8f18c` is the closest verified baseline, and
  bsp_tool's Source limits agree on the standard arrays: 1,024 models,
  8,192 brushes, 65,536 brush sides, 8,192 entities, 65,536 planes, 65,536
  nodes, 65,536 leafs, 65,536 vertices, 65,536 faces, 256,000 edges,
  512,000 surfedges, 12,288 texinfo, 2,048 texdata, 16 MiB lighting,
  16 MiB visibility, 8,192 world lights, 2,048 displacements, 512 overlays,
  16,384 water overlays, 256 areas, and 1,024 area portals. No evidence was
  found that L4D2 raised these arrays. Verify with L4D2's actual tools before
  relying on them. L4D2's binary differences (swapped `lump_t` field order,
  new lumps, static prop v9) are documented in `docs/FORMATS_BSP.md`.

# Using these limits in osm2valvemaps

Suggested per-target profiles. The tool should keep these as configurable
targets and print a budget report when a map is generated.

| Profile | Coordinate box | Brush / lump budget | Entity budget | Required compile tools / engine features |
| :--- | :--- | :--- | :--- | :--- |
| `hl1` | ±4,096 (practically ±4,000 to leave margin) | ≤8,192 brushes; watch world leaves (8,192), clipnodes (32,767), and faces (65,535) | ≤1,200 edicts | VHLT/SDHLT + stock GoldSrc engine; name the WADs (`halflife.wad`) |
| `cs16` | Same as `hl1` | Same as `hl1` | ≤1,800 edicts (stay below the 2,048 ceiling) | CS 1.6 entity set (`info_player_deathmatch`, `func_buyzone`, etc.); `cstrike.wad` |
| `sven` | ±131,072 with `largemap_aware` | ≤32,767 brushes | ≤8,192 cap, design for ≤2,500 active entities | Sven Co-op SDK custom ZHLT compilers and `largemap_aware` in `liblist.gam` |
| `xash` | ±4,096 default; ±16,384 safe with Big World | Xash BSP2 budgets; compiler must also accept the coordinates | Default 1,200, configurable 64–8,192 via `gameinfo.txt` | Server/client mod advertising `ENGINE_WRITE_LARGE_COORD` for >±4,096 |
| `hl2` | ±16,384 | ≤8,192 brushes; texinfo 12,288; faces 65,536; models 1,024 | ≤4,096 total (plan around ≤2,048 networked + non-networked remainder) | Source SDK 2013 VBSP/VVIS/VRAD; HL2 entity set (`info_player_start`, `light_environment`, `env_cubemap`, etc.) |
| `synergy` (suggested; not implemented) | ±16,384 (HL2 baseline) | Same shared Source 2013 lump baseline as `hl2` | ≤4,096 total conservative baseline (Synergy engine cap not verified) | Synergy's `vbsp/vvis/vrad` with `-game <Synergy>\synergy`; HL2 content mounted; `info_player_coop` default in Synergy Hammer, `info_player_start` also shipped |
| `l4d2` (suggested; not implemented) | ±16,384 (provisional) | Shared Source 2009 lump baseline above (provisional; verify with L4D2 tools) | ≤2,048 networked entities (internal table 4,096) | L4D2 `vbsp/vvis/vrad`; L4D2 sky/materials; `info_player_start`; nav mesh with `PLAYER_START` required |

Practical budgeting rules:

- One plain six-sided OSM building box = **1 brush + 6 faces**. 8,192 brushes
  allow about 1,365 such boxes *before* any detail, stairs, roads, doors,
  terrain, or interior geometry; leaf splitting and face subdivision make the
  real limit lower. Sven's 32,767 brushes allow about 5,461 boxes.
- Keep building geometry inside the target bound with a small safety margin
  (for example ±4,000 in GoldSrc) so a compiler's floating-point tolerance
  does not turn a round-off into an out-of-world error.
- Decide how to handle a city area that exceeds the chosen box: rescale to
  fit, clip to the box, or split into multiple map tiles with a shared origin
  convention. Do not emit geometry past the bound and hope the compiler
  clips it.
- For GoldSrc/Xash/Source, budget both compile-time lump limits and runtime
  edicts. A geometry-only export can be within every lump limit and still be
  unplayable for lack of spawn and light entities.

# Sources

- Valve, `ValveSoftware/halflife` — `utils/common/bspfile.h` (original HLSDK
  tool arrays and lump constants), accessed 2026-12-21.
- TWHL, "Tutorial: Compiler charts and limits" —
  https://twhl.info/wiki/page/Tutorial%3A_Compiler_charts_and_limits
  (GoldSrc lump table and chart, last edited 2026-11-04).
- Half-Life 25th Anniversary update notes — https://half-life.com/halflife25
  (edicts 900 → 1,200, sentences 1,536 → 2,048).
- Valve Developer Community, "Entity limit" (GoldSrc/CS 1.6 and Source
  entity limits).
- Sven Co-op Wiki, "Change log/5.0" —
  https://wiki.svencoop.com/Change_log/5.0 (engine limits and compiler
  changes).
- Xash3D FWGS source, `FWGS/xash3d-fwgs` — `common/bspfile.h`,
  `common/protocol.h`, `common/defaults.h`, `common/enginefeatures.h`,
  `engine/common/net_buffer.c`, `engine/server/sv_init.c`, and
  `filesystem/gameinfo.c`; inspected from a local clone of the upstream
  repository on 2026-12-21.
- Valve, `ValveSoftware/source-sdk-2013` — `src/public/bspfile.h`,
  `src/public/worldsize.h`, `src/public/coordsize.h`, and
  `src/public/const.h` at commit `44f8f18c` (2025-02-18), with `master`
  commit `f7095e38` (2026-12-15, TF2 sync) consulted only for the
  later-branch differences.
- Synergy local install, `C:\Program Files (x86)\Steam\steamapps\common\Synergy`
  — inspected 2026-12-30: `synergy/gameinfo.txt`,
  `synergy/steam.inf`, `bin/GameConfig.txt`, `bin/vbsp.exe`, and all 21
  `synergy/maps/*.bsp` (all VBSP v20). Steam store page:
  https://store.steampowered.com/app/17520/Synergy/; player-cap updates in
  the Steam news hub for app 17520 (32 players in 2024, 64 in December 2026).
- Valve Developer Community, "Left 4 Dead engine branch" —
  https://developer.valvesoftware.com/wiki/Left_4_Dead_Engine_Branch
  (L4D2 runs on an updated Left 4 Dead branch; BSP version 21).
- ValveBSP documentation — `lump_t_L4D2`/`dheader_t_L4D2`
  (https://pysourcesdk.github.io/ValveBSP/datastructures/header.html) and
  brush-side structure (https://pysourcesdk.github.io/ValveBSP/datastructures/lumps/lump_19.html).
- `snake-biscuits/bsp_tool` — `left4dead2.py`, `left4dead.py`,
  `orange_box.py`, `source.py` (L4D2 lumps, `LumpHeader` version-first
  order, `StaticPropv9`, shared Source limit constants).
- L4D2 VMF sample: https://pastebin.com/raw/qHVcG7HL (format 100,
  `editorbuild 9520`, `cordons`, L4D2 sky/materials).
- `icewind1991/vbsp` issue #24 — https://github.com/icewind1991/vbsp/issues/24
  (independent confirmation that L4D2 v21 uses a different `lump_t` field
  order from other v21 games).
- `orinuse/BSPStructsL4D2-HexEditNeo` — https://github.com/orinuse/BSPStructsL4D2-HexEditNeo
  (L4D2 v21 header layout, `version` first in `lump_t`).
- `Void0312Aurora/l4d2-entity-4096` — https://github.com/Void0312Aurora/l4d2-entity-4096
  (unofficial 2,048-to-4,096 networked entity patch; documents internal
  4,096 table and vanilla 0..2047 network range).
