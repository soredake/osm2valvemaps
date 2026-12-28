# `.wad` — GoldSrc texture archive (WAD2 / WAD3)

This document describes the WAD archive that supplies textures to GoldSrc map
compilers, how the compiler pipeline in this repository finds and reads it, and
how textures end up inside a compiled BSP. Primary sources: Valve HLSDK
`utils/common/wadlib.h` / `bspfile.h` and TWHL "Specification: WAD3" (see
`docs/LINKS.md`).

## 1. What a WAD contains

A WAD is a directory plus a blob of texture entries. GoldSrc uses **WAD3**
(signature `WAD3`); Quake uses **WAD2** (signature `WAD2`, different miptex
header). Half-Life's stock files in `Half-Life/valve` include:

- `halflife.wad` — 3,116 textures (buildings, floors, sky, signs, `OUT_PAVE2`,
  `C1A0_*`, `AAATRIGGER`, etc.)
- `liquids.wad` — water textures (`!WATER1`, `!GWATER*`, `+0WATERFALL1`, …)
- `decals.wad`, `gfx.wad`, `fonts.wad`, `spraypaint.wad`, `tempdecal.wad`,
  `xeno.wad`, `cached.wad`, `zhlt.wad` — decals, HUD, tool textures
- `Sven Co-op/svencoop/*.wad` — `svencoop1.wad`, `Opfor.wad`, map WADs, etc.

A texture is referenced in `.map`/`.vmf` by name only. The compiler looks up
that name in the WAD list on `worldspawn` plus WADs found by auto-detection.
Missing textures either fail CSG ("texture X not found") or are substituted
with `AAATRIGGER`/placeholder depending on tool settings.

## 2. Binary structure

### Header

| Offset | Size | Type | Field |
| ---: | ---: | --- | --- |
| 0 | 4 | char[4] | signature `WAD3` (or `WAD2`) |
| 4 | 4 | int32 | number of lumps (directory entries) |
| 8 | 4 | int32 | offset of the directory table |

The header is 12 bytes. Directory entries start at `infotableofs`.

### Directory entry (32 bytes)

| Offset | Size | Type | Field |
| ---: | ---: | --- | --- |
| 0 | 4 | int32 | `filepos` — byte offset of the lump data from file start |
| 4 | 4 | int32 | `disksize` — size on disk (same as `size` when uncompressed) |
| 8 | 4 | int32 | `size` — uncompressed lump size |
| 12 | 1 | uint8 | `type`: `0x43` miptex in WAD3 (all 3,116 entries of stock `halflife.wad` and all 32 of `liquids.wad`), `0x44` miptex in WAD2 (Quake); other WAD3 types are qpic `0x42`, font `0x46`, spraydecal `0x40` |
| 13 | 1 | uint8 | `compression` (0 = none) |
| 14 | 2 | int16 | pad |
| 16 | 16 | char[16] | name, NUL-padded. GoldSrc texture names are limited to 15 characters. |

Special behaviour in GoldSrc comes from the texture name prefix, not from the
directory type: `!` = water (translucent, e.g. `!WATER1`), `+` = animated /
liquid, `*` = scrolling, `{` = transparent sprite-like cutout, `~` = light
emitting. The CSG stage classifies brush contents from these names, which is
why a brush that mixes a water face with a solid face fails with "mixed face
contents".

### Miptex entry (WAD3, 40-byte header)

| Offset | Size | Type | Field |
| ---: | ---: | --- | --- |
| 0 | 16 | char[16] | name (NUL-padded) |
| 16 | 4 | uint32 | `width` in pixels (padded to a multiple of 16) |
| 20 | 4 | uint32 | `height` in pixels (padded) |
| 24 | 16 | uint32[4] | offsets to mip levels 0..3, relative to the miptex header start |
| 40 | var | bytes | four mip levels: `(w·h) + (w/2·h/2) + (w/4·h/4) + (w/8·h/8)` bytes, then a 2-byte palette-count field (256), then 256 × 3 RGB bytes (768 bytes); the lump may be padded |

Level 0 is the full image, each next level is half size. The palette has
256 RGB triplets (no alpha), preceded by a 2-byte count (256). Offsets are
relative to the start of the miptex entry inside the WAD, not to the file start.
A WAD3 lump's `disksize` is usually `40 + mip data + 2 + 768 (+ padding)`.
`compression` is 0 in stock WADs.

WAD2 (Quake) uses the same 32-byte directory entry but stores the texture name
in the directory entry and starts the lump directly with `width`, `height`,
`offsets[4]` (no 16-byte name in the lump, type `0x44`). The compiler pipeline
in this repository only reads the directory and the type byte; it supports
both signatures for texture-name listing.

## 3. How this repository uses WADs

### Auto-detection (`Compiling/ToolchainResolver.cs`)

