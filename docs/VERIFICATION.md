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

`odesa.osm` is the case that needed the tiler: at the 2026-12-25 export one
map gave 2,412 brushes and 15,820 face-plane definitions, and that plane count
is what broke `SC-BSP`. With `--tile auto` the same extract became 4 maps of
385, 365, 367 and 345 brushes after the plane cuts below; all four compile, and
the largest tile uses 9,156 of 32,767 clipnodes (27.9%). The current export is
smaller — 2,084 brushes and 12,653 face-plane definitions — because polygons are
now clipped to the extract bounds and street props, leisure/amenity areas and
tram route ribbons changed the layer mix; the four-tile compile numbers were
measured before those changes.

### Full four-stage run (CSG, BSP, VIS, RAD)

The same four Odessa tiles were compiled through all four stages on
2026-12-25 with `--fast-vis --fast-rad --threads 8`. The run finished in under
90 seconds, and `bspinfo` found real data in both late lumps:

| Tile | Brushes | Faces | Clipnodes | Visibility | Lighting |
| --- | ---: | ---: | ---: | ---: | ---: |
| tile_001 | 385 | 5,352 (8.2%) | 9,156 (27.9%) | 444,827 B | 1,708,017 B |
| tile_002 | 365 | 4,736 (7.2%) | 6,628 (20.2%) | 256,462 B | 2,551,650 B |
| tile_003 | 367 | 4,151 (6.3%) | 6,875 (21.0%) | 164,405 B | 2,861,670 B |
| tile_004 | 345 | 4,241 (6.5%) | 6,640 (20.3%) | 234,324 B | 1,964,130 B |

Campaign links match across the set: tile_001 has `info_landmark` gates to
tile_002 and tile_004, tile_002 adds gate to tile_003, and every gate name has
its pair on the other side. Each tile has one `info_player_start`, one
`light_environment` and one `worldspawn`.

VIS without `-fast` is far slower than this table suggests: full-quality
`SC-VIS` ran more than 15 minutes on tile_001 with 8 threads and did not finish.
Test and verification runs therefore pass `--fast-vis --fast-rad`, and the full
run on these four tiles took under 90 seconds with both flags.

### Plane budget after the export cuts

`odesa.osm` now exports 2,084 brushes and 12,653 face-plane definitions at the
current default scale, with the layout clipped to the extract bounds like the
CLI does. The table below preserves the previous scale run as the baseline and
records the current export. The counts are face lines per texture in each
`.map` file, so every number can be checked with `grep -c`:

| Texture | What it draws | Baseline (old scale) | Current (52.49/39.37 HU/m) | Change |
| --- | --- | ---: | ---: | ---: |
| `OUT_WALL1A` | building walls, road and sidewalk sides, poles, signs, prop frames | 7,399 | 5,889 | −1,510 |
| `OUT_SHRB1` | tree canopy (one cone per tree) | 4,590 | 470 | −4,120 |
| `OUT_GALV1` | rails and rail steel | 2,376 | 588 | −1,788 |
| `OUT_ROOF4` | roofs, pitched roof caps, signal heads, wire, prop tops | 1,815 | 2,577 | +762 |
| `C1A0_LABFLRB` | building bottoms, crossing stripes, indoor slabs | 1,749 | 1,137 | −612 |
| `TRRM_WOOD` | tree trunks | 1,530 | 470 | −1,060 |
| `OUT_GRAVEL` | rail bed, ground patches and undersides | 852 | 620 | −232 |
| `OUT_PAVE1` | route ribbons (bus and tram) and raised sidewalk tops | 780 | 528 | −252 |
| `OUT_WALL8` | barriers and fences | 372 | 204 | −168 |
| `OUT_PAVE2` | road and parking surfaces | 365 | 139 | −226 |
| `SKY` | sky shell | 30 | 30 | 0 |
| `OUT_GRND1` | grass patches | 1 | 1 | 0 |
| **Total** | | **21,859** | **12,653** | **−9,206** |

`tests/Osm2ValveMaps.Tests/OdesaExportTests.cs` pins the current column. Compared
with the 2026-12-25 export (2,412 / 15,820), the bounds clip removes off-region
buildings, trees and roads; street props add wall/roof faces, and tram route
ribbons over railway tracks add `OUT_PAVE1` faces. The four-tile compile numbers
above predate these changes and are kept as the compile-time record.

The `Now` column comes from `--stats`, so it is one command and not a set of
hand greps:

```bash
osm2valvemaps testdata/odesa.osm -map --novmf --profile sven --stats
```

The report prints a layer table (brushes, planes, entities) and a texture table
(faces per texture) for every `.map` written, including each tile of a
`--tile auto` run. Both tables end in a total that equals the numbers in the CLI
summary line.

Brushes fell from the 3,224-brush baseline to 2,084 (−1,140), and planes from
21,859 to 12,653 (−9,206). The 2026-12-25 cut list below explains the first
reduction (to 2,412 / 15,820); the remaining drop comes from clipping polygons to
the extract bounds and from the new feature layers. Eight blocks in the extract
carry a multipolygon
courtyard, and those are now cut out of the solid rather than filled, which adds
the inner wall faces such a block needs. The cuts, largest first:

1. **Centreline merge** (−3,666 before the next two cuts): Douglas–Peucker on
every road and ribbon, tolerance = half the feature width up to 0.35 m.
2. **One crown cone per tree** (−1,530): the crown is a single tapering frustum
instead of three stacked ones. The trunk stays, so a tree costs two brushes, not
four.
3. **Street tram loses its ballast bed** (−618: bed top, bottom and side faces):
Odessa is all `railway=tram`, and a tram rail sits flush in the road surface, so
the bed only duplicated the road.
4. **Three zebra stripes instead of five** (−264): still reads as a crossing.
5. **Hidden brushes dropped** (−486 planes, −77 brushes): a brush that sits
completely inside another solid brush is never drawn, so the exporter reads its
own output back and removes it. This catches exact duplicates in the source
(several `tram_stop` nodes at one point, a duplicated building part) and objects
that landed inside the ground or sky shell. Containment is tested against the
brush volume built from its planes, not against its face points. Route ribbons
no longer reach this pass: `MapLayout` now draws one ribbon per street way, so a
way shared by two route relations is drawn once and 64 brushes remain for this
step.

A list of what is left shows the floor: building walls, roofs and bottom faces
are real geometry, one plane per wall and one per brush for the bottom.

The merge uses Douglas–Peucker on each centreline. The allowed sideways move is
half the feature width, capped at 0.35 m, so a 6.5 m road straightens by up to
0.35 m while a 0.12 m rail and a 0.3 m fence keep their line. That tolerance is
well under OSM node spacing; only points that sit on the chord are dropped. One
brush per straight run replaces one brush per node pair. Duplicate points and
steps under 5 cm are removed too, because they export as brushes with no width.
A closed way (a roundabout, a loop route) keeps its repeated first node, so the
ring stays closed. The crown lost its upper ring, which was a few centimetres of
radius wide.

The single map still sits above the measured `MAX_MAP_CLIPNODES` ceiling at
12,653 planes (the cost is about 2.7 clipnodes per plane on these dense tiles,
so the safe single map is near 11,000-12,000 planes), therefore `--tile auto`
stays the answer for this extract.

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

Values from `bspinfo --json` across the compiled BSPs (units at units-per-metre).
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
