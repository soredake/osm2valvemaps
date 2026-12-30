# `.bsp` — compiled GoldSrc map (BSP version 30)

This document describes the compiled binary format that `--compile` produces
for GoldSrc profiles, the stages that build it, and the reader and inspector
in this repository. Format source: Valve HLSDK `utils/common/bspfile.h` and
`utils/common/bsplib.h`; limits: `docs/ENGINE_LIMITS.md`.

## 1. Versions

- **GoldSrc**: version `30`, 15 lumps, header 4 + 15 × 8 = 124 bytes. This is
  what Half-Life 1, Counter-Strike 1.6, Sven Co-op and Xash3D use and what this
  repository reads and writes (through external compilers).
- **Source** (`hl2` profile): version `19` or `20`, `VBSP` identifier, 64-lump
  header `dheader_t` (8 + 64 × 16 + 4 = 1036 bytes; `lump_t` is
  `fileofs`, `filelen`, `version`, `uncompressedSize`) built by
  `VBSP`/`VVIS`/`VRAD` tools. `SourceBspFile` reads versions 19 and 20:
  entities, planes, texdata, vertices, nodes, texinfo, faces, leaves, edges,
  surfedges, models, the texdata string data (lump 43) and the texdata string table (lump 44). It rejects
  version 21 (with a dedicated unsupported message) and compressed lumps
  (`uncompressedSize != 0`) on the parsed geometry lumps. `BspFile` (the GoldSrc
  writer/reader) still rejects Source versions rather than mis-parsing them as
  GoldSrc.
- **Source version 21 (Left 4 Dead 2):** L4D2 uses `VBSP` v21 and the same
  1036-byte/64-lump header size, but its `lump_t` fields are ordered
  **`version`, `fileofs`, `filelen`, `fourCC`** instead of
  `fileofs`, `filelen`, `version`, `uncompressedSize`. This is confirmed
  independently by ValveBSP's `lump_t_L4D2`/`dheader_t_L4D2`, bsp_tool's
  `left4dead2.LumpHeader`, `orinuse/BSPStructsL4D2-HexEditNeo`, and
  `icewind1991/vbsp` issue #24. Other v21 games (Portal 2, Alien Swarm,
  CS:GO, The Stanley Parable) keep the standard order, so **version 21 alone
  must not select the L4D2 layout**. L4D2-specific differences:
  - Lump 10 (`LEAVES`) is version 1 with the 32-byte Orange Box-style
    `dleaf_t`, not the older 56-byte v0 leaf.
  - Game lump 35 `sprp` (static props) is version 9 (`StaticPropv9`).
  - Lumps 22–25 are `PROP_COLLISION`, `PROP_HULLS`, `PROP_HULL_VERTS`,
    `PROP_HULL_TRIS`; lump 49 is `PROP_BLOB`; lump 62 is
    `PHYSICS_LEVEL`.
  - Brush sides (lump 19) keep the original 8-byte `dbrushside_t` layout
    (`planeNum`, `texInfo`, `dispInfo`, `bevel`), not Portal 2's variant.
  `SourceBspFile` does not implement this L4D2 layout; parsing L4D2 v21 needs a
  separate profile/lump parser rather than relaxing the v19/v20 check.
- Quake beta BSPs (version 29) are also rejected.

## 2. File layout

`dheader_t`:

| Offset | Type | Field |
| --- | --- | --- |
| 0 | `int32` | version (30) |
| 4 + 8·n | `int32 offset`, `int32 length` | lump `n`, `n = 0..14` |

Lump order and record sizes (`BspFile` constants in
`src/Osm2ValveMaps.Core/Bsp/BspFile.cs`):