`FindAutoWads` searches WAD directories, in this order of preference:

| Profile | Candidate WAD names |
| --- | --- |
| `hl1` | `halflife.wad`, `liquids.wad`, `sdhlt.wad`, `zhlt.wad` |
| `cs16` | `cstrike.wad`, `halflife.wad`, `liquids.wad`, `sdhlt.wad`, `zhlt.wad` |
| `sven` | `halflife.wad`, `liquids.wad`, `svencoop.wad`, `svencoop1.wad`, `zhlt.wad`, `sdhlt.wad` |
| `xash` | `halflife.wad`, `liquids.wad`, `sdhlt.wad`, `zhlt.wad` |

WAD search directories: the explicit `--game-dir`; otherwise every
auto-detected game directory for the profile (`Half-Life/valve`,
`Half-Life/cstrike`, `Sven Co-op/svencoop`, `Counter-Strike/cstrike`); the
directory containing the source `.map`; up to three parent directories of each
resolved compiler tool; and the `--tools` directory (with `bin`, `mapping`,
`mapping/compilers`, `tools`, `Win32`, `Win64`, `x64` subdirectories). The
first WAD with a given file name wins.

`liquids.wad` is required for the default water texture `!WATER1`; without it
a map with water bodies fails CSG. The SDHLT release archive ships
`tools/sdhlt.wad`, which carries tool textures; adding it to the tools folder
lets auto-detection find it.

### Staging the compile (`Compiling/CompilationService.cs`)

1. The source `.map` is copied into a temporary directory.
2. The worldspawn `"wad"` value is split on `;`; each entry is resolved to an
   existing file (absolute path, relative to search dirs, or case-insensitive
   file-name match), and the auto-detected WADs are appended.
3. The staged copy's `"wad"` key is rewritten with the absolute `;` list.
4. CSG receives `-nowadtextures` plus the staged `.map`. The CSG stage reads the
   WADs, embeds the texdata for used textures into the BSP texture lump, and
   reports "Wad files required to run the map: (None)" when everything is
   embedded.
5. `FindMissingGoldSrcTextures` also reads each readable WAD and checks every
   texture name used in the `.map` (§4). Missing names become a
   `compile.texture-missing` warning before CSG runs.

The CLI never writes a WAD. Texture names used by the exporter are:

| Role | Default | WAD |
| --- | --- | --- |
| walls/roof/ceiling/ground/road/grass/sky | `OUT_WALL1A`, `OUT_ROOF4`, `C1A0_LABFLRB`, `OUT_GRAVEL`, `OUT_PAVE2`, `OUT_GRND1`, `SKY` | `halflife.wad` |
| water | `!WATER1` | `liquids.wad` |
| rail bed/steel, fence, route | `OUT_GRAVEL`, `OUT_GALV1`, `OUT_WALL8`, `OUT_PAVE1` | `halflife.wad` |
| tree canopy/trunk | `OUT_SHRB1`, `TRRM_WOOD` | `halflife.wad` |

Override any of them with `--wall/--roof/--ceiling/--ground/--sky/--road/--water/--grass/--rail-bed/--rail-steel/--fence/--route`.
GoldSrc names are validated to ≤ 15 characters and to engine-safe characters
before export.

## 4. Reading WAD names in code

`CompilationService.FindMissingGoldSrcTextures` and `BspFile.ReadTextures` read
the same layout differently:

- WAD name scan: checks the 4-byte signature is `WAD2`/`WAD3`, reads `count`
  and `directoryOffset`, validates `directoryOffset` and count against file
  size, then reads 32-byte directory entries. A name is collected when
  `signature == WAD3 && type == 0x43` or `signature == WAD2 && type == 0x44`.
- BSP texture scan: reads the `int32 count` and offset table, follows each
  offset (≥ 0) to a 40-byte miptex, reads the name, width/height and mip
  offsets, and estimates the byte span from header to end of the last mip +
  palette.


## 5. Inspecting textures

- `bspinfo map.bsp` lists every texture referenced by world faces with its
  embedded pixel size, an estimated size in metres using the conventional
  30 HU/m assumption (the BSP does not store export profile or scale), face count, surface area,
  ground footprint and Z range.
- `bspinfo --json` gives the same numbers for scripts.
- Independent tools: `wadmaker` (`pwitvoet/wadmaker`), `gchimp`, J.A.C.K.'s
  texture browser, `HL-Texture-Tools`, TrenchBroom's WAD browser. To inspect a
  WAD directly, read the 12-byte header, the directory, and each 40-byte
  miptex header as described in §2.
- To add custom textures: build a WAD3 with the same 15-character names, pass
  it with `--wad "path\custom.wad"` or place it in the game folder and select
  that folder with `--game-dir`.
