# Links and references

Primary sources and tools gathered while researching `osm2valvemaps` (last
checked 2026-12-24; source review outcomes are in [LINK_AUDIT.md](LINK_AUDIT.md)). For the conclusions those sources support, read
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
  format. See [OSM XML input format and parser notes](OSM_XML.md) for primitive
  semantics, extract/history caveats, multipolygons, and this parser's coverage.
- [OSM building heights and 3D preview research](OSM_BUILDING_3D.md) — current
  height-tag handling, roof-tag gaps, 3D-preview scope, and terrain-elevation distinction.
- [OSM file formats](https://wiki.openstreetmap.org/wiki/OSM_file_formats),
  [OSM XML DTD](https://wiki.openstreetmap.org/wiki/OSM_XML/DTD), and
  [API v0.6 DTD](https://wiki.openstreetmap.org/wiki/OSM_Protocol_Version_0.6/DTD)
  — XML structure and distinction from binary/compressed formats.
- [OSM Elements](https://wiki.openstreetmap.org/wiki/Elements),
  [Node](https://wiki.openstreetmap.org/wiki/Node),
  [Way](https://wiki.openstreetmap.org/wiki/Way), and
  [Relation](https://wiki.openstreetmap.org/wiki/Relation) — primitive identity,
  coordinates, ordered references, and member roles.
- [Multipolygons](https://wiki.openstreetmap.org/wiki/Relation:multipolygon)
  and [ring assembly algorithm](https://wiki.openstreetmap.org/wiki/Relation:multipolygon/Algorithm)
  — outer/inner rings, split boundaries, and holes.
- [Planet.osm/full](https://wiki.openstreetmap.org/wiki/Planet.osm/full) —
  historical primitive versions in full-history extracts.
- [Overpass API](https://wiki.openstreetmap.org/wiki/Overpass_API) and
  [Overpass API QL](https://wiki.openstreetmap.org/wiki/Overpass_API/Overpass_QL)
  — query recursion, incomplete references, and bbox selection semantics.

## Getting OSM data

See [Getting OSM data](OSM_EXPORT.md) for this repository's export workflow and
measured limits.

- [openstreetmap.org/export](https://www.openstreetmap.org/export) — Export tab;
  posts to `/export/finish`, guards area size, exposes `minlat`/`minlon`/`maxlat`/`maxlon`.
- [API v0.6: retrieving map data by bounding box](https://wiki.openstreetmap.org/wiki/API_v0.6#Retrieving_map_data_by_bounding_box:_GET_.2Fapi.2F0.6.2Fmap)
  — `GET /api/0.6/map?bbox=left,bottom,right,top`, 0.25 sq° and 50,000-node
  ceilings, and which relations/ways the box omits.
- [API usage policy](https://operations.osmfoundation.org/policies/api/) —
  User-Agent and thread requirements; bulk users must use extracts, not the API.
- [RU:Экспорт](https://wiki.openstreetmap.org/wiki/RU:%D0%AD%D0%BA%D1%81%D0%BF%D0%BE%D1%80%D1%82)
  — Russian-language Export walkthrough and bulk-download alternatives.
- [Export](https://wiki.openstreetmap.org/wiki/Export) — Export tab overview and
  other-format sources (Overpass, Planet.osm, Geofabrik, OSM France).
- [Geofabrik downloads](https://download.geofabrik.de/) and
  [OSM France extracts](https://download.openstreetmap.fr/extracts/) — regional
  `.osm.pbf` extracts for large areas.
- [Osmium](https://osmcode.org/osmium-tool/) — converts `.osm.pbf` extracts to
  `.osm` XML (`osmium cat`) and crops them.
- [LearnOSM: Getting OSM Data](https://learnosm.org/en/osm-data/getting-data)
  — practical data acquisition/export choices (secondary guidance, not the
  format specification).
- [Bayazit polygon decomposition](https://mpen.ca/406/bayazit) — convex
  decomposition used for building footprints.
- [Valve Map Format](https://developer.valvesoftware.com/wiki/Valve_Map_Format)
  and [VMF (Valve Map Format)](https://developer.valvesoftware.com/wiki/VMF_(Valve_Map_Format))
  — VMF format reference.
- [.NET library](https://github.com/LogicAndTrick/sledge-formats) — Sledge
  formats/parser integration is used as a second-reader validation for emitted
  GoldSrc/Valve `.map` files; production export remains owned by this project.
  See the [Sledge.Formats.Map package](https://www.nuget.org/packages/Sledge.Formats.Map).
- [Sledge.Formats](https://github.com/LogicAndTrick/sledge-formats) and
  [Sledge.Formats.Map NuGet](https://www.nuget.org/packages/Sledge.Formats.Map)
  — .NET MAP/VMF parsers and serializers used for MAP output validation.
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

## BSP and map libraries

- [srctools](https://github.com/TeamSpen210/srctools) — Python tools for
  Source VMF, BSP, FGD, and other formats.
- [sourcepp](https://github.com/craftablescience/sourcepp),
  [project site](https://sourcepp.org/) — Source BSP v17–27 and other formats;
  also provides a WAD v3 library and C#/Python wrappers for selected libraries.
- [goldutil](https://github.com/L-P/goldutil),
  [CLI documentation](https://l-p.github.io/goldutil/) — GoldSrc utilities;
  its [BSP parser](https://github.com/L-P/goldutil/blob/master/goldsrc/bsp/bsp.go)
  explicitly describes itself as incomplete and stores clipnodes as raw data.
- [bsp_tool](https://github.com/snake-biscuits/bsp_tool) — Python BSP analysis;
  its [GoldSrc branch](https://github.com/snake-biscuits/bsp_tool/blob/master/bsp_tool/branches/valve/goldsrc.py)
  defines BSP30 clipnodes. Review its GPL-3.0 license before integration.
- [LibBSP](https://github.com/wfowler1/LibBSP) — C# library for BSP structures
  across several Quake-derived engines; verify target-specific support before use.
- [gsparser](https://github.com/robmikh/gsparser) — Rust parsers for GoldSrc
  formats, including BSP, MDL, and WAD3.

## Format details

- [TWHL VERC: MAP File Format Specification](https://twhl.info/wiki/page/VERC%3A_MAP_File_Format_Specification) — textual brush/entity grammar and plane/texture mapping fields.
- [TWHL Specification: WAD3](https://twhl.info/wiki/page/Specification%3A_WAD3) — miptex headers, dimensions, mipmaps, palette and directory structure.
- [TWHL Ripent](https://twhl.info/wiki/page/Ripent) — entity-lump extraction/replacement workflow; relevant to entity-only compilation.
- [TWHL plane](https://twhl.info/wiki/page/plane), [leaf](https://twhl.info/wiki/page/leaf), and [HULL](https://twhl.info/wiki/page/HULL) — BSP partition and collision-hull concepts.
- [TWHL visgroup](https://twhl.info/wiki/page/visgroup) — editor-side grouping; not a GoldSrc MAP runtime feature.
- [TWHL CSG](https://twhl.info/wiki/page/CSG), [BSP](https://twhl.info/wiki/page/BSP), [VIS](https://twhl.info/wiki/page/VIS), and [RAD](https://twhl.info/wiki/page/RAD) — compiler stage responsibilities.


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
- [ZHLT: Common Mapping Problems](https://thederevtso.github.io/zhlt.info.mirror-unofficial/common-mapping-problems.html)
  — the ZHLT troubleshooting guide behind the compiler errors this tool budgets
  for: `MAX_MAP_CLIPNODES`, `MAX_MAP_FACES`, `MAX_MAP_PLANES`, brush outside
  world, leafnode and portal problems, with the geometry cause and fix for each.
  (Unofficial mirror of the original `zhlt.info` page, which is offline.)
- [TWHL: Going beyond 8192 units, Part 1](https://twhl.info/wiki/page/Tutorial:_Going_beyond_8192_units:_Part_1)
  and [Part 2](https://twhl.info/wiki/page/Tutorial:_Going_beyond_8192_units:_Part_2)
  — large-map experiments and constraints.
- [TWHL: GoldSource Error: Brush Outside World](https://twhl.info/wiki/page/GoldSource_Error%3A_Brush_Outside_World)
  — world-bound failure mode.
- [VDC MAX_MAP_BRUSHSIDES](https://developer.valvesoftware.com/wiki/MAX_MAP_BRUSHSIDES)
  - brush-side limit.
- [Left 4 Dead 2 VMF sample](https://pastebin.com/raw/qHVcG7HL) - real format 100
  VMF (`editorbuild 9520`, plural `cordons`, L4D2 sky/materials, `info_survivor_position`).
- [ValveBSP header structures](https://pysourcesdk.github.io/ValveBSP/datastructures/header.html)
  - `lump_t_L4D2` / `dheader_t_L4D2` version-first field order.
- [ValveBSP lump 19 (brush sides)](https://pysourcesdk.github.io/ValveBSP/datastructures/lumps/lump_19.html)
  - original 8-byte `dbrushside_t` versus Portal 2's variant.
- [icewind1991/vbsp issue #24](https://github.com/icewind1991/vbsp/issues/24)
  - independent report that L4D2 v21's `lump_t` field order differs from other v21 games.
## Limits and milestones

- [Half-Life 25th Anniversary update notes](https://www.half-life.com/en/halflife/25th)
  — first-party release notes; consult together with the engine/source baseline
  before applying changed runtime limits.
- [ValveSoftware/halflife #1777](https://github.com/ValveSoftware/halflife/issues/1777)
  — issue discussion about `num_edicts` clamping and the 2,048 protocol maximum;
  issue discussion is supporting evidence, not a normative engine specification.
- [twhl-community/halflife-updated #182](https://github.com/twhl-community/halflife-updated/issues/182)
  — community issue discussing larger map bounds and network coordinates.
- [ValveSoftware/Source-1-Games #5462](https://github.com/ValveSoftware/Source-1-Games/issues/5462)
  — SDK 2013 SP/MP limit-increase request listing original values; issue, not a
  supported limit contract.

## GoldSrc, Half-Life 1, and Counter-Strike 1.6

- [ValveSoftware/halflife](https://github.com/ValveSoftware/halflife) — HLSDK
  and compile-tools source.
- [`utils/common/bspfile.h`](https://github.com/ValveSoftware/halflife/blob/master/utils/common/bspfile.h)
  — original tool lump limits.
- [`utils/common/bsplib.h`](https://github.com/ValveSoftware/halflife/blob/master/utils/common/bsplib.h)
  — BSP writer implementation.
- [twhl-community/halflife-unified-sdk](https://github.com/twhl-community/halflife-unified-sdk)
  — community-maintained Half-Life SDK with Opposing Force and Blue Shift merged in.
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
- [SteamDB: Half-Life launch configuration](https://steamdb.info/app/70/config/)
  — `hl.exe` and the `+map` startup argument used by the game launcher.
- [SteamDB: Counter-Strike launch configuration](https://steamdb.info/app/10/config/)
  — `hl.exe -game cstrike`; the map can be started with `+map <name>`.
- [Fandom: Half-Life console commands (Russian)](https://halflife.fandom.com/ru/wiki/%D0%9A%D0%BE%D0%BD%D1%81%D0%BE%D0%BB%D1%8C%D0%BD%D1%8B%D0%B5_%D0%BA%D0%BE%D0%BC%D0%B0%D0%BD%D0%B4%D1%8B)
  — community reference for GoldSrc console/startup commands.
- [SourceRuns: Half-Life maps](https://wiki.sourceruns.org/Half-Life-Maps.html)
  — community reference for map names and starting Half-Life maps.
- [TWHL: Tips for Beginner Mappers](https://twhl.info/wiki/page/Tutorial:_Tips_for_Beginner_Mappers)
  — practical GoldSrc mapping guidance.

## Sven Co-op

- [Sven Co-op 5.0 change log](https://wiki.svencoop.com/Change_log/5.0) —
  raised brush, edict, leaf, and compiler limits; `largemap_aware`.
- [Sven Co-op 5.03 change log](https://wiki.svencoop.com/Change_log/5.03) and
  [5.18 change log](https://wiki.svencoop.com/Change_log/5.18) — follow-up
  engine and compiler changes.
- [SteamDB: Sven Co-op launch configuration](https://steamdb.info/app/225840/config/)
  — identifies `svencoop.exe` as the Windows executable and `svencoop.sh` on Linux.
- [Sven Co-op manual changelog](https://svencoop.com/manual/changelog.html) —
  official manual changelog.
- [Sven Co-op FGD](https://wiki.svencoop.com/Mapping/Sven_Co-op_FGD) — entity
  definitions and mapping reference.
- [VDC Svengine](https://developer.valvesoftware.com/wiki/Svengine) — engine
  modification overview.
- [bspguy: Porting Sven Co-op maps to Half-Life](https://github.com/wootguy/bspguy/wiki/Porting-Sven-Co%E2%80%90op-Maps-to-Half%E2%80%90Life)
  — practical caveats on Sven limits and porting back to GoldSrc.
- [Setting up the Sven Co-op SDK](https://wiki.svencoop.com/Mapping/Setting_up_the_SDK)
  — official wiki guide to Svencraft and the SDK compile tools (installed from
  Steam's Tools category).
- [wootguy/resguy](https://github.com/wootguy/resguy) — `.res` resource
  generator and map packer for Sven Co-op maps with custom assets.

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
- [SteamDB: Half-Life 2 launch configuration](https://steamdb.info/app/220/config/)
  - identifies `hl2.exe` and the `-game hl2` launch argument.
- [Source SDK 2013 VBSP `map.cpp`](https://github.com/ValveSoftware/source-sdk-2013/blob/master/src/utils/vbsp/map.cpp)
  - `LoadMapFile` registers root handlers only for `world` and `entity`, and
  applies cordons only through the `.vmm` manifest; side parser keys.

## Synergy

- [Synergy on Steam](https://store.steampowered.com/app/17520/Synergy/) - app
  17520; requires Half-Life 2 ownership, mounts HL2 content, includes level
  editor/Source SDK.
- [Synergy Steam news hub](https://steamcommunity.com/app/17520/allnews/) -
  player-cap updates (32 players in 2024, 64 in the December 2026 update).
- [Steam discussion: Synergy player limit](https://steamcommunity.com/app/17520/discussions/0/4637114422843837365/)
  - community confirmation of the 32-player cap and warnings that uncapping
  servers can exhaust edicts.
- Local install inspected 2026-12-30:
  `C:\Program Files (x86)\Steam\steamapps\common\Synergy` -
  `synergy/gameinfo.txt` (`SteamAppId 17520`, `|hl2_root|` mounts),
  `synergy/steam.inf` (`ServerVersion=4300`, `PatchVersion=1.0.0.0`),
  `bin/GameConfig.txt` (`MapFormat "4"`, default `info_player_coop`), shipped
  compilers, and 21 `synergy/maps/*.bsp` all VBSP v20.

## Left 4 Dead 2

- [VDC: Left 4 Dead engine branch](https://developer.valvesoftware.com/wiki/Left_4_Dead_Engine_Branch)
  - L4D2 runs on an updated Left 4 Dead branch with BSP version 21.
- [VDC: Source BSP File Format/Game-Specific](https://developer.valvesoftware.com/wiki/Source_BSP_File_Format/Game-Specific#Left_4_Dead_2_.2F_Contagion)
  - L4D2 lump changes and static prop version.
- [bsp_tool L4D2 branch](https://github.com/snake-biscuits/bsp_tool/blob/master/bsp_tool/branches/valve/left4dead2.py)
  - L4D2 lump list, version-first `LumpHeader`, `StaticPropv9`; see also
  [left4dead.py](https://github.com/snake-biscuits/bsp_tool/blob/master/bsp_tool/branches/valve/left4dead.py),
  [orange_box.py](https://github.com/snake-biscuits/bsp_tool/blob/master/bsp_tool/branches/valve/orange_box.py),
  and [source.py](https://github.com/snake-biscuits/bsp_tool/blob/master/bsp_tool/branches/valve/source.py)
  for shared leaf/brush-side structures and source limit constants.
- [orinuse/BSPStructsL4D2-HexEditNeo](https://github.com/orinuse/BSPStructsL4D2-HexEditNeo)
  - L4D2 v21 header/lump structures (`version` before `fileofs`).
- [Void0312Aurora/l4d2-entity-4096](https://github.com/Void0312Aurora/l4d2-entity-4096)
  - unofficial build-pinned 2,048-to-4,096 networked entity patch; documents
  vanilla network range 0..2047, internal 4,096-slot table, and 8,192-slot mod.
- [trufo2 L4D2 wiki mirror: info_survivor_position](https://www.trufo2.com/_b_hamr/DeValve_wiki_L4D2/wiki/Info_survivor_position.html)
  - survivor position entity semantics (intro/finale/forced placement, not
  normal spawn).
- [trufo2 L4D2 wiki mirror: Checkpoint Rooms](https://www.trufo2.com/_b_hamr/DeValve_wiki_L4D2/wiki/L4D_Level_Design/Checkpoint_Rooms.html)
  - practical L4D2 mapping workflow, including `info_survivor_position`.

## Compilers, editors, and tools

- [Hammer++ tools list](https://github.com/ficool2/HammerPlusPlus-Website/blob/main/tools.html)
  — compiler builds and limit-raising tools for Source 1.
- [ericw-tools `qbsp/map.cc`](https://github.com/ericwa/ericw-tools/blob/master/qbsp/map.cc)
  — reference MAP brush and plane winding parsing from a Quake-lineage compiler;
  `ParseValve220TX` reads `[axis shift] [axis shift] rotation scaleX scaleY` and
  only interprets trailing tokens as Quake2 surface/contents flags or `//TX`.
- [wootguy/bspguy](https://github.com/wootguy/bspguy) — edit and inspect GoldSrc
  BSP maps directly without decompiling; also used for Sven Co-op map porting.
- [J.A.C.K.](https://store.steampowered.com/app/496450/JACK/)
  ([free 1.1.3773 Windows build](https://www.moddb.com/games/half-life/downloads/jack-113773-windows))
  — widely used GoldSrc map editor for opening and hand-editing generated maps.
- [TrenchBroom](https://github.com/TrenchBroom/TrenchBroom) — cross-platform
  level editor; see
  [TWHL: Setting up TrenchBroom for GoldSource games](https://twhl.info/wiki/page/Tutorial%3A_Setting_up_TrenchBroom_for_GoldSource_games).
- [SDHLT](https://github.com/seedee/SDHLT) — actively maintained Half-Life 1 map
  compiler fork (VHLT/ZHLT v34 lineage). Release v1.3.1 Win64 (`sdHLCSG/BSP/VIS/RAD`)
  is the project's `hl1` toolchain; stage `tools/sdhlt.wad` next to the executables.
- [Sven Co-op compiler command reference](https://wiki.svencoop.com/Mapping/VHLT_command_reference) — compiler options; verify against the tool version shipped with the SDK.
- [PrimeXT](https://github.com/SNMetamorph/PrimeXT) — modernized Xash3D FWGS mod toolkit (engine/entity extensions), **not** a BSP compiler; not used in the toolchain.
- [ohlt](https://github.com/oskarlh/ohlt) — fork of SDHLT/VHLT adding macOS and `-fallback-encoding`; same CSG/BSP/VIS/RAD CLI, alternative on non-Windows hosts.
- [VHLT](https://github.com/FreeSlave/vhlt) — Vluzacn's ZHLT sources with a POSIX thread-count fix; build with `make`; reference for flag/limit behaviour rather than a binary toolchain.
- [VHLT-V34](https://github.com/twhl-community/VHLT-V34) — TWHL community VHLT v3.4 sources and tools; reference for ZHLT-family behaviour. Its [`hlcsg/map.cpp`](https://github.com/twhl-community/VHLT-V34/blob/master/src/zhlt-vluzacn/hlcsg/map.cpp) is the authoritative parser for the Valve 220 face grammar, `mapversion`, and key-before-brush ordering.
- [TWHL VERC MAP specification](https://twhl.info/wiki/page/VERC%3A_MAP_File_Format_Specification), [ZHLT common mapping problems](https://thederevtso.github.io/zhlt.info.mirror-unofficial/common-mapping-problems.html), and [ZHLT command reference](https://thederevtso.github.io/zhlt.info.mirror-unofficial/command-reference.html) — convex/no-coplanar brush rules, no mixed water/solid contents, `MAXPOINTS` cap, `-subdivide 240`, `-fast` VIS is draft-only, `-chart` prints limits; all reflected in exporter validation and docs.

- [Half-Life Unified SDK Map Decompiler](https://github.com/twhl-community/HalfLife.UnifiedSdk.MapDecompiler)
  — cross-platform BSP-to-`.map` decompiler, useful for checking generated
  geometry against compiled maps.
- [ZeqMacaw/Crowbar](https://github.com/ZeqMacaw/Crowbar) — GoldSource and
  Source model compile/decompile tool.
- [pwitvoet/wadmaker](https://github.com/pwitvoet/wadmaker) — command-line
  WadMaker, SpriteMaker, and ModelTextureMaker for building and extracting
  Half-Life textures and sprites.
- [khanghugo/gchimp](https://github.com/khanghugo/gchimp) — collection of GoldSrc
  mapping tools in one application, including the Waddy WAD/SPR editor.
- [yuraj11/HL-Texture-Tools](https://github.com/yuraj11/HL-Texture-Tools) —
  create, view, and export Half-Life WAD and SPR files.
- [TWHL](https://twhl.info/) — Half-Life and Source mapping community with
  tutorials and classic tool references.
- [Kreedz: Mapping Tools in 2025](https://kreedz.com/forum/threads/400016) —
  community list of current GoldSrc mapping tools.
- [VDC Category:Third Party Tools](https://developer.valvesoftware.com/wiki/Category:Third_Party_Tools)
  — directory of community tools catalogued on VDC.

- [Arnis](https://github.com/louis-e/arnis) — reference desktop app for map selection and in-app OSM/Overture acquisition.
- [Overpass API](https://wiki.openstreetmap.org/wiki/Overpass_API) — OpenStreetMap query endpoint used by **Get Map Data**.
- [Nominatim usage policy](https://operations.osmfoundation.org/policies/nominatim/) — place-search endpoint policy.
- [Overture Buildings schema](https://docs.overturemaps.org/schema/reference/buildings/building/) and [PMTiles v3 spec](https://github.com/protomaps/PMTiles/blob/main/spec/v3/spec.md) — Overture building attributes and vector tile archive format.
