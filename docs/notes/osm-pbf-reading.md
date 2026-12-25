# Reading `.osm.pbf` directly

Research note: what a binary PBF reader has to implement, and where it plugs into
this codebase. It exists to remove the Osmium/Osmosis pre-conversion step that
`docs/OSM_EXPORT.md` currently prescribes. Format facts come from the OSM PBF
specification and the normative `.proto` files; every claim below cites the file
and line range or the wiki section it is taken from.

## 1. Container framing

A PBF file is a flat concatenation of fileblocks. Each fileblock is a 4-byte
big-endian (network byte order) `int32` length, then a serialized `BlobHeader`,
then a `Blob` of exactly `BlobHeader.datasize` bytes
(`fileformat.proto` lines 58–61; wiki `PBF_Format` §"File format").

| Message | Field | Type | Number | Notes |
| --- | --- | --- | --- | --- |
| `BlobHeader` | `type` | `string` (required) | 1 | `"OSMHeader"`, `"OSMData"`; types starting with `_` are reserved for the format itself |
| `BlobHeader` | `indexdata` | `bytes` (optional) | 2 | Reserved for future indexed files; ignore |
| `BlobHeader` | `datasize` | `int32` (required) | 3 | Serialized size of the following `Blob` |
| `Blob` | `raw` | `bytes` | 1 | Uncompressed payload |
| `Blob` | `raw_size` | `int32` (optional) | 2 | Uncompressed size; present when the payload is compressed |
| `Blob` | `zlib_data` | `bytes` | 3 | zlib format (not gzip, not raw deflate) |
| `Blob` | `lzma_data` | `bytes` | 4 | Optional in the format |
| `Blob` | `OBSOLETE_bzip2_data` | `bytes` | 5 | Deprecated in 2010, tag number must not be reused |
| `Blob` | `lz4_data` | `bytes` | 6 | Optional in the format |
| `Blob` | `zstd_data` | `bytes` | 7 | Optional in the format |

Sources: `fileformat.proto` lines 35–56 (`Blob`, fields `raw_size` 2, `oneof data`
with `raw` 1 / `zlib_data` 3 / `lzma_data` 4 / `OBSOLETE_bzip2_data` 5 /
`lz4_data` 6 / `zstd_data` 7) and lines 63–67 (`BlobHeader`, `type` 1,
`indexdata` 2, `datasize` 3).

Mandatory compression, in the specification's own words: "All readers and writers
must support uncompressed and zlib-compressed data. The other compression formats
are optional and currently not widely used." (wiki `PBF_Format`, `Blob` section).
So `raw` plus `zlib_data` is the whole required matrix; `lzma`, `lz4` and `zstd`
may be rejected with a clear message naming the field. `.NET` inflates zlib with
`System.IO.Compression.ZLibStream`, which is in the shared framework: a probe
against `System.IO.Compression` version `10.0.0.0` on the installed `net10.0`
runtime showed `ZLibStream` present with 5 constructors. No package is needed for
either required case.

Size limits, as specified: the length of the `BlobHeader` "should be less than
32 KiB (32*1024 bytes) and must be less than 64 KiB"; the uncompressed length of a
`Blob` "should be less than 16 MiB (16*1024*1024 bytes) and must be less than
32 MiB" (wiki `PBF_Format`). Reject above the 64 KiB and 32 MiB hard limits, and
use `raw_size` to pre-size the decompression buffer. The worked byte dump in the
same wiki section confirms the layout: `00 00 00 0d` length, `0a 09 "OSMHeader"`,
`18 7c` `datasize=124`, `10 71` `raw_size=113`, `1a 78` `zlib_data`.

## 2. Block types and required features

Two type strings carry data. `OSMHeader` holds a serialized `HeaderBlock` and
"every fileblock must have one of these blocks before the first `OSMData` block";
`OSMData` holds a serialized `PrimitiveBlock` (wiki `PBF_Format` §"Encoding OSM
entities into fileblocks"). "Parsers should ignore and skip fileblock types that
they do not recognize." (`osmformat.proto` lines 34–37 state the same order
requirement.)