| # | Lump | Record | Size | Contents |
| --- | --- | --- | --- | --- |
| 0 | Entities | text | — | NUL-terminated `{ "key" "value" ... }` blocks |
| 1 | Planes | `dplane_t` | 20 | `normal[3]` float, `dist` float, `type` int |
| 2 | Textures | miptex directory | 4 + 4·n + miptex | `int32 count`, `int32 offset[count]`, each offset −1 = empty or a miptex header |
| 3 | Vertices | `dvertex_t` | 12 | `point[3]` float |
| 4 | Visibility | bytes | — | PVS bit vectors (compressed with a custom run encoding) |
| 5 | Nodes | `dnode_t` | 24 | `planenum` int, `children[2]` int16, `mins/maxs[3]` int16, `firstface`/`numfaces` uint16 |
| 6 | Texinfo | `texinfo_t` | 40 | `vecs[2][4]` float, `miptex` int, `flags` int |
| 7 | Faces | `dface_t` | 20 | `planenum` int16, `side` int16, `firstedge` int32, `numedges` int16, `texinfo` int16, `styles[4]` byte, `lightofs` int32 |
| 8 | Lighting | bytes | - | packed lightmap samples (3 bytes per sample, RGB, in GoldSrc) |
| 9 | Clipnodes | `dclipnode_t` | 8 | `planenum` int32, `children[2]` int16 |
| 10 | Leaves | `dleaf_t` | 40 | `contents` int32, `visofs` int32, `mins/maxs[3]` int16, `firstmarksurface`/`nummarksurfaces` uint16, `ambient_level[4]` byte |
| 11 | Marksurfaces | `uint16` | 2 | face indices visible from a leaf |
| 12 | Edges | `dedge_t` | 4 | `v[2]` uint16 (edge 0 unused) |
| 13 | Surfedges | `int32` | 4 | signed edge index; sign selects the edge start vertex |
| 14 | Models | `dmodel_t` | 64 | `mins/maxs[3]`, `origin[3]` float, `headnode[4]` int32, `visleafs`, `firstface`, `numfaces` |

Notes on the data model:

- **Model 0 is the world**. World brushes (buildings, roads, shell, vegetation,
  signs) are merged into model 0; each brush entity would add another model.
  `Models[0].FirstFace..+FaceCount` is the world face range.
- **Planes** are reused by faces, nodes and clipnodes. Plane types 0–2 are
  axial (X/Y/Z), 3–5 are snapped to nearest axis.
- **Nodes** encode a BSP split: child ≥ 0 is a node index, child < 0 is a leaf
  index as `-(leaf + 1)`. Clipnodes use the same convention with `children < 0`
  as contents values.
- **Leaves** have `contents`: −1 empty, −2 solid, −3 water, −4 slime, −5 lava,
  −6 sky. Leaf 0 is the shared solid leaf. `visofs` = −1 means no visibility
  data.
- **Faces** are polygons: edge `i` of a face is `surfedges[firstedge + i]`. For
  a positive surfedge `s`, the polygon uses `edges[s].v[0]` then `v[1]`; for
  negative `s`, it uses `edges[-s].v[1]` then `v[0]` (reversed winding). The
  relevant vertex for corner `i` is `se >= 0 ? edge.v[0] : edge.v[1]`.
- **Textures** in a BSP are a miptex directory. Each miptex has a 16-byte name,
  `uint32 width`, `uint32 height`, four mip-level offsets, then mip pixels and
  a 256-colour palette. Width/height are the WAD's padded dimensions (multiples
  of 16). `BspFile` computes the stored byte span per miptex and the total.
  Texture names are lowercase in a BSP compiled by ZHLT/VHLT tools (the CSG
  stage lowercases them); compare case-insensitively.
- CSG `-nowadtextures` does not remove WAD textures from the map when the
  textures were found and their texdata is needed; the BSP usually embeds the
  used miptex blocks and reports texture data in the texture lump.

## 3. Compilation pipeline (GoldSrc)

