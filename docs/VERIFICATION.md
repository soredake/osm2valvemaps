# Compilation and BSP verification (2026-12-24)

All results below were produced by the commands in this file on Windows with
.NET 10, the Sven Co-op SDK compilers (`SC-CSG/BSP/VIS/RAD_x64_AVX2.exe`), and
SDHLT v1.3.1 (`sdHLCSG/sdHLBSP/sdHLVIS/sdHLRAD.exe`). `bspinfo` from
`src/Osm2ValveMaps.BspInfo` read every BSP and reported lumps, limits, textures
and entities.

## Build and tests

```bash
dotnet build Osm2ValveMaps.sln -c Release   # 0 warnings, 0 errors
dotnet test Osm2ValveMaps.sln -c Release --no-build   # 252/252 pass
```

## OSM extracts and tiling

| Extract | Source | Tiles | BSPs | Errors | Max GoldSrc limit used |
| --- | --- | ---: | ---: | ---: | --- |
| `testdata/ny_manhattan1.osm` | repository test data | 104 | 104 | 0 | clipnodes 46.4% |
| `berlin.osm` | OSM API bbox (Berlin centre) | 10 | 10 | 0 | clipnodes 37.2% |
| `moscow.osm` | OSM API bbox (Moscow centre) | 9 | 9 | 0 | clipnodes 40.1% |
| `tokyo.osm` | OSM API bbox (Tokyo centre) | 9 | 9 | 0 | clipnodes 24.1% |
| `venice.osm` | OSM API bbox (Venice) | 8 | 8 | 0 | clipnodes 13.5% |
| `reykjavik.osm` | OSM API bbox (Reykjavik) | 3 | 3 | 0 | clipnodes 23.3% |
| `manhattan.osm` (`hl1` + SDHLT) | OSM API bbox (Midtown) | 1 | 1 | 0 | vertices 10.0% |

Command used per extract (world extracts and NYC used `--no-vis --no-rad`;
SDHLT run used `--fast-vis --fast-rad` and completed all four stages):

```bash
osm2valvemaps input.osm -map --novmf --profile sven --tile auto --link campaign \
  --compile --no-vis --no-rad --maps-dir out/bsp
```

All 39 world BSPs and all 104 NYC BSPs passed `bspinfo` limit checks (no
resource above 47% of the modern GoldSrc compiler chart). Sven VIS/RAD were also
run on small maps earlier in the session; the 104-tile NYC run used CSG+BSP only
to stay inside the session time budget.

## Campaign linking check

`bspinfo` entity counts match the tile manifests (`*.tiles.json`):

| Project | Manifest links | `info_landmark` | `trigger_changelevel` | `info_player_start` per tile |
| --- | ---: | ---: | ---: | --- |
| NYC | 550 | 550 | 550 | 104 / 104 |
| Berlin | 34 | 34 | 34 | 10 / 10 |
| Moscow | 32 | 32 | 32 | 9 / 9 |
| Tokyo | 30 | 30 | 30 | 9 / 9 |
| Venice | 26 | 26 | 26 | 8 / 8 |
| Reykjavik | 6 | 6 | 6 | 3 / 3 |

Every tile has one `worldspawn` and one `light_environment`.

## Layer realism observed in compiled BSPs

Values from `bspinfo --json` across the compiled BSPs (units at 30 units/metre):

| Layer / role | Texture(s) seen in BSP | Observed extent |
| --- | --- | --- |
| Building walls / roofs | `out_wall1a` (brick), `out_roof4` (dark roof) | Walls 0..14,160 units (472 m for the tallest NYC tower); roofs match building tops |
| Ground | `out_gravel` | z ≈ 0..5.4 units |
| Roads | `out_pave2` (asphalt) | road surface z ≈ 3 units |
| Route ribbons | `out_pave1` (lighter asphalt) | z ≈ 3.6..6 units, 0.8 unit above roads |
| Grass / landuse | `out_grnd1`, `out_gravel` | z ≈ 1.5 units |
| Water | `!water1` (liquids.wad) | surface z ≈ 0.6 units; area 18,487 m² in Venice, 3,417 m² in Tokyo |
| Rail ballast / rails | `out_gravel`, `out_galv1` | rail tops z ≈ 4.8 units (0.16 m) |
| Barriers / fences | `out_wall8` | 0..75 units (2.5 m walls, lower guard rails) |
| Tree canopy / trunk | `out_shrb1` (foliage), `trrm_wood` (bark) | canopy z 54..300 units (1.8..10 m), trunks 0..90 units |
| Indoor corridor | `c1a0_labflrb`, `out_wall1a` | floor, 2.8 m walls and a ceiling slab |
| Sky shell | `sky` | surrounds the tile bounds |

Texture sizes read from the embedded miptex match the WAD: `out_wall1a` 96×128
(3.2×4.3 m), `out_roof4` 64×64 (2.1×2.1 m), `out_pave2` 128×128 (4.3×4.3 m),
`out_grnd1` 160×160 (5.3×5.3 m), `!water1` 128×64 (4.3×2.1 m). World bounds
after the centroid and line-clipping fixes stay inside the tile rectangle plus
the width of buildings that cross a tile edge.

## Bugs fixed by this verification

1. **Centroid precision at large longitude** — `RegionGeometry` used raw
   lon/lat shoelace terms; at −73° small buildings got centroids hundreds of
   metres away, landed in the wrong tile, stretched the tile shell and made
   `SC-BSP` crash with `0xC0000005` on NYC tile 75. Coordinates are now shifted
   by the first ring vertex before the area calculation (`Region_Filter_Uses_Accurate_Centroid_At_Large_Longitude` test).
2. **Long ways leaking across tiles** — linear layers and route members are
   clipped to the tile rectangle (Liang–Barsky in degrees), so tile geometry no
   longer extends hundreds of metres into neighbours.
3. **Face corner overflow** — convex caps with more than 12 corners are split
   into triangles (`ReadSurfs ... > MAXPOINTS` from `hlbsp` on round buildings).
4. **Water contents** — every face of a water brush uses the water texture;
   `!WATER1` is auto-detected from `liquids.wad`.

## Reproduce inspection

```bash
dotnet run --project src/Osm2ValveMaps.BspInfo -c Release -- out/bsp/ny_manhattan1_tile_001.bsp
dotnet run --project src/Osm2ValveMaps.BspInfo -c Release -- out/bsp/ny_manhattan1_tile_001.bsp --json
```