`HeaderBlock` fields (`osmformat.proto` lines 63–85): `bbox` 1 (optional),
`required_features` 4 (repeated string), `optional_features` 5 (repeated string),
`writingprogram` 16, `source` 17, plus three `osmosis_replication_*` fields
32–34 that a read-only converter ignores. `HeaderBBox` is `left` 1, `right` 2,
`top` 3, `bottom` 4, all `sint64`, and its units are "always in nanodegrees — they
do not obey granularity rules" (lines 88–97). That differs from node coordinates,
which do obey `granularity`.

Required-feature handling is a hard rule: "If a file contains a required feature
that a parser does NOT understand, it must reject the file with an error, and
report which required features it does not support" (wiki `PBF_Format`
§"Definition of the OSMHeader fileblock"). The defined set is `"OsmSchema-V0.6"`
(OSM v0.6 schema), `"DenseNodes"` (dense nodes and dense info in the file), and
`"HistoricalInformation"` (full history). Unknown *optional* features may be
ignored. `"LocationsOnWays"` is registered as an optional feature and only means
ways repeat their node coordinates (`osmformat.proto` lines 233–240).

For this converter the matrix is:

| Feature | Action |
| --- | --- |
| `OsmSchema-V0.6` | Accept; supplies the value for `OsmMap.Version` |
| `DenseNodes` | Accept and decode dense node blocks |
| `HistoricalInformation` | Reject; the reader has no notion of deleted or multiple versions |
| `LocationsOnWays` (optional) | Ignore; node ids are authoritative in this model |
| any other required feature | Reject, listing the offending feature names |

`HistoricalInformation` is the one that changes behaviour. `Info.visible` is only
used for history files: "When a writer sets this flag, it MUST add a
required_features tag with value 'HistoricalInformation'" and "If this flag is not
available for some object it MUST be assumed to be true" (`osmformat.proto`
lines 147–155, and `DenseInfo.visible` lines 166–174). A current-data extract
therefore never needs `visible`; a history file must be refused rather than
imported with deleted objects silently present.

## 3. `PrimitiveBlock` contents and `DenseNodes`

`PrimitiveBlock` (`osmformat.proto` lines 104–117): `stringtable` 1 (required),
`primitivegroup` 2 (repeated), `granularity` 17 default `100`,
`lat_offset` 19 default `0`, `lon_offset` 20 default `0`, `date_granularity` 18
default `1000`. A `PrimitiveGroup` (lines 120–126) holds `nodes` 1, `dense` 2,
`ways` 3, `relations` 4 or `changesets` 5, and "MUST NEVER contain different types
of objects" (wiki `PBF_Format` §"PrimitiveGroup"). Groups must be decoded as a
union, not assumed to be one type.

`StringTable` is `repeated bytes s = 1`; index 0 is reserved and always blank
(lines 129–137). Empty tag keys must be dropped, matching the XML path's
`key.Length > 0` guard.

Coordinate conversion is `OUT = IN * granularity / 10**9` (lines 52–54), with the
block offsets added first: `lat = 1e-9 * (lat_offset + granularity * raw_lat)`.
Default granularity of 100 nanodegrees is about 1 cm on the ground and a full
latitude or longitude "fits into 32 bits" (lines 46–50). A PBF node therefore
lands within 1 cm of the same node read from XML text, which no downstream stage
can observe.

| Aspect | `Node` (sparse) | `DenseNodes` |
| --- | --- | --- |
| Message | lines 184–195 | lines 209–219 |
| Id | `sint64 id` 1, absolute | `repeated sint64 id` 1, **delta coded** |
| Latitude / longitude | `sint64 lat` 8, `lon` 9, absolute | `repeated sint64 lat` 8, `lon` 9, **both delta coded** |
| Tags | parallel `keys` 2 / `vals` 3 (`uint32` string ids) | single `keys_vals` 10 (`int32` string ids) |
| Tag framing | two equal-length arrays | `((<keyid> <valid>)* '0')*`, `0` delimits each node |
| Tags absent | both arrays empty | `keys_vals` is empty **and carries no delimiters** |
| Metadata | `Info` 4 | `DenseInfo` 5 (all columns delta coded) |
| Visible | `Info.visible` 6 | `DenseInfo.visible` 6 |

