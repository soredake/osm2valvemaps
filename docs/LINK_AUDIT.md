# Link audit: coverage, provenance, and integration

**Status: reachability checked for all 227 URLs; primary format/compiler/limit sources content-reviewed and integrated as listed below. 10 blocked URLs were not reviewed.**

Sources: `docs/LINKS.md` and `C:\Users\ruruo\Мій диск\osm2valvemaps.txt`. This combined audit contains 227 normalized URLs: 217 endpoints responded and 10 failed or blocked. Reachability alone does not validate content or technical claims. The per-URL table at the end retains every URL and its live HTTP result; the source review ledger below records the sources whose content changed code or docs.

## Automated reachability snapshot (2026-12-24)

| Category | URLs | Responded | Failed/blocked |
| --- | ---: | ---: | ---: |
| MAP/compiler | 59 | 59 | 0 |
| Engine/tools | 89 | 87 | 2 |
| BSP/WAD | 22 | 22 | 0 |
| Other | 33 | 26 | 7 |
| OSM | 22 | 22 | 0 |
| Non-source/search | 2 | 2 | 0 |
| **Total** | **227** | **217** | **10** |

Blocked/failed sources: 403 from `cs-mapping.com.ua`, Fandom, SourceForge, SteamDB (four app pages), and ModDB (two pages); 502 from ValveSoftware/source-sdk-2013 commit `44f8f18c`. These outcomes mean automated request failure, not proof that the pages are dead or their claims false. The report script retains the per-URL response details.

## Category-level disposition

This is a scope map, not a claim that every URL in the category was opened. Inventory and reachability are not source-by-source content verification.

| Category | What belongs here | Primary-source policy | Integration owner |
| --- | --- | --- | --- |
| OSM primitives/XML | OSM XML/DTD, nodes, ways, relations, multipolygons, extracts | Prefer OSM Foundation/API and OSM Wiki format/primitive docs | `docs/OSM_XML.md`, `OsmReader.cs`, parser tests |
| OSM acquisition | Export tab, API policy, Overpass, Geofabrik/France, Osmium | Provider docs own their current usage rules; measure local workflow separately | `docs/OSM_EXPORT.md`, fetch scripts |
| MAP/VMF | MAP grammar, VMF, brush planes, Sledge, compiler parsers | Prefer editor/compiler source and format docs | format docs, `MapWriter.cs`, exporters/validators |
| BSP/WAD | BSP versions/lumps, WAD3 miptextures and palettes | Prefer Valve/HLSDK/compiler source and documented binary formats | format docs and binary readers/writers |
| Engine limits | GoldSrc, Sven Co-op, Xash3D FWGS, Source limits | Pin numbers to exact engine/tool branch and source/header baseline | `docs/ENGINE_LIMITS.md`, budget code/tests |
| Compilers/editors | SDHLT, VHLT, ohlt, PrimeXT, VHLT-V34, JACK, TrenchBroom | Upstream repo/release owns its flags, binaries and supported formats | compiler/toolchain docs and integration tests |
| Community/search | TWHL, forums, wiki categories, search results | Discovery/corroboration only unless linked to reproducible primary evidence | `docs/LINKS.md` |

## Requested compiler repositories

All five repositories were cloned to a temporary folder and their README/source trees inspected on 2026-12-24.

| Project | Upstream | Finding and disposition |
| --- | --- | --- |
| PrimeXT | <https://github.com/SNMetamorph/PrimeXT> | Xash3D FWGS mod toolkit / engine extension, **not** a GoldSrc BSP compiler. Not used as a toolchain; noted as Xash3D-target reference only. |
| SDHLT | <https://github.com/seedee/SDHLT> | Maintained fork of VHLT/ZHLT v34 with CSG/BSP/VIS/RAD (`sdHL*`). v1.3.1 Win64 binaries downloaded, staged `sdhlt.wad` supplied, and used for the `hl1` profile compile (`manhattan.osm` produced a valid BSP30). |
| ohlt | <https://github.com/oskarlh/ohlt> | Fork of SDHLT/VHLT adding macOS and `-fallback-encoding`; same four-stage CLI. Not required on Windows; tracked as compatible alternative. |
| VHLT | <https://github.com/FreeSlave/vhlt> | Vluzacn's ZHLT sources with POSIX thread-count fix; build requires `make`, no Windows binaries. Reference for flag/limit semantics, not the configured toolchain. |
| VHLT-V34 | <https://github.com/twhl-community/VHLT-V34> | TWHL community VHLT v3.4 tree (sources + tools). Reference for ZHLT-family behavior; SDHLT chosen as the maintained binary distribution. |

Sven Co-op SDK `SC-CSG/BSP/VIS/RAD` (AVX2) is the configured `sven` toolchain; SDHLT Win64 is the `hl1` toolchain. GoldSrc has no PrimeXT compile pipeline.

## Source review ledger (2026-12-24)

