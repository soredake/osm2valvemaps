# Compilation and BSP verification (2026-12-24, updated 2026-12-25)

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

## Session 2026-12-25: six world extracts (fresh OSM API data)

Six extracts were fetched from `api.openstreetmap.org/api/0.6/map` on
2026-12-24 and compiled on 2026-12-25 with the same command line as below
(`--no-vis --no-rad`, eleven layers, campaign linking). Every BSP was read by
`bspinfo`; no compile error and no `bspinfo` failure occurred.

| Extract | Region | Tiles / BSPs | Total size | Max limit used | Other limits >20% |
| --- | --- | ---: | ---: | --- | --- |
| cairo | Egypt, Cairo centre | 9 | 8.1 MB | clipnodes 43.7% | planes 25.9%, vertices 25.6% |
| capetown | South Africa, Cape Town | 27 | 19.9 MB | clipnodes 30.8% | planes 21.9% |
| saopaulo | Brazil, São Paulo centre | 56 | 33.9 MB | clipnodes 39.0% | planes 28.5% |
| vancouver | Canada, Vancouver | 67 | 59.4 MB | clipnodes 59.8% | planes 46.6% |
| singapore | Singapore | 33 | 22.4 MB | clipnodes 39.4% | planes 34.4% |
| sydney | Australia, Sydney | 76 | 47.2 MB | clipnodes 45.9% | planes 33.6% |

Total: 268 tiles, 268 BSPs, 0 errors. The worst tile in the whole run
(Vancouver) used 59.8% of the clipnode limit and 46.6% of the plane limit, so
the automatic tiler (`--tile auto`) kept every map inside the GoldSrc chart
with a wide margin.

Campaign linking stayed consistent: `info_landmark` and `trigger_changelevel`
counts match the tile manifests in every project (Cairo 32/32, Cape Town
126/126, São Paulo 278/278, Vancouver 338/338, Singapore 154/154,
Sydney 392/392), and every tile has exactly one `info_player_start`,
`light_environment` and `worldspawn`.

Layer textures in these BSPs match the table further down, with one regional
difference: Cairo (desert) has no `!water1` and no `out_pave1`, because the
extract contains no water bodies and no route relations. All six extracts
produce `out_wall1a`/`out_roof4` buildings, `out_gravel` ground,
`out_pave2` roads, `out_wall8` barriers, `out_shrb1`/`trrm_wood` trees and the
`sky` shell; the five coastal extracts add `!water1` water surfaces.

Vertical extent per tile stayed realistic: ground and roads near z = 0, the
tallest building tops at 8,682 units (Singapore, 289 m) and 8,322 units
(Sydney, 277 m), and negative minima only where the extract has coast or
terrain below sea level (Sydney −453, Vancouver −273 units).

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
| `odesa.osm` | user extract (Odessa centre) | 4 | 4 | 0 | clipnodes 35.2% |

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

`odesa.osm` is the case that needed the tiler: as one map it exports 3,224
solid brushes and 21,859 face-plane definitions, and `SC-BSP` stopped with
`Exceeded MAX_MAP_CLIPNODES` (the run also printed "Ambiguous leafnode content"
warnings, which are harmless). With `--tile auto` the same extract becomes 4
maps of 631, 504, 453 and 490 brushes; all four compile, and the largest tile
uses 11,525 of 32,767 clipnodes (35.2%).

### Full four-stage run (CSG, BSP, VIS, RAD)

The same four Odessa tiles were compiled through all four stages on
2026-12-25 with `--fast-vis --fast-rad --threads 8`. The run finished in under
90 seconds, and `bspinfo` found real data in both late lumps:

| Tile | Brushes | Faces | Clipnodes | Visibility | Lighting |
| --- | ---: | ---: | ---: | ---: | ---: |
| tile_001 | 631 | 6,995 (10.7%) | 11,525 (35.2%) | 776,146 B | 1,738,866 B |
| tile_002 | 504 | 5,106 (7.8%) | 7,379 (22.5%) | 302,322 B | 2,568,015 B |
| tile_003 | 453 | 4,496 (6.9%) | 7,417 (22.6%) | 195,676 B | 2,880,054 B |
| tile_004 | 490 | 4,779 (7.3%) | 7,101 (21.7%) | 292,359 B | 2,016,366 B |