`keys_vals` is the only part that is easy to get wrong. The proto comment gives
the grammar `( (<keyid> <valid>)* '0' )*` and the exception that a block where no
node has tags leaves the array "simply empty" rather than full of delimiters
(lines 197–207; wiki §"DenseNodes" repeats it). Decode it as one cursor advancing
per node: read key/value pairs until a `0`, which ends that node; if the array is
empty, every node in the block is tagless. The wiki types the field `uint32` while
the proto types it `int32`; both are plain (non-zigzag) varints and string ids are
non-negative, so the wire bytes are identical either way. Ids, latitudes and
longitudes are zigzag (`sint64`); only those need sign-unzigzagging.

## 4. `Way` and `Relation` encoding

`Way` (`osmformat.proto` lines 222–241): `id` 1 (`int64`, absolute),
`keys` 2 / `vals` 3 (`uint32` string ids, parallel), `info` 4, and
`refs` 8 (`repeated sint64`) which is **delta coded** — the first entry is an
absolute node id, each later entry is an offset from the previous one. The optional
`lat` 9 / `lon` 10 repeat coordinates only in `LocationsOnWays` files and can be
skipped entirely.

`Relation` (lines 243–261): `id` 1, `keys` 2 / `vals` 3, `info` 4,
`roles_sid` 8 (`repeated int32`, string-table ids — the comment notes it "should
have been defined as uint32" but cannot change now), `memids` 9
(`repeated sint64`, **delta coded**), `types` 10 (`repeated MemberType`) with
`NODE = 0`, `WAY = 1`, `RELATION = 2`. The three arrays are parallel, so member
`i` is `(types[i], memids[i] running sum, stringtable[roles_sid[i]])`.

Role strings are ordinary string-table entries, so they arrive as the same
`"outer"`, `"inner"`, `"outline"`, `"part"`, `"via"`, `""` literals the XML
reader compares against. Nothing about role handling needs to change.

What this project needs is not the generic ring algorithm but one concrete shape:
per building, an outer node-id list plus zero or more inner node-id lists.
`OsmBuilding.InnerNodeIds` (`src/Osm2ValveMaps.Core/Osm/OsmModels.cs:47`) is
`IReadOnlyList<long[]>`, and it is filled only from `type=multipolygon` relations
that carry a `building` tag: `OsmReader.ParseLayerRelation` splits member ways by
`role == "outer"` / `role == "inner"`
(`src/Osm2ValveMaps.Core/Osm/OsmReader.cs:1077-1090`), then `Parse` resolves those
way ids to node lists and hands them to `TryBuildBuilding` as `innerRings`, which
keeps each ring with at least 3 nodes whose ids are all present
(`OsmReader.cs:1010-1023`, call site `OsmReader.cs:373-377`). A PBF reader only has
to reproduce the same three things: relation tags, member way ids keyed by role,
and way node-id arrays. `type=building` relations with `outline`/`part` roles work
the same way (`OsmReader.cs:923-952`).

## 5. C# library options

| Option | Trade-off |
| --- | --- |
| Hand-written varint + framing reader | No dependency, trims and AOT cleanly, exactly the 12 messages needed. Cost: ~600–900 lines including DenseNodes. Both `PublishAot` projects benefit. |
| `Google.Protobuf` 3.37.1 | Stable (published 2026-12-18), `net8.0` + `netstandard2.0`. Needs generated C# from `protoc` (a build-time tool, not just a package), adds reflection-driven message classes and a large assembly for 12 small messages. |
| `protobuf-net` 3.4.68 | Stable (2026-12-19), attributes over your own POCOs, no codegen step. Still a runtime-serializer dependency and reflection, which needs care under `PublishAot`. |
| `OsmSharp` | Only stable line is 6.2.0 (2019-05-31); every 7.x is a prerelease, latest `7.0.0-pre028` (2026-10-20), targeting `net6.0` and depending on `protobuf-net` plus `System.Text.Json`. Pulls an XML reader, a routing engine and a data model that duplicate `OsmModels.cs`. |

The upstream library itself is explicit that framing and decoding are separate
concerns: "Note that this is a low-level library that does only part of the
encoding/decoding needed for actually writing/reading an OSM PBF file"
(`OSM-binary/README.md`). Recommended: a dependency-free reader. The whole
required surface is `BlobHeader`/`Blob` framing, zlib inflate from the shared
framework, `HeaderBlock` features, and `PrimitiveBlock` with `StringTable`,
`PrimitiveGroup`, `Node`, `DenseNodes`, `Way` and `Relation` (+ `Info.visible`
only to reject). Unknown fields are skipped by wire type (0 varint, 1 fixed64,
2 length-delimited, 5 fixed32 — wiki `PBF_Format` §"Low level encoding"), so a
hand-written decoder stays forward compatible without codegen.

## 6. Where it plugs into this repo

`src/Osm2ValveMaps.Core/Osm/OsmReader.cs` is 1228 lines and is a `public static
class` (line 9) with three entry points: `Load(string path)` lines 114–119
(`File.OpenRead` then `Load(Stream)`), `Load(Stream)` lines 121–134 (`XmlReader`
with `DtdProcessing.Prohibit`, `XmlResolver = null` from
`CreateSecureSettings` lines 101–112), and `LoadXml(string)` lines 136–151.
All three converge on `Parse(XDocument)` lines 153–433, a two-pass reader:
nodes into a `Dictionary<long, OsmNode>` with range validation and an
`invalidNodes` counter (lines 164–179), tagged nodes into vegetation and point
features (lines 181–247), bounds with a derive-from-nodes fallback and a warning
(lines 249–267), then ways and relations (lines 281–296), building-relation
resolution (lines 298–324), multipolygon buildings (lines 326–361), buildings
(lines 363–382), boundary expansion (lines 384–399), and one 22-argument `OsmMap`
constructor call (lines 409–432).

Extension points, in the order a PBF reader touches them:

| Location | Role for PBF |
| --- | --- |
| `OsmReader.cs:114-119` | `Load(string)` is the only path-aware entry point; it is where extension dispatch belongs (`ConversionService.cs:22` is its single caller) |
| `OsmReader.cs:121-134` | `Load(Stream)` has no filename and must stay XML-only, or take an explicit format argument |
| `OsmReader.cs:153-433` | `Parse` mixes XML traversal with resolution; the resolution half (lines 249–432) is format-agnostic and should be shared |
| `OsmReader.cs:164-179`, `181-247` | Node collection and tagged-node classification are the per-primitive logic a PBF reader must reproduce |
| `OsmReader.cs:249-267` | Bounds fallback; PBF `HeaderBBox` replaces the `<bounds>` element and both feed the same `boundsDerivedFromNodes` flag |
| `OsmReader.cs:435-693` | `ParseWay`, the tag interpretation to reuse (`waysById[id] = way` at line 693) |
| `OsmReader.cs:923-952` | `ParseBuildingRelation` (roles `outline`/`part`) |
| `OsmReader.cs:954-1029` | `TryBuildBuilding`, which consumes `innerRings` and sets `InnerNodeIds` (line 1023) |
| `OsmReader.cs:1036-1142` | `ParseLayerRelation` (roles `outer`/`inner`, `via` node member at 1065–1066) |
| `OsmReader.cs:1144-1159` | `TryParseBounds`, the XML `<bounds>` counterpart of `HeaderBBox` |
| `OsmReader.cs:1174-1195`, `1198-1213`, `1218-1227` | `WayInfo`, `LayerCollections`, `MultipolygonBuilding` — the intermediate model a decoder should populate |
| `src/Osm2ValveMaps.Core/Osm/OsmModels.cs:26-64`, `551-601` | Target model and its 22-parameter constructor |
| `src/Osm2ValveMaps.Core/Conversion/ConversionService.cs:17-25` | `Load` calls `OsmReader.Load(inputPath)` at line 22; both CLI and GUI reach the format through it |
| `src/Osm2ValveMaps.Cli/Program.cs:55-59` | `.osm` extension gate; blocks `.osm.pbf` today |
| `src/Osm2ValveMaps.Cli/Program.cs:170-172`, `758` | Output naming and usage text |
| `src/Osm2ValveMaps.Gui/Services/AvaloniaDialogService.cs:21-24` | File picker filter `*.osm` only |
| `src/Osm2ValveMaps.Gui/ViewModels/MainWindowViewModel.cs:182`, `191`, `1072`, `1608` | `InputPath`, status banner text, output stem |

Nothing structural is missing from the model. Every geometry in `OsmModels.cs`
is node-id based — `OsmBuilding.NodeIds` (line 41), `OsmRoad` (99), `OsmWaterBody`
(382), `OsmLandusePolygon` (402), `OsmRailway` (421), `OsmBarrier` (440),
`OsmPowerLine` (458), `OsmBoundary` (478), `OsmIndoorPassage` (529),
`OsmIndoorArea` (545), `OsmRoute.MemberWayIds` (500),
`OsmRestriction.ViaNodeId` (514), `OsmPointFeature.NodeId` (361) — so a complete
node dictionary plus ways plus relations is sufficient. The real constraint is the
same one the XML reader already lives with: node ids only, no coordinates on ways,
so all nodes must be read before any way is resolved.

## 7. XML-to-PBF differences that change behaviour

1. **Extension gate.** `Program.cs:55` rejects anything not ending in `.osm`;
   `.osm.pbf` fails today with "The input file must have an .osm extension."
2. **Output names.** `Path.ChangeExtension("area.osm.pbf", ".map")` yields
   `area.osm.map`, and `Path.GetFileNameWithoutExtension` yields `area.osm`
   (`Program.cs:170-172`, `MainWindowViewModel.cs:1072`, `1608`). Output files
   would gain an `.osm` segment unless the stem is stripped of both extensions.
3. **Bounds source.** XML has an optional `<bounds>` element; PBF has an optional
   `HeaderBBox` in raw nanodegrees that ignores granularity. Both may be absent,
   so the derive-from-nodes fallback and its warning text
   (`OsmReader.cs:249-267`) must stay byte-identical for both formats.
4. **Coordinate precision.** XML carries decimal degrees; PBF carries integers in
   granularity units (100 ndeg by default). A node can move by up to 1 cm, which
   is below the 30 units-per-metre base scale, so no exporter threshold changes.
5. **Sort order.** The spec requires only that `OSMHeader` precedes `OSMData`.
   `Sort.Type_then_ID` is an *optional* feature, so a PBF file is not guaranteed
   to hold all nodes before all ways, unlike the nodes-first XML extracts the
   reader has been fed. Ways and relations must be buffered until every block is
   read (a single extra pass over buffered primitives), not resolved inline.
6. **History files.** XML support here has no `visible` or `action="delete"`
   handling at all (no occurrence of either string in `OsmReader.cs`). PBF makes
   this explicit through `required_features`; reject `HistoricalInformation`
   instead of importing deleted versions as live geometry.
7. **Version string.** `OsmMap.Version` comes from the `<osm version>` attribute
   (`OsmReader.cs:159`); PBF has no such field, so the value derives from the
   `OsmSchema-V0.6` required feature.
8. **Duplicate ids.** XML silently overwrites duplicates in the node dictionary
   (documented in `docs/OSM_XML.md`, item 2). PBF has the same hazard only for
   history files, which item 6 already excludes.
9. **Empty role members.** Multipolygon members with an empty role are treated as
   neither `outer` nor `inner` (`OsmReader.cs:1077-1078`), so such relations fall
   through to the "inner rings not cut out" warning path (lines 1092–1095). PBF
   keeps the identical strings, so behaviour is unchanged — but country-size PBF
   extracts contain far more multipolygons, and the gap becomes visible.
10. **Tag keys.** The XML path drops empty keys (`OsmReader.cs:205-206`). The PBF
    string table reserves index 0 as blank, so the same guard is required, not
    optional.
11. **`changesets` groups.** `PrimitiveGroup.changesets` is "kept for backwards
    compatibility but not used anywhere" (`osmformat.proto` lines 178–181); skip
    it without warning.

## Sources

- PBF format specification — <https://wiki.openstreetmap.org/wiki/PBF_Format>
- `fileformat.proto` (framing, `Blob`, `BlobHeader`) —
  <https://github.com/openstreetmap/OSM-binary/blob/master/osmpbf/fileformat.proto>
- `osmformat.proto` (`HeaderBlock`, `PrimitiveBlock`, `Node`, `DenseNodes`, `Way`,
  `Relation`) —
  <https://github.com/openstreetmap/OSM-binary/blob/master/osmpbf/osmformat.proto>
- `OSM-binary` README (low-level library scope, MIT for the `.proto` files) —
  <https://github.com/openstreetmap/OSM-binary/blob/master/README.md>
- OSM file formats (XML vs PBF vs o5m) —
  <https://wiki.openstreetmap.org/wiki/OSM_file_formats>
- OSM XML reference, for the `<bounds>` and `<osm version>` facts compared in
  section 7 — <https://wiki.openstreetmap.org/wiki/OSM_XML>
- Multipolygon member roles the reader maps onto `InnerNodeIds` —
  <https://wiki.openstreetmap.org/wiki/Relation:multipolygon>
- `Google.Protobuf` 3.37.1 and `protobuf-net` 3.4.68 package metadata —
  <https://www.nuget.org/packages/Google.Protobuf>,
  <https://www.nuget.org/packages/protobuf-net>
- `OsmSharp` versions (stable line ends at 6.2.0, 2019) —
  <https://www.nuget.org/packages/OsmSharp>

## Plan

1. Add `src/Osm2ValveMaps.Core/Osm/Pbf/PbfBlockReader.cs`: 4-byte length prefix,
   `BlobHeader`, `Blob`, the 64 KiB header and 32 MiB payload guards, `raw` and
   `zlib_data` via `ZLibStream`, explicit errors naming `lzma_data`, `lz4_data`,
   `zstd_data`.
2. Add `src/Osm2ValveMaps.Core/Osm/Pbf/ProtoReader.cs`: varint, zigzag, packed
   repeated, length-delimited spans, unknown-field skipping by wire type.
3. Add `src/Osm2ValveMaps.Core/Osm/Pbf/OsmPbfDecoder.cs`: `HeaderBlock` feature
   validation, then `PrimitiveBlock`/`StringTable`/`PrimitiveGroup` with
   `DenseNodes`, `Node`, `Way`, `Relation`, emitting the same `nodes` dictionary,
   `WayInfo` list and relation list `Parse` builds.
4. Refactor `src/Osm2ValveMaps.Core/Osm/OsmReader.cs` lines 153–433 into an XML
   producer plus a shared resolution core (bounds, building relations,
   multipolygons, `TryBuildBuilding`, boundaries), so both formats run the same
   post-processing and warnings.
5. Add `OsmReader.LoadPbf(string)` and extension dispatch in `OsmReader.Load` at
   `src/Osm2ValveMaps.Core/Osm/OsmReader.cs:114-119`; leave `Load(Stream)` XML-only.
6. Accept `.osm.pbf` in `src/Osm2ValveMaps.Cli/Program.cs:55-59` and fix output
   stem stripping at lines 170–172; update usage text at line 758.
7. Update the GUI filter in `src/Osm2ValveMaps.Gui/Services/AvaloniaDialogService.cs:21-24`
   and the banner text at `src/Osm2ValveMaps.Gui/ViewModels/MainWindowViewModel.cs:191`.
8. Add `tests/Osm2ValveMaps.Tests/OsmPbfReaderTests.cs` with hand-built PBF bytes
   (raw and zlib, sparse and dense nodes, a multipolygon with an inner ring, an
   unknown required feature, a truncated block) asserting parity with the
   equivalent `LoadXml` fixtures in `tests/Osm2ValveMaps.Tests/OsmReaderTests.cs`.
9. Update `docs/FORMATS_OSM.md:10-12`, `docs/OSM_EXPORT.md:10-11` and
   `158-163`, `docs/OSM_XML.md:31` and `43`, `README.md:5`, `40`, `58`, and add
   the two verified primary sources to `docs/LINKS.md`.
