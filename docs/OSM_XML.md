# OSM XML input format and parser notes

This document records the parts of the OpenStreetMap data model relevant to `.osm` XML files and to this converter. `.osm` is an XML serialization of OSM primitives, not a guarantee that an extract is a complete, self-contained geographic dataset. The parser should validate references and geometry and report what it cannot represent rather than assuming every input is a full API response.

## Core document shape

An ordinary OSM XML document has an `<osm>` root (commonly `version="0.6"` and a `generator` attribute), optionally a `<bounds>` element, and top-level `<node>`, `<way>`, and `<relation>` elements. Elements carry numeric IDs and tags as child `<tag k="…" v="…"/>` elements. Coordinates are WGS84 latitude/longitude on nodes. Metadata such as version, timestamp, changeset, user, uid, and visibility may be included; most of it is provenance/editing metadata rather than geometry input. See [OSM XML](https://wiki.openstreetmap.org/wiki/OSM_XML), the [API v0.6 DTD](https://wiki.openstreetmap.org/wiki/OSM_Protocol_Version_0.6/DTD), and [OSM elements](https://wiki.openstreetmap.org/wiki/Element).

The conventional ordering is nodes, then ways, then relations, with referenced primitives commonly supplied before their dependents. Treat this as an input convention, not permission to rely on one-pass resolution: ways refer to nodes by ID and relations refer to nodes, ways, or relations by ID. A robust consumer can collect definitions and resolve references in a later phase. IDs identify a primitive within its type; a node ID and way ID are separate namespaces. The API XML types IDs as 64-bit integers. See [Node](https://wiki.openstreetmap.org/wiki/Node), [Way](https://wiki.openstreetmap.org/wiki/Way), and [Relation](https://wiki.openstreetmap.org/wiki/Relation).

`<bounds>` describes an extract's geographic extent when present; it is not necessarily the exact bounds of all geometry, and its absence does not make the data invalid. A crop can contain a way or relation whose geometry extends beyond the requested rectangle. Deriving map bounds from every included node can therefore produce a different extent from the exporter/query's requested bounds. See [OSM XML](https://wiki.openstreetmap.org/wiki/OSM_XML) and [Overpass API QL](https://wiki.openstreetmap.org/wiki/Overpass_API/Overpass_QL).

## Primitive semantics

- **Node:** A point with an ID and latitude/longitude, optionally tagged. Tags on a node can describe a point feature (for example `natural=tree`) or a topology node used by ways/relations; not every node is independently rendered as a feature.
- **Way:** An ordered list of node references. Order is geometry: it defines a line path and, when closed, a candidate area ring. A closed way repeats its first node reference at the end. Closedness alone does not mean “area”; tags and feature semantics determine whether it is an area. A way may be incomplete in an extract if one or more referenced nodes are absent.
- **Relation:** An ordered list of typed members (node, way, relation), each with a role, plus tags. Member order and roles are meaningful for relation types. A relation may itself refer to other relations, so general relation resolution can be recursive.

See the OSM wiki pages for [Node](https://wiki.openstreetmap.org/wiki/Node), [Way](https://wiki.openstreetmap.org/wiki/Way), [Relation](https://wiki.openstreetmap.org/wiki/Relation), and the [Elements](https://wiki.openstreetmap.org/wiki/Elements) overview.

## Areas, multipolygons, and holes

Simple areas are often represented by a closed way. Complex areas—multiple outer rings, holes, or boundaries split across ways—use a `type=multipolygon` relation. Its member ways use `outer` and `inner` roles; member ways may be open individually and must be joined by shared end nodes into rings. There may be multiple outer components and multiple inner rings. Relation members are not guaranteed to appear in ring order, so assembling rings requires endpoint matching and validation, then associating inner rings with the correct outer component. Tags are commonly on the relation; member ways may also carry tags. See [Multipolygons](https://wiki.openstreetmap.org/wiki/Relation:multipolygon) and its [ring-building algorithm](https://wiki.openstreetmap.org/wiki/Relation:multipolygon/Algorithm).

Converter support: every `<node>`, `<way>` and `<relation>` is retained verbatim on `OsmMap` (`Nodes`, `Ways`, `Relations`) with all tags, element attributes and editing metadata, so any relation type or tag can be read without data loss. Geometry is derived for simple closed ways, multipolygon buildings/water/vegetation/landuse (with outer/inner rings joined and holes cut out, including nested child relations), `type=building` outline/part relations, `type=route` (including nested route relations), `type=restriction` via nodes and `type=boundary` (including nested boundary relations). Unknown or non-geometric relation types stay available on `OsmMap.Relations` but produce no geometry.

## Extracts, history, and related formats

A normal `.osm` data extract, a full-history XML file, an editing document, and an Overpass response are not interchangeable assumptions. Full-history files can contain multiple versions of the same primitive; a consumer expecting one current object per ID must select/interpret versions deliberately. Editing-oriented files may include editor-specific extensions. Overpass queries can return only selected objects, and selecting ways/relations without recursively fetching their members can leave references unresolved. Bbox selection may include complete ways whose nodes lie outside the bbox. See [Planet.osm/full](https://wiki.openstreetmap.org/wiki/Planet.osm/full), [Overpass API](https://wiki.openstreetmap.org/wiki/Overpass_API), and [Overpass API QL](https://wiki.openstreetmap.org/wiki/Overpass_API/Overpass_QL).

`.osm` is the XML form. `.osm.pbf` is a separate compact binary encoding that the
converter also reads directly (`.osm.pbf`/`.pbf` extension or a stream starting
with a PBF `OSMHeader` block); a compressed `.osm.gz` is XML after
decompression, not raw XML bytes, and must be unpacked first. Formats such as
o5m are distinct and unsupported. PBF history extracts (required feature
`HistoricalInformation`) are refused rather than imported; see
[`FORMATS_OSM.md`](FORMATS_OSM.md#10-osmpbf-input). See
[OSM file formats](https://wiki.openstreetmap.org/wiki/OSM_file_formats) and
[OSM XML](https://wiki.openstreetmap.org/wiki/OSM_XML).

## Parser behavior

`OsmReader` securely prohibits DTDs/external entities, validates coordinate ranges, parses the complete XML tree into an `XDocument`, then resolves primitives in phases (nodes, ways, relations). It:

1. Derives bounds from all valid nodes when `<bounds>` is absent or invalid, with a warning.
2. Selects one current state per ID: highest `version` wins (later document order on ties); `visible="false"` and `<delete>` versions are skipped; duplicate IDs, history-style multiple versions, deleted elements, malformed IDs and malformed `<nd>` references are reported in `Warnings`.
3. Accepts both `<osm>` and `osmChange` documents (`<create>`, `<modify>`, `<delete>` wrappers, with the wrapper action applied to its primitives).
4. Retains all root, node, way and relation XML attributes (including custom ones), all tags, and metadata (`version`, `timestamp`, `changeset`, `user`, `uid`, `visible`). `OsmMap.Attributes` holds the root attributes.
5. Resolves ways before relations and relations recursively with cycle protection, so nested relation members and out-of-order definitions work. Missing way node references are reported per building way and aggregated for all other ways.
6. Requires the complete XML tree in memory; streaming large extracts is not implemented.
7. Reads `.osm.pbf` including Info/DenseInfo metadata (see [`FORMATS_OSM.md`](FORMATS_OSM.md#10-osmpbf-input)); PBF history extracts are refused by required-feature name. o5m and transparent `.osm.gz` decompression are not supported.

## Source guide

- [OSM file formats](https://wiki.openstreetmap.org/wiki/OSM_file_formats) — distinguishes XML and other file encodings.
- [OSM XML](https://wiki.openstreetmap.org/wiki/OSM_XML) — XML document organization and examples.
- [OSM XML DTD](https://wiki.openstreetmap.org/wiki/OSM_XML/DTD) and [API v0.6 DTD](https://wiki.openstreetmap.org/wiki/OSM_Protocol_Version_0.6/DTD) — element/attribute structure and API representation.
- [Elements](https://wiki.openstreetmap.org/wiki/Elements), [Node](https://wiki.openstreetmap.org/wiki/Node), [Way](https://wiki.openstreetmap.org/wiki/Way), [Relation](https://wiki.openstreetmap.org/wiki/Relation) — primitive semantics.
- [Multipolygons](https://wiki.openstreetmap.org/wiki/Relation:multipolygon) and [multipolygon algorithm](https://wiki.openstreetmap.org/wiki/Relation:multipolygon/Algorithm) — member roles, rings, and holes.
- [Planet.osm/full](https://wiki.openstreetmap.org/wiki/Planet.osm/full) — full-history files and repeated versions.
- [Overpass API](https://wiki.openstreetmap.org/wiki/Overpass_API) and [Overpass API QL](https://wiki.openstreetmap.org/wiki/Overpass_API/Overpass_QL) — query output, recursion, and bbox selection caveats.
- [LearnOSM: Getting OSM Data](https://learnosm.org/en/osm-data/getting-data) — practical acquisition/export options; secondary guidance, not the format specification.