Campaign links match across the set: tile_001 has `info_landmark` gates to
tile_002 and tile_004, tile_002 adds gate to tile_003, and every gate name has
its pair on the other side. Each tile has one `info_player_start`, one
`light_environment` and one `worldspawn`.

VIS without `-fast` is far slower than this table suggests: full-quality
`SC-VIS` ran more than 15 minutes on tile_001 with 8 threads and did not finish.
Test and verification runs therefore pass `--fast-vis --fast-rad`, and the full
run on these four tiles took under 90 seconds with both flags.

### Plane budget after the 2026-12-25 export cuts

`odesa.osm` exported 3,224 brushes and 21,859 face-plane definitions, and that
plane count is what broke `SC-BSP`. The two maps below were exported from the
same `odesa.osm` with the same options: `before` from commit `d2914cb`,
`after` from `e14b11e`. The counts are face lines per texture in each `.map`
file, so every number can be checked with `grep -c`:

| Texture | What it draws | Before | After | Change |
| --- | --- | ---: | ---: | ---: |
| `OUT_WALL1A` | building walls, road sides, poles, signs | 7,399 | 5,930 | −1,469 |
| `OUT_SHRB1` | tree canopy (two tiers instead of three) | 4,590 | 3,060 | −1,530 |
| `OUT_GALV1` | rails and rail steel | 2,376 | 1,632 | −744 |
| `OUT_ROOF4` | roofs, signal heads, wire | 1,815 | 1,671 | −144 |
| `C1A0_LABFLRB` | building bottoms, indoor slabs | 1,749 | 1,683 | −66 |
| `TRRM_WOOD` | tree trunks | 1,530 | 1,530 | 0 |
| `OUT_GRAVEL` | rail bed and ground patches | 852 | 554 | −298 |
| `OUT_PAVE1` | route ribbons | 780 | 156 | −624 |
| `OUT_WALL8` | barriers and fences | 372 | 258 | −114 |
| `OUT_PAVE2` | road surfaces | 365 | 158 | −207 |
| `SKY` | sky shell | 30 | 30 | 0 |
| `OUT_GRND1` | grass patches | 1 | 1 | 0 |
| **Total** | | **21,859** | **16,663** | **−5,196** |

Brushes fell from 3,224 to 2,460 (−764), that is −23.8% of the planes. The
−1,530 on `OUT_SHRB1` is the removed canopy tier, one brush per tree. The rest
(−3,666) is the centreline merge, spread over the materials that draw long
ribbons: rails, route ribbons, road surfaces and road sides.

The merge uses Douglas–Peucker on each centreline. The allowed sideways move is
half the feature width, capped at 0.35 m, so a 6.5 m road straightens by up to
0.35 m while a 0.12 m rail and a 0.3 m fence keep their line. That tolerance is
well under OSM node spacing; only points that sit on the chord are dropped. One
brush per straight run replaces one brush per node pair. Duplicate points and
steps under 5 cm are removed too, because they export as brushes with no width.
A closed way (a roundabout, a loop route) keeps its repeated first node, so the
ring stays closed. The canopy lost its smallest tier, which was a few
centimetres of radius wide.

The single map still exceeds `MAX_MAP_CLIPNODES` at 16,663 planes (the measured
cost is about 2.7 clipnodes per plane on these dense tiles, so the safe single
map is near 11,000-12,000 planes), therefore `--tile auto` stays the answer for
this extract.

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

Values from `bspinfo --json` across the compiled BSPs (units at 30 units/metre).
The power line, pole, signal, sign and amenity rows are measured by
`RealisticSizeTests` on a one-feature export, not only read from the BSP:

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
| Power lines / trolley wire | `out_roof4` | wire at 8 m (7-9 m real range), 8 cm wide; trolleybus contact wire at 5.5 m |
| Power pole / crossarm | `out_wall1a` | 8 m pole, 1.8 m crossarm at 7.1-7.25 m |
| Traffic signal | `out_wall1a`, `out_roof4` | 5 m mast, 0.4 m head at 3.65-4.75 m (driver eye height) |
| Road sign / stop sign | `out_wall1a`, `out_roof4` | 2.4 m post, 0.75 m plate starting at 1.9 m |
| Amenity marker | `out_roof4` | 0.4 x 0.4 m post, 1 m tall |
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