| Stage | Tool | Reads | Writes | What it does |
| --- | --- | --- | --- | --- |
| CSG | `sdHLCSG` / `SC-CSG` | `.map` | `.p0..p3`, `.pln`, `.hsz`, `.bsp` (entities/textures) | Parses brushes, assigns plane types and contents, clips brushes, resolves WAD textures, builds hull 1–3 brush sets, writes entity and texture lumps |
| BSP | `sdHLBSP` / `SC-BSP` | `.p*` | `.bsp` (nodes, leaves, faces, edges, models), `.prt` | Builds the BSP tree for hull 0 and the three collision hulls, creates faces, edges, surfedges, leaves, marksurfaces, models, and the portal file |
| VIS | `sdHLVIS` / `SC-VIS` | `.bsp`, `.prt` | `.bsp` visibility lump | Computes the PVS between leaves; writes compressed visibility and the leaf `visofs` values |
| RAD | `sdHLRAD` / `SC-RAD` | `.bsp` | `.bsp` lighting lump | Computes lightmaps from entities/light_environment, writes per-face light offsets and styles |

The Source pipeline (`hl2`) is VBSP → VVIS → VRAD on `.vmf`.

Compilers are external binaries. `ToolchainResolver` finds them, and
`CompilationService` runs them in a temporary `compile/<guid>` directory with
the staged source, auto-detected WADs, and `-threads <n> -console 0`. The BSP
is moved into the destination atomically. On failure the last lines of tool
output are returned as the error, with extra hints for plane, clipnode, vertex
and missing-texture errors (see `docs/FORMATS_MAP.md` §5–6).

Typical timings measured on this machine with SC-CSG/SC-BSP/SC-VIS/SC-RAD x64
AVX2 (Sven Co-op SDK 5.26) for a 157 × 118 m Manhattan tile of 461 brushes:
CSG < 1 s, BSP < 1 s, VIS about 27 s, RAD `-fast` about 51 s. VIS and RAD on
open city tiles dominate compile time; use `--fast-vis --fast-rad`, or skip
them with `--no-vis --no-rad` for geometry-only verification. Small closed
maps compile in a few seconds.

## 4. Limits checked by `bspinfo`

`bspinfo` compares the compiled lumps with the modern GoldSrc compiler chart
in `docs/ENGINE_LIMITS.md` and prints percent and status (`ok`, `near limit` at
> 85%, `OVER LIMIT` at > 100%):

| Lump | Limit |
| --- | ---: |
| models | 512 |
| planes | 32,768 |
| textures | 512 |
| vertices | 65,535 |
| nodes | 32,767 |
| texinfo | 32,768 |
| faces | 65,535 |
| clipnodes | 32,767 |
| leaves | 32,760 |
| marksurfaces | 65,535 |
| edges | 256,000 |
| surfedges | 512,000 |

Other limits that are not lump counts: texture data 32 MiB (texdata), entity
data 2 MiB (original tools 128 KiB), lighting 48 MiB (original 2 MiB),
visibility 8 MiB (original 2 MiB). World bounds are ±4,096 units for HL1/CS
1.6, ±131,072 for Sven Co-op with `largemap_aware`, ±16,384 for Xash3D Big
World; each compiled tile is recentred, so check its model bounds inside those
limits.

## 5. The inspector: `bspinfo`

Source: `src/Osm2ValveMaps.BspInfo/Program.cs`, using
`src/Osm2ValveMaps.Core/Bsp/BspFile.cs` for GoldSrc BSP30 and
`src/Osm2ValveMaps.Core/Bsp/SourceBspFile.cs` for Source VBSP (no third-party
libraries). The format is chosen from the file header automatically: GoldSrc
BSPs carry version 30, while Source VBSPs start with the `VBSP` magic and
version 19/20. Unsupported versions (including Source version 21 — both the
standard layout and L4D2's version-first `lump_t` order — Quake beta version
29, and unknown headers) fail with a clear diagnostic and exit status 2.

```bash
dotnet run --project src/Osm2ValveMaps.BspInfo -- map.bsp
dotnet run --project src/Osm2ValveMaps.BspInfo -- map.bsp --entities
dotnet run --project src/Osm2ValveMaps.BspInfo -- map.bsp --json
dotnet run --project src/Osm2ValveMaps.BspInfo -- map.bsp --no-map --width 120
```

The default report prints an approximate metric conversion at 30 HU/m; BSP files do not store the export profile or `--scale`, so the report cannot recover the exact Source or GoldSrc HU/m used. Use the converter preview/stats for profile-aware metric values.