| Source | Claim checked | Result / integration |
| --- | --- | --- |
| [TWHL VERC MAP specification](https://twhl.info/wiki/page/VERC%3A_MAP_File_Format_Specification) | Plane = 3 non-collinear clockwise points; brush must be convex; coplanar faces invalid | `MapExporter.PreparePrismParts` simplifies collinear/shallow vertices, partitions convexly, drops degenerate parts; covered by exporter tests and `FormatRegressionTests`. |
| [ZHLT common mapping problems](https://thederevtso.github.io/zhlt.info.mirror-unofficial/common-mapping-problems.html) | A brush cannot mix solid and water contents | Water prisms write the water material on **all** faces; `CompilationService` validates texture/water, default water `!WATER1` + `liquids.wad` auto-detect; `Water_Brush_Uses_Water_Texture_On_Every_Face` test. |
| [Valve halflife `qbsp2/bsp5.h`](https://github.com/ValveSoftware/halflife/blob/master/utils/qbsp2/bsp5.h) | Base-face point ceiling `MAXPOINTS = 28` | `MapExporter.MaximumConvexCorners = 12`: large convex caps (e.g. round buildings) are fanned into triangles before export, fixing hlbsp `ReadSurfs ... > MAXPOINTS`; `Large_Convex_Footprint_Is_Split_Below_Compiler_Face_Corner_Limit` test. |
| [Valve halflife `utils/common/bspfile.h`](https://github.com/ValveSoftware/halflife/blob/master/utils/common/bspfile.h) | Stock GoldSrc limits (clipnodes 32767, faces 65535, planes 32767, leaves 8192, texinfo 8192) | `BspFile.cs` layout/sizes match the header; `bspinfo` prints limits and percentages; `docs/ENGINE_LIMITS.md`/`docs/FORMATS_BSP.md` keep the modern compiler-chart baseline (leaves 32760 etc.) and note the stock baseline. |
| [TWHL WAD3 specification](https://twhl.info/wiki/page/Specification%3A_WAD3) | Header 12 bytes, 32-byte directory, 40-byte miptex, 2-byte palette count + 256 RGB palette; entry types 0x40 spraydecal, 0x42 qpic, 0x43 miptex, 0x46 font | `FORMATS_WAD.md` corrected: type 0x43 is the normal miptex type (not special-only), palette-count field documented; `CompilationService` accepts miptex 0x43 (WAD3) / 0x44 (WAD2); `BspFile.ReadTextures` advances over mip data + palette. |
| [ZHLT command reference](https://thederevtso.github.io/zhlt.info.mirror-unofficial/command-reference.html) | `-subdivide` default 240; `-maxnodesize`; `-chart`; `-fast` VIS is draft only; `-texdata` KB, `-lightdata` MB | `docs/FORMATS_MAP.md` documents draft vs final compile and `--fast-vis/--fast-rad` scope; CLI keeps default subdivide; no unverified flags added. |
| [OSM API v0.6 bbox](https://wiki.openstreetmap.org/wiki/API_v0.6) | bbox order is `left,bottom,right,top` = minLon,minLat,maxLon,maxLat; 0.25 sq° / 50,000-node ceilings | Used for six real-world API extracts (Berlin, Moscow, Tokyo, Venice, Reykjavik, Manhattan); CLI `--bounds` remains minLat,minLon,maxLat,maxLon and is documented separately. |
| [disenchant bspinfo](https://disenchant.net/files/utils/docs-release/bspinfo.txt), [bspguy](https://github.com/wootguy/bspguy), [gchimp](https://github.com/khanghugo/gchimp) | Prior art for BSP inspection | Own dependency-free reader/CLI implemented (`src/Osm2ValveMaps.Core/Bsp/BspFile.cs`, `src/Osm2ValveMaps.BspInfo`); units tested. |
| [wadmaker](https://github.com/pwitvoet/wadmaker), [HL-Texture-Tools](https://github.com/yuraj11/HL-Texture-Tools) | WAD/miptex tooling prior art | WAD read/validation implemented in Core; no external runtime dependency. |
| [Sledge.Formats](https://github.com/LogicAndTrick/sledge-formats) | Independent MAP/VMF parser | Already used as second-reader validation in tests. |
| OSM wiki: Elements, Node, Way, Relation, multipolygon, DTD, Overpass, Geofabrik, Osmium, Export | Primitive/XML/relation/export semantics | Reflected in `docs/FORMATS_OSM.md`, `docs/OSM_XML.md`, `docs/OSM_EXPORT.md` and parser tests. |
| GoldSrc dimensions/limits/entity/budget pages (VDC Dimensions, GoldSrc_Dimensions, Entity_limit, Hammer_units, Sven Co-op SDK/FGD, VMF, Brush, etc.) | Real-world scale (1 unit ≈ 1 inch, 16 units ≈ 0.4 m footprint step, player hull 32×32×72), entity classes, budget baselines | Reflected in `RealisticDimensions`, `MapOptions.UnitsPerMeter`, tile budgets and `bspinfo` checks; details in `docs/ENGINE_LIMITS.md`. |
| Engine/tool and community pages (Xash3D FWGS bspfile, J.A.C.K., TrenchBroom, TWHL wiki, VDC categories, Source SDK pages) | Alternative engines/editors/format notes | Secondary/reference; Source BSP v19/20 explicitly rejected by `BspFile` with a clear message. |

Blocked in this run (HTTP 403/502, content not reviewed): `cs-mapping.com.ua`, Fandom, SourceForge, SteamDB app pages, two ModDB pages, and one ValveSoftware/source-sdk-2013 commit. They are kept in the per-URL table as blocked, not treated as verified sources.

## Existing integration evidence (not exhaustive source review)

| Area | Existing project evidence | Remaining verification |
| --- | --- | --- |
| OSM XML primitives, references, relations, multipolygons | `docs/OSM_XML.md`, parser implementation/tests | Verify each source section/version and map claims to tests before calling source coverage exhaustive. |
| OSM acquisition/API workflow | `docs/OSM_EXPORT.md` | Keep API ceilings/provider policy tied to current first-party documentation; distinguish service limits from tool defaults. |
| Engine/compiler budgets | `docs/ENGINE_LIMITS.md` and associated tests | Confirm every numeric value against the exact stock/modified engine and compiler baseline. |
| MAP/VMF and BSP/WAD distinctions | `docs/FORMATS_MAP.md`, `docs/FORMATS_BSP.md`, `docs/FORMATS_WAD.md`, `docs/FORMATS_OSM.md` | These scoped descriptions do not prove complete format implementation or conformance. |

## Rules for closing this audit

A source is complete only when its row records exact URL, access date, owner/provenance, relevant section or code symbol, claim actually verified, version/branch scope or conflicts, and resulting code/docs/tests change (or explicit reason no change is needed). Failed automated requests must be labeled blocked/unreachable, not reviewed. Track verified, blocked, irrelevant, and pending sources separately.

`scripts/audit-links.ps1` generates the live per-URL reachability table below. `docs/LINKS.md` is the navigational bibliography; this file is the audit ledger, not a blanket completion claim.

---
| Category | URL | Source file | Result | HTTP | Final URL / error |
| --- | --- | --- | --- | ---: | --- |
| BSP/WAD | [https://developer.valvesoftware.com/wiki/BSP_(GoldSrc)](https://developer.valvesoftware.com/wiki/BSP_(GoldSrc)) | LINKS.md | OK | 200 |  |
| BSP/WAD | [https://developer.valvesoftware.com/wiki/BSP_(Source)](https://developer.valvesoftware.com/wiki/BSP_(Source)) | LINKS.md | OK | 200 |  |
| BSP/WAD | [https://developer.valvesoftware.com/wiki/BSP30](https://developer.valvesoftware.com/wiki/BSP30) | LINKS.md | OK | 200 |  |
| BSP/WAD | [https://developer.valvesoftware.com/wiki/Category:GoldSrc_Textures](https://developer.valvesoftware.com/wiki/Category:GoldSrc_Textures) | osm2valvemaps.txt | OK | 200 |  |
| BSP/WAD | [https://developer.valvesoftware.com/wiki/Source_BSP_File_Format](https://developer.valvesoftware.com/wiki/Source_BSP_File_Format) | LINKS.md | OK | 200 |  |
| BSP/WAD | [https://developer.valvesoftware.com/wiki/WAD](https://developer.valvesoftware.com/wiki/WAD) | osm2valvemaps.txt | OK | 200 |  |
| BSP/WAD | [https://disenchant.net/files/utils/docs-release/bspinfo.txt](https://disenchant.net/files/utils/docs-release/bspinfo.txt) | osm2valvemaps.txt | OK | 200 |  |
| BSP/WAD | [https://disenchant.net/files/utils/docs-release/bsputil.txt](https://disenchant.net/files/utils/docs-release/bsputil.txt) | osm2valvemaps.txt | OK | 200 |  |
| BSP/WAD | [https://github.com/FWGS/xash3d-fwgs/blob/master/common/bspfile.h](https://github.com/FWGS/xash3d-fwgs/blob/master/common/bspfile.h) | LINKS.md | OK | 200 |  |
| BSP/WAD | [https://github.com/khanghugo/gchimp](https://github.com/khanghugo/gchimp) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| BSP/WAD | [https://github.com/pwitvoet/wadmaker](https://github.com/pwitvoet/wadmaker) | LINKS.md | OK | 200 |  |
| BSP/WAD | [https://github.com/ValveSoftware/halflife/blob/master/utils/common/bspfile.h](https://github.com/ValveSoftware/halflife/blob/master/utils/common/bspfile.h) | LINKS.md | OK | 200 |  |
| BSP/WAD | [https://github.com/ValveSoftware/halflife/blob/master/utils/common/bsplib.h](https://github.com/ValveSoftware/halflife/blob/master/utils/common/bsplib.h) | LINKS.md | OK | 200 |  |
| BSP/WAD | [https://github.com/ValveSoftware/source-sdk-2013/blob/master/src/public/bspfile.h](https://github.com/ValveSoftware/source-sdk-2013/blob/master/src/public/bspfile.h) | LINKS.md | OK | 200 |  |
| BSP/WAD | [https://github.com/wootguy/bspguy](https://github.com/wootguy/bspguy) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| BSP/WAD | [https://github.com/wootguy/resguy](https://github.com/wootguy/resguy) | LINKS.md | OK | 200 |  |
| BSP/WAD | [https://github.com/yuraj11/HL-Texture-Tools](https://github.com/yuraj11/HL-Texture-Tools) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| BSP/WAD | [https://nemstools.github.io/pages/BSP_Viewer-Download.html](https://nemstools.github.io/pages/BSP_Viewer-Download.html) | osm2valvemaps.txt | OK | 200 |  |
| BSP/WAD | [https://twhl.info/wiki/page/BSP](https://twhl.info/wiki/page/BSP) | LINKS.md | OK | 200 |  |
| BSP/WAD | [https://twhl.info/wiki/page/Specification%3A_WAD3](https://twhl.info/wiki/page/Specification%3A_WAD3) | LINKS.md | OK | 200 |  |
| BSP/WAD | [https://twhl.info/wiki/page/WAD](https://twhl.info/wiki/page/WAD) | LINKS.md | OK | 200 |  |
| BSP/WAD | [https://www.google.com/search?client=firefox-b-d&q=.bsp+viewer](https://www.google.com/search?client=firefox-b-d&q=.bsp+viewer) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Brush](https://developer.valvesoftware.com/wiki/Brush) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Category:FAQ_(Half-Life_SDK)](https://developer.valvesoftware.com/wiki/Category:FAQ_(Half-Life_SDK)) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Category:GoldSrc_Glossary](https://developer.valvesoftware.com/wiki/Category:GoldSrc_Glossary) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Category:GoldSrc_Level_Design](https://developer.valvesoftware.com/wiki/Category:GoldSrc_Level_Design) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Category:GoldSrc_Modding](https://developer.valvesoftware.com/wiki/Category:GoldSrc_Modding) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Category:GoldSrc_Modeling](https://developer.valvesoftware.com/wiki/Category:GoldSrc_Modeling) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Category:GoldSrc_Programming](https://developer.valvesoftware.com/wiki/Category:GoldSrc_Programming) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Category:GoldSrc_Sound_System](https://developer.valvesoftware.com/wiki/Category:GoldSrc_Sound_System) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Category:GoldSrc_Sprites](https://developer.valvesoftware.com/wiki/Category:GoldSrc_Sprites) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Category:GoldSrc_Technical](https://developer.valvesoftware.com/wiki/Category:GoldSrc_Technical) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Category:Official_GoldSrc_Tools](https://developer.valvesoftware.com/wiki/Category:Official_GoldSrc_Tools) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Category:Third_Party_Tools](https://developer.valvesoftware.com/wiki/Category:Third_Party_Tools) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Category:Third_Party_Tools_(GoldSrc)](https://developer.valvesoftware.com/wiki/Category:Third_Party_Tools_(GoldSrc)) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Category:Tutorials_(GoldSrc)](https://developer.valvesoftware.com/wiki/Category:Tutorials_(GoldSrc)) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Command_Line_Options](https://developer.valvesoftware.com/wiki/Command_Line_Options) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Counter-Strike.fgd](https://developer.valvesoftware.com/wiki/Counter-Strike.fgd) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Dimensions](https://developer.valvesoftware.com/wiki/Dimensions) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Dimensions_(Half-Life_2_and_Counter-Strike:_Source)](https://developer.valvesoftware.com/wiki/Dimensions_(Half-Life_2_and_Counter-Strike:_Source)) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/displacements](https://developer.valvesoftware.com/wiki/displacements) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Edict](https://developer.valvesoftware.com/wiki/Edict) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Entity](https://developer.valvesoftware.com/wiki/Entity) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Entity_limit](https://developer.valvesoftware.com/wiki/Entity_limit) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Get_a_Life.fgd](https://developer.valvesoftware.com/wiki/Get_a_Life.fgd) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/GoldSrc](https://developer.valvesoftware.com/wiki/GoldSrc) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/GoldSrc_(25th_anniversary)](https://developer.valvesoftware.com/wiki/GoldSrc_(25th_anniversary)) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/GoldSrc_Dimensions](https://developer.valvesoftware.com/wiki/GoldSrc_Dimensions) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Half-Life_SDK](https://developer.valvesoftware.com/wiki/Half-Life_SDK) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Half-Life_SDK/Installing_and_Launching_Tools](https://developer.valvesoftware.com/wiki/Half-Life_SDK/Installing_and_Launching_Tools) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Hammer_units](https://developer.valvesoftware.com/wiki/Hammer_units) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Liblist.gam](https://developer.valvesoftware.com/wiki/Liblist.gam) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Liblist.gam/Counter-Strike_1.6](https://developer.valvesoftware.com/wiki/Liblist.gam/Counter-Strike_1.6) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Sven_Co-op_SDK](https://developer.valvesoftware.com/wiki/Sven_Co-op_SDK) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Sven_Co-op.fgd](https://developer.valvesoftware.com/wiki/Sven_Co-op.fgd) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Svengine](https://developer.valvesoftware.com/wiki/Svengine) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Template:Engine_Limits](https://developer.valvesoftware.com/wiki/Template:Engine_Limits) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://developer.valvesoftware.com/wiki/Xash3D](https://developer.valvesoftware.com/wiki/Xash3D) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://github.com/FWGS/xash3d-fwgs](https://github.com/FWGS/xash3d-fwgs) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://github.com/FWGS/xash3d-fwgs/blob/master/Documentation/gameinfo.md](https://github.com/FWGS/xash3d-fwgs/blob/master/Documentation/gameinfo.md) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://github.com/FWGS/xash3d-fwgs/blob/master/engine/common/net_buffer.c](https://github.com/FWGS/xash3d-fwgs/blob/master/engine/common/net_buffer.c) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://github.com/FWGS/xash3d-sdk](https://github.com/FWGS/xash3d-sdk) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://github.com/FWGS/Xash3DArchive/blob/master/change.log](https://github.com/FWGS/Xash3DArchive/blob/master/change.log) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://github.com/FWGS/XashXT](https://github.com/FWGS/XashXT) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://github.com/FWGS/XashXT/tree/master/utils](https://github.com/FWGS/XashXT/tree/master/utils) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://github.com/LentoMan/svencoop-lentoman](https://github.com/LentoMan/svencoop-lentoman) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://github.com/Mikk155/Sven-Co-op](https://github.com/Mikk155/Sven-Co-op) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://github.com/rehlds/ReAPI/blob/master/reapi/include/cssdk/common/const.h](https://github.com/rehlds/ReAPI/blob/master/reapi/include/cssdk/common/const.h) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://github.com/rehlds/ReGameDLL_CS/pull/953](https://github.com/rehlds/ReGameDLL_CS/pull/953) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://github.com/ScriptedSnark/svencoop_sdk](https://github.com/ScriptedSnark/svencoop_sdk) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://github.com/TrenchBroom/TrenchBroom](https://github.com/TrenchBroom/TrenchBroom) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://github.com/twhl-community/halflife-unified-sdk](https://github.com/twhl-community/halflife-unified-sdk) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://github.com/twhl-community/halflife-updated/issues/182](https://github.com/twhl-community/halflife-updated/issues/182) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://github.com/ValveSoftware/halflife](https://github.com/ValveSoftware/halflife) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://github.com/ValveSoftware/halflife/issues/1777](https://github.com/ValveSoftware/halflife/issues/1777) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://halflife.fandom.com/ru/wiki/%D0%9A%D0%BE%D0%BD%D1%81%D0%BE%D0%BB%D1%8C%D0%BD%D1%8B%D0%B5_%D0%BA%D0%BE%D0%BC%D0%B0%D0%BD%D0%B4%D1%8B](https://halflife.fandom.com/ru/wiki/%D0%9A%D0%BE%D0%BD%D1%81%D0%BE%D0%BB%D1%8C%D0%BD%D1%8B%D0%B5_%D0%BA%D0%BE%D0%BC%D0%B0%D0%BD%D0%B4%D1%8B) | LINKS.md, osm2valvemaps.txt | FAIL | 403 | Response status code does not indicate success: 403 (Forbidden). |
| Engine/tools | [https://snmetamorph.github.io/posts/tags/xash-3-d](https://snmetamorph.github.io/posts/tags/xash-3-d) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://store.steampowered.com/app/496450/JACK/](https://store.steampowered.com/app/496450/JACK/) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://svencoop.com/manual/changelog.html](https://svencoop.com/manual/changelog.html) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://the303.org/](https://the303.org/) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://the303.org/mods/index.html](https://the303.org/mods/index.html) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://the303.org/tutorials/index.html](https://the303.org/tutorials/index.html) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://twhl.info/](https://twhl.info/) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://twhl.info/thread/view/21090](https://twhl.info/thread/view/21090) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://twhl.info/wiki/page/brush_entity](https://twhl.info/wiki/page/brush_entity) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://twhl.info/wiki/page/delta.lst](https://twhl.info/wiki/page/delta.lst) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://twhl.info/wiki/page/File_Types_and_Formats](https://twhl.info/wiki/page/File_Types_and_Formats) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://twhl.info/wiki/page/func_detail](https://twhl.info/wiki/page/func_detail) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://twhl.info/wiki/page/func_wall](https://twhl.info/wiki/page/func_wall) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://twhl.info/wiki/page/GoldSource_Error%3A_Brush_Outside_World](https://twhl.info/wiki/page/GoldSource_Error%3A_Brush_Outside_World) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://twhl.info/wiki/page/HULL](https://twhl.info/wiki/page/HULL) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://twhl.info/wiki/page/leaf](https://twhl.info/wiki/page/leaf) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://twhl.info/wiki/page/plane](https://twhl.info/wiki/page/plane) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://twhl.info/wiki/page/Ripent](https://twhl.info/wiki/page/Ripent) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://twhl.info/wiki/page/Tools_and_Resources](https://twhl.info/wiki/page/Tools_and_Resources) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://twhl.info/wiki/page/Tutorial:_Going_beyond_8192_units:_Part_1](https://twhl.info/wiki/page/Tutorial:_Going_beyond_8192_units:_Part_1) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://twhl.info/wiki/page/Tutorial:_Going_beyond_8192_units:_Part_2](https://twhl.info/wiki/page/Tutorial:_Going_beyond_8192_units:_Part_2) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://twhl.info/wiki/page/Tutorial%3A_Setting_up_TrenchBroom_for_GoldSource_games](https://twhl.info/wiki/page/Tutorial%3A_Setting_up_TrenchBroom_for_GoldSource_games) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://twhl.info/wiki/page/worldspawn](https://twhl.info/wiki/page/worldspawn) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://wiki.svencoop.com/Change_log/5.0](https://wiki.svencoop.com/Change_log/5.0) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://wiki.svencoop.com/Change_log/5.03](https://wiki.svencoop.com/Change_log/5.03) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://wiki.svencoop.com/Change_log/5.18](https://wiki.svencoop.com/Change_log/5.18) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://wiki.svencoop.com/Command_Line_Options](https://wiki.svencoop.com/Command_Line_Options) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://wiki.svencoop.com/Main_Page](https://wiki.svencoop.com/Main_Page) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://www.google.com/search?client=firefox-b-d&q=Zoner%27s+Half-Life+Compilation+Tools+source+code](https://www.google.com/search?client=firefox-b-d&q=Zoner%27s+Half-Life+Compilation+Tools+source+code) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://www.half-life.com/en/halflife/25th](https://www.half-life.com/en/halflife/25th) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://www.moddb.com/games/half-life/downloads/jack-113773-windows](https://www.moddb.com/games/half-life/downloads/jack-113773-windows) | LINKS.md | FAIL | 403 | Response status code does not indicate success: 403 (Forbidden). |
| Engine/tools | [https://xash.su/#services](https://xash.su/#services) | osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://xash3d.org/](https://xash3d.org/) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| Engine/tools | [https://xash3d.ru/doku.php?id=xash3d:en:other_limits](https://xash3d.ru/doku.php?id=xash3d:en:other_limits) | LINKS.md | OK | 200 |  |
| Engine/tools | [https://xash3d.ru/doku.php?id=xash3d:en:primary_limits](https://xash3d.ru/doku.php?id=xash3d:en:primary_limits) | LINKS.md | OK | 200 |  |
| MAP/compiler | [https://cs-mapper2.narod.ru/tutorials/index.shtml.htm](https://cs-mapper2.narod.ru/tutorials/index.shtml.htm) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://cs-mapping.com.ua/](https://cs-mapping.com.ua/) | osm2valvemaps.txt | FAIL | 403 | Response status code does not indicate success: 403 (Forbidden). |
| MAP/compiler | [https://developer.valvesoftware.com/wiki/MAP_(file_format)](https://developer.valvesoftware.com/wiki/MAP_(file_format)) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://developer.valvesoftware.com/wiki/MAX_MAP_BRUSHSIDES](https://developer.valvesoftware.com/wiki/MAX_MAP_BRUSHSIDES) | LINKS.md | OK | 200 |  |
| MAP/compiler | [https://developer.valvesoftware.com/wiki/Valve_Map_Format](https://developer.valvesoftware.com/wiki/Valve_Map_Format) | LINKS.md | OK | 200 |  |
| MAP/compiler | [https://developer.valvesoftware.com/wiki/VMF_(Valve_Map_Format)](https://developer.valvesoftware.com/wiki/VMF_(Valve_Map_Format)) | LINKS.md | OK | 200 |  |
| MAP/compiler | [https://disenchant.net/files/utils/docs-release/qbsp.txt](https://disenchant.net/files/utils/docs-release/qbsp.txt) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://disenchant.net/files/utils/docs-release/vis.txt](https://disenchant.net/files/utils/docs-release/vis.txt) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://github.com/ericwa/ericw-tools](https://github.com/ericwa/ericw-tools) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://github.com/ericwa/ericw-tools/blob/master/qbsp/map.cc](https://github.com/ericwa/ericw-tools/blob/master/qbsp/map.cc) | LINKS.md | OK | 200 |  |
| MAP/compiler | [https://github.com/fnky/svencoop-mapping](https://github.com/fnky/svencoop-mapping) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://github.com/FreeSlave/vhlt](https://github.com/FreeSlave/vhlt) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://github.com/FWGS/XashXT/tree/master/utils/hlcsg](https://github.com/FWGS/XashXT/tree/master/utils/hlcsg) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://github.com/G2Pavon/goldsrcmap](https://github.com/G2Pavon/goldsrcmap) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://github.com/kriswema/zhlt](https://github.com/kriswema/zhlt) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://github.com/lachbr/libpandabsp-compilers](https://github.com/lachbr/libpandabsp-compilers) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://github.com/LogicAndTrick/sledge-formats](https://github.com/LogicAndTrick/sledge-formats) | LINKS.md | OK | 200 |  |
| MAP/compiler | [https://github.com/oskarlh/ohlt](https://github.com/oskarlh/ohlt) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://github.com/seedee/SDHLT](https://github.com/seedee/SDHLT) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://github.com/seedee/SDHLT/releases/tag/v1.3.1?file=v1.3.1](https://github.com/seedee/SDHLT/releases/tag/v1.3.1?file=v1.3.1) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://github.com/SNMetamorph/PrimeXT](https://github.com/SNMetamorph/PrimeXT) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://github.com/TheDerevtso/zhlt.info.mirror-unofficial](https://github.com/TheDerevtso/zhlt.info.mirror-unofficial) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://github.com/twhl-community/HalfLife.UnifiedSdk.MapDecompiler](https://github.com/twhl-community/HalfLife.UnifiedSdk.MapDecompiler) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://github.com/twhl-community/VHLT-V34](https://github.com/twhl-community/VHLT-V34) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://github.com/wootguy/bspguy/wiki/Porting-Sven-Co%E2%80%90op-Maps-to-Half%E2%80%90Life](https://github.com/wootguy/bspguy/wiki/Porting-Sven-Co%E2%80%90op-Maps-to-Half%E2%80%90Life) | LINKS.md | OK | 200 |  |
| MAP/compiler | [https://snmetamorph.github.io/posts/compiling-hl1-maps/](https://snmetamorph.github.io/posts/compiling-hl1-maps/) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://the303.org/maps/index.html](https://the303.org/maps/index.html) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://thederevtso.github.io/zhlt.info.mirror-unofficial/](https://thederevtso.github.io/zhlt.info.mirror-unofficial/) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://thederevtso.github.io/zhlt.info.mirror-unofficial/command-reference.html](https://thederevtso.github.io/zhlt.info.mirror-unofficial/command-reference.html) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://thederevtso.github.io/zhlt.info.mirror-unofficial/common-mapping-problems.html](https://thederevtso.github.io/zhlt.info.mirror-unofficial/common-mapping-problems.html) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://thederevtso.github.io/zhlt.info.mirror-unofficial/credits.html](https://thederevtso.github.io/zhlt.info.mirror-unofficial/credits.html) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://thederevtso.github.io/zhlt.info.mirror-unofficial/entity-changes.html](https://thederevtso.github.io/zhlt.info.mirror-unofficial/entity-changes.html) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://thederevtso.github.io/zhlt.info.mirror-unofficial/other-software.html](https://thederevtso.github.io/zhlt.info.mirror-unofficial/other-software.html) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://thederevtso.github.io/zhlt.info.mirror-unofficial/settings-for-final-compiles.html](https://thederevtso.github.io/zhlt.info.mirror-unofficial/settings-for-final-compiles.html) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://thederevtso.github.io/zhlt.info.mirror-unofficial/special-textures.html](https://thederevtso.github.io/zhlt.info.mirror-unofficial/special-textures.html) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://thederevtso.github.io/zhlt.info.mirror-unofficial/using-wad.cfg.html](https://thederevtso.github.io/zhlt.info.mirror-unofficial/using-wad.cfg.html) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://thederevtso.github.io/zhlt.info.mirror-unofficial/version-history.html](https://thederevtso.github.io/zhlt.info.mirror-unofficial/version-history.html) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://thederevtso.github.io/zhlt.info.mirror-unofficial/what-the-compile-tools-do.html](https://thederevtso.github.io/zhlt.info.mirror-unofficial/what-the-compile-tools-do.html) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://twhl.info/wiki/page/CSG](https://twhl.info/wiki/page/CSG) | LINKS.md | OK | 200 |  |
| MAP/compiler | [https://twhl.info/wiki/page/RAD](https://twhl.info/wiki/page/RAD) | LINKS.md | OK | 200 |  |
| MAP/compiler | [https://twhl.info/wiki/page/Tutorial:_Tips_for_Beginner_Mappers](https://twhl.info/wiki/page/Tutorial:_Tips_for_Beginner_Mappers) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://twhl.info/wiki/page/Tutorial:_Total_Map_Optimisation_Part_3_(wpoly,_clipnodes,_engine_limits,_compile_parameters)](https://twhl.info/wiki/page/Tutorial:_Total_Map_Optimisation_Part_3_(wpoly,_clipnodes,_engine_limits,_compile_parameters)) | LINKS.md | OK | 200 |  |
| MAP/compiler | [https://twhl.info/wiki/page/Tutorial%3A_Compiler_charts_and_limits](https://twhl.info/wiki/page/Tutorial%3A_Compiler_charts_and_limits) | LINKS.md | OK | 200 |  |
| MAP/compiler | [https://twhl.info/wiki/page/VERC%3A_MAP_File_Format_Specification](https://twhl.info/wiki/page/VERC%3A_MAP_File_Format_Specification) | LINKS.md | OK | 200 |  |
| MAP/compiler | [https://twhl.info/wiki/page/VIS](https://twhl.info/wiki/page/VIS) | LINKS.md | OK | 200 |  |
| MAP/compiler | [https://twhl.info/wiki/page/visgroup](https://twhl.info/wiki/page/visgroup) | LINKS.md | OK | 200 |  |
| MAP/compiler | [https://twhl.info/wiki/page/ZHLT](https://twhl.info/wiki/page/ZHLT) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://valvearchive.com/Community/Tools/ZHLT/](https://valvearchive.com/Community/Tools/ZHLT/) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://web.archive.org/web/20240414141557/http://www.zhlt.info/common-mapping-problems.html](https://web.archive.org/web/20240414141557/http://www.zhlt.info/common-mapping-problems.html) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://wiki.sourceruns.org/Half-Life-Maps.html](https://wiki.sourceruns.org/Half-Life-Maps.html) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://wiki.svencoop.com/Mapping](https://wiki.svencoop.com/Mapping) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://wiki.svencoop.com/Mapping/Setting_up_the_SDK](https://wiki.svencoop.com/Mapping/Setting_up_the_SDK) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://wiki.svencoop.com/Mapping/Sven_Co-op_FGD](https://wiki.svencoop.com/Mapping/Sven_Co-op_FGD) | LINKS.md | OK | 200 |  |
| MAP/compiler | [https://wiki.svencoop.com/Mapping/VHLT_command_reference](https://wiki.svencoop.com/Mapping/VHLT_command_reference) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://www.google.com/search?client=firefox-b-d&q=hlcsg+arm64](https://www.google.com/search?client=firefox-b-d&q=hlcsg+arm64) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://www.google.com/search?client=firefox-b-d&q=sven+coop+sdk+mapping+tools+soruce+code](https://www.google.com/search?client=firefox-b-d&q=sven+coop+sdk+mapping+tools+soruce+code) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://www.google.com/search?q=zhlt.info+site](https://www.google.com/search?q=zhlt.info+site) | osm2valvemaps.txt | OK | 200 |  |
| MAP/compiler | [https://www.nuget.org/packages/Sledge.Formats.Map](https://www.nuget.org/packages/Sledge.Formats.Map) | LINKS.md | OK | 200 |  |
| MAP/compiler | [https://www.reddit.com/r/svencoop/comments/1vfy8u3/is_there_nowadays_any_practical_limit_to_a_map/](https://www.reddit.com/r/svencoop/comments/1vfy8u3/is_there_nowadays_any_practical_limit_to_a_map/) | osm2valvemaps.txt | OK | 200 |  |
| Non-source/search | [https://github.com/notifications?query=is%3Aunread](https://github.com/notifications?query=is%3Aunread) | osm2valvemaps.txt | OK | 200 |  |
| Non-source/search | [https://www.google.com/search?client=firefox-b-d&q=Valve220](https://www.google.com/search?client=firefox-b-d&q=Valve220) | osm2valvemaps.txt | OK | 200 |  |
| OSM | [https://download.geofabrik.de/](https://download.geofabrik.de/) | LINKS.md | OK | 200 |  |
| OSM | [https://download.openstreetmap.fr/extracts/](https://download.openstreetmap.fr/extracts/) | LINKS.md | OK | 200 |  |
| OSM | [https://learnosm.org/en/osm-data/getting-data](https://learnosm.org/en/osm-data/getting-data) | LINKS.md | OK | 200 |  |
| OSM | [https://osmcode.org/osmium-tool/](https://osmcode.org/osmium-tool/) | LINKS.md | OK | 200 |  |
| OSM | [https://wiki.openstreetmap.org/wiki/API_v0.6#Retrieving_map_data_by_bounding_box:_GET_.2Fapi.2F0.6.2Fmap](https://wiki.openstreetmap.org/wiki/API_v0.6#Retrieving_map_data_by_bounding_box:_GET_.2Fapi.2F0.6.2Fmap) | LINKS.md | OK | 200 |  |
| OSM | [https://wiki.openstreetmap.org/wiki/Elements](https://wiki.openstreetmap.org/wiki/Elements) | LINKS.md | OK | 200 |  |
| OSM | [https://wiki.openstreetmap.org/wiki/Export](https://wiki.openstreetmap.org/wiki/Export) | LINKS.md | OK | 200 |  |
| OSM | [https://wiki.openstreetmap.org/wiki/Node](https://wiki.openstreetmap.org/wiki/Node) | LINKS.md | OK | 200 |  |
| OSM | [https://wiki.openstreetmap.org/wiki/OSM_file_formats](https://wiki.openstreetmap.org/wiki/OSM_file_formats) | LINKS.md | OK | 200 |  |
| OSM | [https://wiki.openstreetmap.org/wiki/OSM_Protocol_Version_0.6/DTD](https://wiki.openstreetmap.org/wiki/OSM_Protocol_Version_0.6/DTD) | LINKS.md | OK | 200 |  |
| OSM | [https://wiki.openstreetmap.org/wiki/OSM_XML](https://wiki.openstreetmap.org/wiki/OSM_XML) | LINKS.md | OK | 200 |  |
| OSM | [https://wiki.openstreetmap.org/wiki/OSM_XML/DTD](https://wiki.openstreetmap.org/wiki/OSM_XML/DTD) | LINKS.md | OK | 200 |  |
| OSM | [https://wiki.openstreetmap.org/wiki/Overpass_API](https://wiki.openstreetmap.org/wiki/Overpass_API) | LINKS.md | OK | 200 |  |
| OSM | [https://wiki.openstreetmap.org/wiki/Overpass_API/Overpass_QL](https://wiki.openstreetmap.org/wiki/Overpass_API/Overpass_QL) | LINKS.md | OK | 200 |  |
| OSM | [https://wiki.openstreetmap.org/wiki/Planet.osm/full](https://wiki.openstreetmap.org/wiki/Planet.osm/full) | LINKS.md | OK | 200 |  |
| OSM | [https://wiki.openstreetmap.org/wiki/Relation](https://wiki.openstreetmap.org/wiki/Relation) | LINKS.md | OK | 200 |  |
| OSM | [https://wiki.openstreetmap.org/wiki/Relation:multipolygon](https://wiki.openstreetmap.org/wiki/Relation:multipolygon) | LINKS.md | OK | 200 |  |
| OSM | [https://wiki.openstreetmap.org/wiki/Relation:multipolygon/Algorithm](https://wiki.openstreetmap.org/wiki/Relation:multipolygon/Algorithm) | LINKS.md | OK | 200 |  |
| OSM | [https://wiki.openstreetmap.org/wiki/RU:%D0%AD%D0%BA%D1%81%D0%BF%D0%BE%D1%80%D1%82](https://wiki.openstreetmap.org/wiki/RU:%D0%AD%D0%BA%D1%81%D0%BF%D0%BE%D1%80%D1%82) | LINKS.md | OK | 200 |  |
| OSM | [https://wiki.openstreetmap.org/wiki/Way](https://wiki.openstreetmap.org/wiki/Way) | LINKS.md | OK | 200 |  |
| OSM | [https://www.openstreetmap.org/](https://www.openstreetmap.org/) | LINKS.md | OK | 200 |  |
| OSM | [https://www.openstreetmap.org/export](https://www.openstreetmap.org/export) | LINKS.md | OK | 200 |  |
| Other | [https://disenchant.net/files/utils/docs-release/light.txt](https://disenchant.net/files/utils/docs-release/light.txt) | osm2valvemaps.txt | OK | 200 |  |
| Other | [https://disenchant.net/utils/](https://disenchant.net/utils/) | osm2valvemaps.txt | OK | 200 |  |
| Other | [https://en.wikipedia.org/wiki/Wavefront_.obj_file](https://en.wikipedia.org/wiki/Wavefront_.obj_file) | LINKS.md | OK | 200 |  |
| Other | [https://github.com/ficool2/HammerPlusPlus-Website/blob/main/tools.html](https://github.com/ficool2/HammerPlusPlus-Website/blob/main/tools.html) | LINKS.md | OK | 200 |  |
| Other | [https://github.com/FWGS](https://github.com/FWGS) | osm2valvemaps.txt | OK | 200 |  |
| Other | [https://github.com/FWGS/hlsdk-mega-build/releases](https://github.com/FWGS/hlsdk-mega-build/releases) | osm2valvemaps.txt | OK | 200 |  |
| Other | [https://github.com/FWGS/hlsdk-portable](https://github.com/FWGS/hlsdk-portable) | osm2valvemaps.txt | OK | 200 |  |
| Other | [https://github.com/FWGS/hlsdk-portable/actions/runs/44962940425](https://github.com/FWGS/hlsdk-portable/actions/runs/44962940425) | osm2valvemaps.txt | OK | 200 |  |
| Other | [https://github.com/FWGS/sdk-decomps/tree/main/tools/release](https://github.com/FWGS/sdk-decomps/tree/main/tools/release) | osm2valvemaps.txt | OK | 200 |  |
| Other | [https://github.com/lewa-j/osm2vmf](https://github.com/lewa-j/osm2vmf) | LINKS.md | OK | 200 |  |
| Other | [https://github.com/lewa-j/osm2vmf/pull/2](https://github.com/lewa-j/osm2vmf/pull/2) | LINKS.md | OK | 200 |  |
| Other | [https://github.com/Lunna5/lv220c](https://github.com/Lunna5/lv220c) | osm2valvemaps.txt | OK | 200 |  |
| Other | [https://github.com/Stalker2106/BrushForge](https://github.com/Stalker2106/BrushForge) | osm2valvemaps.txt | OK | 200 |  |
| Other | [https://github.com/ValveSoftware/Source-1-Games/issues/5462](https://github.com/ValveSoftware/Source-1-Games/issues/5462) | LINKS.md | OK | 200 |  |
| Other | [https://github.com/ValveSoftware/source-sdk-2013](https://github.com/ValveSoftware/source-sdk-2013) | LINKS.md | OK | 200 |  |
| Other | [https://github.com/ValveSoftware/source-sdk-2013/commit/44f8f18c](https://github.com/ValveSoftware/source-sdk-2013/commit/44f8f18c) | LINKS.md | FAIL | 502 | Response status code does not indicate success: 502 (Bad Gateway or Proxy Error). |
| Other | [https://github.com/ValveSoftware/source-sdk-2013/tree/44f8f18c/src/public](https://github.com/ValveSoftware/source-sdk-2013/tree/44f8f18c/src/public) | LINKS.md | OK | 200 |  |
| Other | [https://github.com/ZeqMacaw/Crowbar](https://github.com/ZeqMacaw/Crowbar) | LINKS.md | OK | 200 |  |
| Other | [https://kreedz.com/forum/threads/400016](https://kreedz.com/forum/threads/400016) | LINKS.md, osm2valvemaps.txt | OK | 200 |  |
| Other | [https://mpen.ca/406/bayazit](https://mpen.ca/406/bayazit) | LINKS.md | OK | 200 |  |
| Other | [https://operations.osmfoundation.org/policies/api/](https://operations.osmfoundation.org/policies/api/) | LINKS.md | OK | 200 |  |
| Other | [https://quake.zone/files/?cid=3](https://quake.zone/files/?cid=3) | osm2valvemaps.txt | OK | 200 |  |
| Other | [https://quake.zone/files/?id=21](https://quake.zone/files/?id=21) | osm2valvemaps.txt | OK | 200 |  |
| Other | [https://quake.zone/files/?id=25](https://quake.zone/files/?id=25) | osm2valvemaps.txt | OK | 200 |  |
| Other | [https://sourceforge.net/p/quark/code/HEAD/tree/](https://sourceforge.net/p/quark/code/HEAD/tree/) | osm2valvemaps.txt | FAIL | 403 | Response status code does not indicate success: 403 (Forbidden). |
| Other | [https://steamcommunity.com/sharedfiles/filedetails/?id=1957113032](https://steamcommunity.com/sharedfiles/filedetails/?id=1957113032) | osm2valvemaps.txt | OK | 200 |  |
| Other | [https://steamcommunity.com/sharedfiles/filedetails/?id=3724504173&l=swedish](https://steamcommunity.com/sharedfiles/filedetails/?id=3724504173&l=swedish) | osm2valvemaps.txt | OK | 200 |  |
| Other | [https://steamcommunity.com/sharedfiles/filedetails/?id=833455569](https://steamcommunity.com/sharedfiles/filedetails/?id=833455569) | osm2valvemaps.txt | OK | 200 |  |
| Other | [https://steamdb.info/app/10/config/](https://steamdb.info/app/10/config/) | LINKS.md | FAIL | 403 | Response status code does not indicate success: 403 (Forbidden). |
| Other | [https://steamdb.info/app/220/config/](https://steamdb.info/app/220/config/) | LINKS.md | FAIL | 403 | Response status code does not indicate success: 403 (Forbidden). |
| Other | [https://steamdb.info/app/225840/config/](https://steamdb.info/app/225840/config/) | LINKS.md | FAIL | 403 | Response status code does not indicate success: 403 (Forbidden). |
| Other | [https://steamdb.info/app/70/config/](https://steamdb.info/app/70/config/) | LINKS.md | FAIL | 403 | Response status code does not indicate success: 403 (Forbidden). |
| Other | [https://www.moddb.com/mods/goldsource-data-base](https://www.moddb.com/mods/goldsource-data-base) | osm2valvemaps.txt | FAIL | 403 | Response status code does not indicate success: 403 (Forbidden). |

## Automated reachability snapshot (2026-12-24)

- **Blocked/failed (403)**: [https://cs-mapping.com.ua/](https://cs-mapping.com.ua/) — Response status code does not indicate success: 403 (Forbidden).
- **Blocked/failed (502)**: [https://github.com/ValveSoftware/source-sdk-2013/commit/44f8f18c](https://github.com/ValveSoftware/source-sdk-2013/commit/44f8f18c) — Response status code does not indicate success: 502 (Bad Gateway or Proxy Error).
- **Blocked/failed (403)**: [https://halflife.fandom.com/ru/wiki/%D0%9A%D0%BE%D0%BD%D1%81%D0%BE%D0%BB%D1%8C%D0%BD%D1%8B%D0%B5_%D0%BA%D0%BE%D0%BC%D0%B0%D0%BD%D0%B4%D1%8B](https://halflife.fandom.com/ru/wiki/%D0%9A%D0%BE%D0%BD%D1%81%D0%BE%D0%BB%D1%8C%D0%BD%D1%8B%D0%B5_%D0%BA%D0%BE%D0%BC%D0%B0%D0%BD%D0%B4%D1%8B) — Response status code does not indicate success: 403 (Forbidden).
- **Blocked/failed (403)**: [https://sourceforge.net/p/quark/code/HEAD/tree/](https://sourceforge.net/p/quark/code/HEAD/tree/) — Response status code does not indicate success: 403 (Forbidden).
- **Blocked/failed (403)**: [https://steamdb.info/app/10/config/](https://steamdb.info/app/10/config/) — Response status code does not indicate success: 403 (Forbidden).
- **Blocked/failed (403)**: [https://steamdb.info/app/220/config/](https://steamdb.info/app/220/config/) — Response status code does not indicate success: 403 (Forbidden).
- **Blocked/failed (403)**: [https://steamdb.info/app/225840/config/](https://steamdb.info/app/225840/config/) — Response status code does not indicate success: 403 (Forbidden).
- **Blocked/failed (403)**: [https://steamdb.info/app/70/config/](https://steamdb.info/app/70/config/) — Response status code does not indicate success: 403 (Forbidden).
- **Blocked/failed (403)**: [https://www.moddb.com/games/half-life/downloads/jack-113773-windows](https://www.moddb.com/games/half-life/downloads/jack-113773-windows) — Response status code does not indicate success: 403 (Forbidden).
- **Blocked/failed (403)**: [https://www.moddb.com/mods/goldsource-data-base](https://www.moddb.com/mods/goldsource-data-base) — Response status code does not indicate success: 403 (Forbidden).

HTTP 403 and transient 502 responses are marked blocked/failed, not dead: browser/manual verification may be needed. The 217 successful HEAD/GET responses show reachability only, not source quality or claim verification.

## Interpretation rules

- `OK` means the endpoint responded to a HEAD or GET request. It does not prove that the page is authoritative or that its current text matches a project claim.
- `FAIL` includes dead links, TLS/DNS errors, anti-bot pages, and sources that reject automated requests. These require browser/manual review before removal.
- Google searches, GitHub notifications, and community indexes are discovery links, not normative format or engine-limit sources.
- Primary-source facts must remain linked from `docs/LINKS.md` and be recorded in `docs/ENGINE_LIMITS.md`, `docs/OSM_EXPORT.md`, or the relevant format reference.
