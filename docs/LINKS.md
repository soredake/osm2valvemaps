# Links and references

Primary sources and tools gathered while researching `osm2valvemaps` (last
checked 2026-12-21). For the conclusions those sources support, read
[ENGINE_LIMITS.md](ENGINE_LIMITS.md) first. Add new entries under the category
that owns them, with a short note on what the link supports.

The Valve Developer Community (VDC) wiki may send automated clients through an
anti-bot page; open those links in a browser when a direct fetch fails.

## Project and formats

- [osm2vmf](https://github.com/lewa-j/osm2vmf) — upstream project and fork base.
- [osm2vmf PR #2](https://github.com/lewa-j/osm2vmf/pull/2) — the existing basic
  GoldSrc `.map` exporter.
- [OpenStreetMap](https://www.openstreetmap.org/) and
  [OSM XML](https://wiki.openstreetmap.org/wiki/OSM_XML) — map export and input
  format.
- [Bayazit polygon decomposition](https://mpen.ca/406/bayazit) — convex
  decomposition used for building footprints.
- [Valve Map Format](https://developer.valvesoftware.com/wiki/Valve_Map_Format)
  and [VMF (Valve Map Format)](https://developer.valvesoftware.com/wiki/VMF_(Valve_Map_Format))
  — VMF format reference.
- [MAP file format](https://developer.valvesoftware.com/wiki/MAP_(file_format))
  — GoldSrc and Source `.map` brush text syntax.
- [BSP (GoldSrc)](https://developer.valvesoftware.com/wiki/BSP_(GoldSrc)),
  [BSP30](https://developer.valvesoftware.com/wiki/BSP30),
  [BSP (Source)](https://developer.valvesoftware.com/wiki/BSP_(Source)), and
  [Source BSP file format](https://developer.valvesoftware.com/wiki/Source_BSP_File_Format)
  — compiled BSP versions and lumps.
- [Wavefront OBJ](https://en.wikipedia.org/wiki/Wavefront_.obj_file) — plain
  mesh export format.
- [Brush](https://developer.valvesoftware.com/wiki/Brush),
  [Entity](https://developer.valvesoftware.com/wiki/Entity),
  [Edict](https://developer.valvesoftware.com/wiki/Edict), and
  [Hammer units](https://developer.valvesoftware.com/wiki/Hammer_units) — basic
  VDC concepts.

## Limits and dimensions

- [Engine and map limits](ENGINE_LIMITS.md) — this repository's distilled
  reference, with the baseline each number applies to.
- [VDC Entity limit](https://developer.valvesoftware.com/wiki/Entity_limit) —
  edict budgets and protocol ceilings.
- [VDC Template:Engine Limits](https://developer.valvesoftware.com/wiki/Template:Engine_Limits)
  — engine limit tables.
- [VDC Dimensions](https://developer.valvesoftware.com/wiki/Dimensions),
  [GoldSrc Dimensions](https://developer.valvesoftware.com/wiki/GoldSrc_Dimensions),
  and [Dimensions (Half-Life 2 and Counter-Strike: Source)](https://developer.valvesoftware.com/wiki/Dimensions_(Half-Life_2_and_Counter-Strike:_Source))
  — player and entity dimensions.
- [TWHL: Compiler charts and limits](https://twhl.info/wiki/page/Tutorial%3A_Compiler_charts_and_limits)
  — GoldSrc stock and modern VHLT lump budgets.
- [TWHL: Total Map Optimisation Part 3](https://twhl.info/wiki/page/Tutorial:_Total_Map_Optimisation_Part_3_(wpoly,_clipnodes,_engine_limits,_compile_parameters))
  — `wpoly`, clipnodes, engine limits, and compile parameters.
- [TWHL: Going beyond 8192 units, Part 1](https://twhl.info/wiki/page/Tutorial:_Going_beyond_8192_units:_Part_1)
  and [Part 2](https://twhl.info/wiki/page/Tutorial:_Going_beyond_8192_units:_Part_2)
  — large-map experiments and constraints.
- [TWHL: GoldSource Error: Brush Outside World](https://twhl.info/wiki/page/GoldSource_Error%3A_Brush_Outside_World)
  — world-bound failure mode.
- [VDC MAX_MAP_BRUSHSIDES](https://developer.valvesoftware.com/wiki/MAX_MAP_BRUSHSIDES)
  — brush-side limit.
- [Half-Life 25th Anniversary update notes](https://www.half-life.com/en/halflife/25th)
  — edicts 900 → 1,200 and sentence limit changes.
- [ValveSoftware/halflife #1777](https://github.com/ValveSoftware/halflife/issues/1777)
  — `num_edicts` clamping and the 2,048 protocol maximum.
- [twhl-community/halflife-updated #182](https://github.com/twhl-community/halflife-updated/issues/182)
  — increasing maximum map bounds; network coordinate reasoning.
- [ValveSoftware/Source-1-Games #5462](https://github.com/ValveSoftware/Source-1-Games/issues/5462)
  — SDK 2013 SP/MP limit-increase request listing the original values.

## GoldSrc, Half-Life 1, and Counter-Strike 1.6

- [ValveSoftware/halflife](https://github.com/ValveSoftware/halflife) — HLSDK
  and compile-tools source.
- [`utils/common/bspfile.h`](https://github.com/ValveSoftware/halflife/blob/master/utils/common/bspfile.h)
  — original tool lump limits.
- [`utils/common/bsplib.h`](https://github.com/ValveSoftware/halflife/blob/master/utils/common/bsplib.h)
  — BSP writer implementation.
- [VDC GoldSrc](https://developer.valvesoftware.com/wiki/GoldSrc) and
  [GoldSrc (25th anniversary)](https://developer.valvesoftware.com/wiki/GoldSrc_(25th_anniversary))
  — engine branches and version details.
- [VDC Liblist.gam](https://developer.valvesoftware.com/wiki/Liblist.gam) and
  [Liblist.gam/Counter-Strike 1.6](https://developer.valvesoftware.com/wiki/Liblist.gam/Counter-Strike_1.6)
  — per-mod settings such as default edicts.
- [VDC Get a Life.fgd](https://developer.valvesoftware.com/wiki/Get_a_Life.fgd)
  — Half-Life 1 entity definitions; and
  [Counter-Strike.fgd](https://developer.valvesoftware.com/wiki/Counter-Strike.fgd)
  — Counter-Strike 1.6 entity definitions.
- [TWHL WAD](https://twhl.info/wiki/page/WAD),
  [worldspawn](https://twhl.info/wiki/page/worldspawn), and
  [delta.lst](https://twhl.info/wiki/page/delta.lst) — textures, map entity,
  and networking field tables.
- [TWHL brush entity](https://twhl.info/wiki/page/brush_entity),
  [func_detail](https://twhl.info/wiki/page/func_detail), and
  [func_wall](https://twhl.info/wiki/page/func_wall) — brush behaviour
  relevant to geometry and entity budgets.
- [ReGameDLL_CS PR #953](https://github.com/rehlds/ReGameDLL_CS/pull/953) —
  experimental `delta.lst` player origin range ±32,768 (modded CS, not vanilla).
- [ReAPI CSSDK const.h](https://github.com/rehlds/ReAPI/blob/master/reapi/include/cssdk/common/const.h)
  — Counter-Strike edict and network constants.

## Sven Co-op

- [Sven Co-op 5.0 change log](https://wiki.svencoop.com/Change_log/5.0) —
  raised brush, edict, leaf, and compiler limits; `largemap_aware`.
- [Sven Co-op 5.03 change log](https://wiki.svencoop.com/Change_log/5.03) and
  [5.18 change log](https://wiki.svencoop.com/Change_log/5.18) — follow-up
  engine and compiler changes.
- [Sven Co-op manual changelog](https://svencoop.com/manual/changelog.html) —
  official manual changelog.
- [Sven Co-op FGD](https://wiki.svencoop.com/Mapping/Sven_Co-op_FGD) — entity
  definitions and mapping reference.
- [VDC Svengine](https://developer.valvesoftware.com/wiki/Svengine) — engine
  modification overview.
- [bspguy: Porting Sven Co-op maps to Half-Life](https://github.com/wootguy/bspguy/wiki/Porting-Sven-Co%E2%80%90op-Maps-to-Half%E2%80%90Life)
  — practical caveats on Sven limits and porting back to GoldSrc.

## Xash3D FWGS

- [FWGS/xash3d-fwgs](https://github.com/FWGS/xash3d-fwgs) — engine source.
- [gameinfo.md](https://github.com/FWGS/xash3d-fwgs/blob/master/Documentation/gameinfo.md)
  — configuration reference, including `max_edicts`.
- [`common/bspfile.h`](https://github.com/FWGS/xash3d-fwgs/blob/master/common/bspfile.h)
  — BSP lump limits, and
  [`engine/common/net_buffer.c`](https://github.com/FWGS/xash3d-fwgs/blob/master/engine/common/net_buffer.c)
  — coordinate write scaling for Big World.
- [Xash3D docs: Primary limits](https://xash3d.ru/doku.php?id=xash3d:en:primary_limits)
  and [Other limits](https://xash3d.ru/doku.php?id=xash3d:en:other_limits) —
  older official limit documentation.
- [xash3d.org](https://xash3d.org/) — project home.
- [Xash3D Archive change log](https://github.com/FWGS/Xash3DArchive/blob/master/change.log)
  — historical engine changes and limit notes.
- [VDC Xash3D](https://developer.valvesoftware.com/wiki/Xash3D) — overview.
- [SNMetamorph's Xash3D posts](https://snmetamorph.github.io/posts/tags/xash-3-d)
  — community posts on engine changes, compilers, and large maps.

## Half-Life 2 and Source SDK 2013

- [ValveSoftware/source-sdk-2013](https://github.com/ValveSoftware/source-sdk-2013)
  — SDK source and public headers.
- [Public headers at 44f8f18c](https://github.com/ValveSoftware/source-sdk-2013/tree/44f8f18c/src/public)
  — the pre-TF2-sync baseline used by `ENGINE_LIMITS.md` (`bspfile.h`,
  `worldsize.h`, `coordsize.h`, `const.h`).
- [Baseline commit 44f8f18c](https://github.com/ValveSoftware/source-sdk-2013/commit/44f8f18c)
  — "Move `mp` to the root directory".
- [Source `bspfile.h` on master](https://github.com/ValveSoftware/source-sdk-2013/blob/master/src/public/bspfile.h)
  — TF2-synced headers with higher limits; do not use for Half-Life 2 defaults.
- [VDC Displacements](https://developer.valvesoftware.com/wiki/displacements) —
  displacement surface budgets for Source.
- [VDC Command Line Options](https://developer.valvesoftware.com/wiki/Command_Line_Options)
  — Source engine and tool flags.

## Compilers, editors, and tools

- [Hammer++ tools list](https://github.com/ficool2/HammerPlusPlus-Website/blob/main/tools.html)
  — compiler builds and limit-raising tools for Source 1.
- [ericw-tools `qbsp/map.cc`](https://github.com/ericwa/ericw-tools/blob/master/qbsp/map.cc)
  — reference MAP brush and plane winding parsing from a Quake-lineage compiler.
- [wootguy/bspguy](https://github.com/wootguy/bspguy) — BSP inspection and
  porting tool.