1. File size, version, world size in units and estimated metres at 30 u/m, bounds.
2. The 15-lump directory with offsets and lengths.
3. Geometry counts: models, world faces, world surface area and horizontal
   footprint area in m², planes, vertices, nodes, leaves, faces, clipnodes,
   texinfo, textures, marksurfaces, edges, surfedges, lighting/visibility bytes.
4. Limit table with percent and status.
5. Textures used by world faces: name, pixel size, estimated size in metres at 30 u/m,
   face count, total surface area m², horizontal footprint m², and the vertical
   range (Z min..max) of the faces using that texture.
6. Entities: count by classname and positions (all key/values with `--entities`).
7. A top-down ASCII view: X east, Y north, one character per cell, filled
   horizontal faces and edge lines coloured by texture class (`#` wall/building,
   `^` roof, `.` floor/ground, `=` road, `~` water, `+` rail/steel, `T`
   tree/wood, `|` fence, `!` trigger/sign/light, `*` other, space sky).

World area is computed with Newell's method per face polygon: `|N|` is the
surface area, `|N.z|` is the horizontal projection area. The report's metric
estimates assume 30 HU/m because the BSP does not preserve export scale. At that
conventional estimate a 4.27 m wall texture spans 128 px; a 10 m tree is 300
units tall; a 6.5 m residential road is 195 units wide. `Classify` maps texture names to the ASCII classes and is
covered by tests.

JSON output (`--json`) includes all scalar counts, bounds, entity class counts,
texture stats and limits, for scripting. The serializer is hand-written so
NativeAOT publishing stays warning-free.

### Source VBSP reports

`bspinfo` reads Source maps (VBSP version 19/20, 64-lump directory) with the same
options. The report shows the format and version, 64-lump directory, world
bounds from the world model, geometry counts (models, world faces, surface and
footprint area, planes, vertices, nodes, leaves, faces, texinfo, texdata,
edges, surfedges), compressed visibility/lighting/game-lump byte counts,
texture/material names and pixel sizes from `texdata` (Source keeps texture
pixels in external materials rather than inside the BSP), entity counts and the
same optional ASCII map. It warns about compressed visibility, lighting or game
lumps and about maps without models or world faces.

`bspinfo --json` for Source emits `"format": "source"`, the version and
`versionName`, bounds, geometry counts, texture stats, entity counts, compressed
flags and warnings. GoldSrc JSON keeps its existing shape and fields. Source
texture pixels are not embedded, so no texture byte sizes are reported for
Source; the GoldSrc limit table does not apply and is omitted from Source
reports. Corrupt or unsupported Source files print `error: ...` and exit with
status 2 instead of throwing.

## 6. Verification workflow

1. Compile one map or all tiles (`--compile`).
2. Run `bspinfo` on the BSP: check version 30, non-zero world size, expected
   entities (`info_player_start`, `light_environment`, campaign pairs in linked
   tiles), texture names present in the WAD, and no limit over 100%.
3. Cross-check text: `bspinfo --json` texture area and Z ranges against the
   `.map` export summary and the OSM layer toggles; compare tile bounds and
   counts with `<name>.tiles.json`.
4. Optional: open the BSP in J.A.C.K., TrenchBroom with a GoldSrc FGD, or
   `bspguy`; `bsputil`/`bspinfo` from the Zoner tools offer another independent
   reader.

## 7. Error modes in the reader

`BspFile.Read` throws `InvalidDataException` with a clear message for: short
headers, unsupported versions, lump offsets/lengths outside the file, texture
directories that do not fit, and miptex headers outside the texture lump.
`SourceBspFile.Read` throws the same exception for source files with a header
shorter than the 1036-byte directory, versions other than 19/20 (version 21 has
its own unsupported message and covers both the standard and L4D2 lump-directory
layouts), lump offsets/lengths outside the file, lump sizes
that are not a multiple of their record size, unsupported leaf versions, broken
NUL-terminated texdata strings, compressed parsed geometry lumps, and invalid
cross-references (texinfo, nodes, leaves, models, edges, surfedges and
vertices). `bspinfo` prints these as `error: ...` and exits with status 2.
