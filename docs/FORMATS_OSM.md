# `.osm` — OpenStreetMap XML input format

This document describes the OpenStreetMap XML file that `osm2valvemaps` reads, what
the parser does with each primitive and tag, and where the code implements it.
Owner files: `src/Osm2ValveMaps.Core/Osm/OsmReader.cs`, `OsmModels.cs`,
`MeasurementParser.cs`, `Mapping/MapProjection.cs`, `Mapping/MapLayout.cs`.

## 1. What an `.osm` file is

`.osm` is the plain XML flavour of the OSM data model (protocol version 0.6).
The binary `.osm.pbf` flavour is read too — see section 10 — but a compressed
`.osm.gz` must be decompressed first. An extract from the editing API
(`/api/0.6/map?bbox=left,bottom,right,top`, longitude first) or from Overpass
(`out body; >; out skel qt;`) has this shape:

```xml
<?xml version="1.0" encoding="UTF-8"?>
<osm version="0.6" generator="..." copyright="OpenStreetMap and contributors">
  <bounds minlat="52.5163" minlon="13.3777" maxlat="52.5188" maxlon="13.3828"/>
  <node id="1" lat="52.5163" lon="13.3777">
    <tag k="highway" v="traffic_signals"/>
  </node>
  <way id="10">
    <nd ref="1"/><nd ref="2"/><nd ref="3"/>
    <tag k="building" v="yes"/>
  </way>
  <relation id="20">
    <member type="way" ref="10" role="outer"/>
    <tag k="type" v="multipolygon"/>
    <tag k="building" v="yes"/>
  </relation>
</osm>
```

| Element | Required attributes | Children | Meaning |
| --- | --- | --- | --- |
| `<osm>` | `version` | `<bounds>`, `<node>`, `<way>`, `<relation>` | Root element. The version string is informational. |
| `<bounds>` | `minlat`, `minlon`, `maxlat`, `maxlon` | — | Extract bounding box. If missing or invalid, bounds are derived from all nodes and a warning is added. |
| `<node>` | `id`, `lat`, `lon` | `<tag>` | Point feature or a vertex referenced by ways. |
| `<way>` | `id` | `<nd ref>`, `<tag>` | Ordered node references. Closed ways become rings; open ways become lines. |
| `<relation>` | `id` | `<member type ref role>`, `<tag>` | Groups ways (multipolygons, routes, boundaries) and nodes (`via`). |

Attribute order is irrelevant; tags use `k`/`v` child elements. Full-history
extracts with several versions of one object are not supported in a defined
order; use a current extract.

## 2. Loading and validation (`OsmReader`)

- `OsmReader.Load(path)` / `Load(stream)` use `XmlReader` with `DtdProcessing.Prohibit`,
  `XmlResolver = null`, comments and processing instructions ignored. An entity
  expansion attack cannot run.
- A malformed XML document throws `OsmFormatException("Invalid OSM XML: ...")`.
- A document whose root is not `<osm>` throws `OsmFormatException`.
- Nodes with a non-numeric id, a non-numeric or non-finite coordinate, or a
  coordinate outside ±90 latitude / ±180 longitude are skipped and reported as
  "Ignored N malformed node(s)".
- A document with no valid `<bounds>` derives bounds from nodes and warns.
- A document with zero nodes throws `OsmFormatException`. An empty `<osm>` with
  only `<bounds>` also throws because there are no nodes; an API box over the
  ocean returns exactly this shape.
- `<nd ref>` with a non-numeric ref, or a ref to a missing node, makes that way
  invalid: the building, road or layer feature is skipped and warned about.
- The converter prints the file version, bounds, node count and building count
  before export. Check that `Buildings:` is non-zero when the extract should
  contain buildings.

## 3. Coordinate projection

`MapProjection` projects WGS84 onto a UTM zone (Transverse Mercator, WGS84
ellipsoid) whose central meridian comes from the requested bounds (or the file
bounds), then offsets every point by the projected centre:

- The zone is `floor((centerLon + 180) / 6) + 1` (1–60), central meridian
  `-180 + (zone - 1) * 6 + 3`; scale factor 0.9996 and 500,000 m false easting.
- `x` is UTM easting minus the centre's easting, so east is positive at the
  centre; `z` is UTM northing minus the centre's northing, north positive in
  both hemispheres (the false northing of 10,000,000 m is applied south of the
  equator and subtracted again when offsetting).
- Grid bearings differ from true bearings by the meridian convergence, up to
  about 2° at the edge of a zone; over a city extract this is sub-metre and does
  not move geometry visibly.
- Latitude beyond ±84° has no UTM zone: `MapProjection` falls back to the local
  tangent plane, `x = (lon - centerLon) * (R * π/180) * cos(centerLat)` and
  `z = (lat - centerLat) * (R * π/180)` with `R = 6,371,000 m`.
- Optional `--rotation` rotates X/Z counter-clockwise (east toward north) as an
  XZ rotation after the projection.
- Layout coordinates are metres. Exporters multiply by `MapOptions.UnitsPerMeter`:
  52.49 HU/m for Source profiles and 39.3675 HU/m for GoldSrc profiles at the
  default `--scale 1.0`; `--scale` is an additional multiplier.

`Unproject` runs the UTM inverse transform and is used to cut scattered-tree
forests at tile boundaries.

## 4. Buildings (always imported)

Buildings are not a layer toggle. Classification comes from tags on ways:

| Tag | Handling |
| --- | --- |
| `building=*` | Any value except `no` marks a building (case-insensitive `no` disables). The value becomes `BuildingKind`. |
| `building:part=*` | Marks a part of a building (except `no`). Parts are extruded as separate volumes; a building relation's outline is skipped when it has valid parts. |
| `height` | Length parsed by `MeasurementParser` (metres by default, also `cm`, `mm`, `km`, `ft`/`'`, `in`/`"`, `5'6"`). Values ≤ 0 or unparseable are ignored. |
| `min_height` | Bottom of the extrusion in metres. If `min_height >= height`, it is reset to 0 with a warning. |
| `building:levels` | Leading number of the tag (accepts `13`, `13.5`, `13C`) × 3.0 m. A `height` tag wins over levels. With neither tag the height is 3.0 m (`OsmReader.DefaultLevelHeight`, `BuildingVerticalExtent`). |
| `addr:street`, `addr:housenumber`, `name` | Carried on the building for addresses and previews. |
| `roof:shape`, `roof:height`, `roof:angle` | Stored on the building. `roof:shape` picks the cap: pyramid for hipped/pyramidal/cone/dome and unknown shapes, a gable ridge for gabled/half-hipped/round (rectangular parts only), a single slope for skillion/shed; `flat`, `no`, `none`, `0` export no cap. Rise is `roof:height` metres, else `roof:angle` degrees over half the short span, else 30° clamped 0.4–15 m. |
| `roof:direction`, `roof:orientation`, `roof:levels`, `building:min_level` | `roof:direction` (compass degrees of the ridge downhill direction) and `roof:orientation=across` choose the ridge axis; `roof:levels` supplies a rise when `roof:height` is absent; `building:min_level` raises the building base by `min_level × 3 m` when `min_height` is absent. |
| `building:levels` vs `height` | `height` is primary; `levels` is used only when `height` is absent. |

Processing in `OsmReader.Parse`:

1. Every `<way>` is collected first, then building relations are resolved:
   - A building relation with `type=building` references an outline (`role=outline`)
     and parts. When at least one valid part exists, the parts are extruded and
     the outline is skipped; `building:part=no` excludes a part.
   - A `type=multipolygon` relation with a `building` tag copies its tags and
     height to every `outer` member way; `inner` member ways are skipped as
     outer geometry and recorded as courtyard rings. `MapLayout` projects and
     cuts those rings out with `PolygonHoles.Cut`. Water multipolygons
     (`natural=water`, `water=*` or `waterway=*bank`) join `outer` and `inner`
     ways into rings, and the same cut is applied to the water footprint.
2. A way is included when it is a building, a building part, or a relation part.
3. Footprints are projected, consecutive duplicate vertices removed, the closing
   vertex removed, checked for at least three distinct points and non-zero area,
   simplified by removing collinear points, and decomposed into convex polygons
   with the Bayazit partitioner (`ConvexPartitioner`). Degenerate footprints are
   skipped with a warning and `SkippedBuilding` count.
4. Polygons (buildings, water bodies, landuse, vegetation and indoor areas) are
   clipped to the `--bounds`/tile rectangle with `RegionGeometry.ClipRingToBounds`
   (Sutherland–Hodgman over lat/lon degrees). A polygon crossing the region edge is
   kept and cut at the edge; one completely outside is skipped silently, without a
   warning. Building and water holes are clipped with their outer rings. A building
   is assigned to a tile by its centroid (`RegionGeometry.GetCentroid`), not split
   between tiles.

## 5. Roads (`roads` layer)

Highway values accepted: `motorway`, `trunk`, `primary`, `secondary`, `tertiary`,
the five `*_link` values, `residential`, `service`, `unclassified`, `road`,
`footway`, `cycleway`, `path`, `pedestrian`, `steps`, `track`, `bridleway`.

| Tag | Handling |
| --- | --- |
| `highway` | Must be in the list above; other values are ignored. |
| `width` | Parsed length in metres. |
| `lanes` | Integer; width = lanes × lane width for the road class (`RealisticDimensions.LaneWidthMeters`: 3.75 motorway/trunk, 3.5 primary/secondary, 3.25 tertiary, 3.0 local). |
| `name` | Stored on the road. |
| `layer`, `bridge`, `tunnel` | Parsed and stored. Roads use a 4 m vertical step per `layer`; `bridge=yes` adds one 4 m step when no layer is specified. Tunnels without `layer` are placed at the configured underground depth; `layer` specifies the vertical level and overrides that default. This is a simple placement model, not terrain or tunnel portal reconstruction. |
| `surface`, `oneway` | Parsed and stored (`oneway=yes` or `-1`). |
| `ele`, `embankment`, `cutting` | `ele` is parsed in metres and stored on nodes/ways. `embankment=yes` raises the road ribbon by `height` (or 1.0 m by default); `cutting=yes` lowers it by the same amount. Absolute `ele` is not yet applied as terrain. |

Default carriageway width by type is in `RealisticDimensions.DefaultRoadWidthMeters`
(15 m motorway down to 1.8 m path). A road needs at least two distinct projected
points. Under `--bounds` or tiling, a road is assigned to the tile that contains
its middle node and exported as one ribbon of box segments.

## 6. Vegetation, trees and grass

| OSM feature | `VegetationType` | Layer |
| --- | --- | --- |
| `natural=tree` node (optional `height`, `species`) | `Tree` | `trees` |
| `natural=wood` closed way | `Wood` | `vegetation` |
| `landuse=forest` closed way | `Forest` | `vegetation` |
| `landuse=grass` | `Grass` | `grass` |
| `landuse=meadow` | `Meadow` | `grass` |
| `natural=scrub`, `natural=heath` | `Scrub`/`Heath` | `vegetation` |

A polygon needs at least three distinct nodes. Tree height defaults to 12 m
(`RealisticDimensions.DefaultTreeHeightMeters`), clamped to 1–40 m. Trunk radius
scales at 1.7% of height and is clamped to 0.05–0.45 m; canopy radius scales at
25% of height and is clamped to 0.7–6.5 m. Wooded areas (`Tree` scatter is
enabled and type is `Forest`/`Wood`) also receive a deterministic grid of trees
spaced 7.5 m, jittered by a hash, and capped at 200 per polygon. When a tile
region is exported, only trees inside that region are kept so forests do not
duplicate across tiles. A grass/meadow polygon is skipped when the `grass` layer
is off, even if `vegetation` is on.

## 7. Other layers and point features

| Layer (`--layers` name) | Input | Notes |
| --- | --- | --- |
| `roads` | Highways and linear railways | Railways: `railway` in `rail`, `tram`, `subway`, `light_rail`, `narrow_gauge`, `monorail`, `funicular`; `gauge` metres (default 1.435, tram 1.524), clamped 0.6–3.0 m. `electrified`, `trolley_wire` parsed. |
| `water bodies` | `natural=water`, `water=*` polygons; `waterway` in `river`, `stream`, `canal`, `ditch`, `drain` | Linear width from `width` (clamped 0.5–60 m). Multipolygon `inner` rings are cut out as islands. |
| `landuse` | `landuse` in `residential`, `commercial`, `industrial`, `retail`, `construction`, `cemetery`, `garages`, `quarry`, `landfill`, `brownfield`; `leisure` in `park`, `garden`, `pitch`, `playground`, `sports_centre`, `stadium`, `nature_reserve`, `recreation_ground`; `amenity` in `parking`, `school`, `university`, `college`, `marketplace` | Ground patches. `landuse` wins over a `leisure`/`amenity` fallback. Grass surfaces (`IsGrassSurface`: parks, gardens, pitches, playgrounds, grass/meadow, etc.) use the grass material, `parking` uses the road material (`IsPavedSurface`), everything else the ground material. Multipolygon relations with these tags keep their inner rings as holes. A way that a building relation turns into a building is removed from the landuse list. |
| `trees` | `natural=tree` nodes | Tree brushes in `.map`, `prop_static` models in `.vmf`. |
| `vegetation` | `natural=wood`/`scrub`/`heath`, `landuse=forest` | Patch plus scattered trees. |
| `amenities` | `amenity=*`, `tourism=*`, `historic=memorial/monument/wayside_cross/wayside_shrine/pyramid/obelisk` nodes, `leisure=park/picnic_table/pavilion` nodes, `shop=*`/`office=*` nodes, `public_transport=stop_position`, `public_transport=platform`, `highway=bus_stop`, `railway=tram_stop/station/halt`, `man_made=mast/tower/chimney/water_tower/silo/storage_tank/water_well/lighthouse/crane/flagpole/summit_cross` nodes, `emergency=fire_hydrant`, `advertising=billboard/column/poster_box/flag` | Real-sized props: bench, cafe table with parasol, memorial, artwork, toilets, waste bin, shop sign, park board, stop pole, drinking water, vending machine, ATM, recycling container, bicycle parking, shelter, fountain, picnic table, mast, chimney, water tower, silo, storage tank, water well, lighthouse, crane, wayside cross/shrine, pyramid, fire hydrant, billboard, advertising column, poster box, flagpole, information board, or a 1 m marker for other amenity/tourism values. `variant` records `memorial`, `information`, `shelter_type`, `vending`, `recycling_type`, `bicycle_parking`, `tower:type`, `content`, `crane:type` and similar tags; a valid `height` (0 < h ≤ 1000 m) is parsed into `HeightMeters`. |
| `power lines` | `power=line/minor_line`, `power=pole` or `man_made=pole` nodes, `power=tower/pylon` nodes, `power=generator` with `generator:source=wind/solar` (or `generator:method=wind-turbine`), `trolley_wire`; `voltage` parsed | Overhead ribbon at line height; pole, power tower, wind turbine and solar panel props. |
| `boundaries` | `boundary=*` ways and relations (`admin_level` parsed); `barrier` in `wall`, `fence`, `hedge`, `retaining_wall`, `city_wall`, `guard_rail`, `barrier=*gate*`, `bollard`, `block`, `kerb` nodes | Painted ground lines (boundaries), low wall/fence ribbons (default heights by barrier type) and small props for bollards, blocks and kerbs. |
| `addresses` | `addr:street`, `addr:housenumber`, building `name` | Carried on buildings; no extra geometry. |
| `indoor mapping` | `indoor=*` areas and passages, `tunnel=building_passage`, nodes with `entrance` or `door` | Floor slab at `level × 3.0 m`, passage floor plus two walls, door/entrance props. |
| `relations` | `type=route` (member roles empty/`forward`/`backward`; `route_master` skipped), `type=restriction` with a `via` node | Route ribbons over member roads and railways/tram tracks (tram routes), restriction sign at `via`. Each route edge is filtered by its own midpoint under tiling. A street way shared by two route relations (one per direction) is drawn once: the ribbon has the same width, height and material for every route. |
| `nodes` | `highway=traffic_signals/crossing/give_way/stop/street_lamp`, `railway=crossing/level_crossing/tram_level_crossing/tram_crossing/switch` | Post/plate, zebra stripes, barrier arm, switch box, street lamp. |

Point features are collected from tagged nodes by the ordered `OsmPointPipeline`,
mirroring Arnis's element processors: one class per tag family in
`Osm/Processing/`, first match wins. Only nodes whose coordinates are valid and
that exist in the node table become features. Processor order: `highways`
(signals, crossing, give_way, stop, bus_stop, street_lamp, `public_transport=platform`);
`railways` (tram_stop/station/halt, crossings, switch, `public_transport=stop_position`,
so a stop position with `railway=tram_stop` is still a `TramStop`); `barriers`
(bollard, block, kerb, gates); `power` (pole, tower/pylon, wind/solar generator);
`doors` (`entrance`/`door`); `historic` (memorial/monument/obelisk, wayside
cross/shrine, pyramid, summit cross); `tourisms` (artwork, information board);
`leisure` (park sign); `amenities` (bench, cafe, toilets, waste bin, shop sign,
drinking water, vending machine, ATM, recycling, bicycle parking, shelter,
fountain); `street_furniture` (picnic table, hut/pavilion shelter); `man_made`
(mast/tower, chimney, water tower, silo, storage tank, well, lighthouse, crane);
`emergency` (fire hydrant); `advertising` (billboard, column, poster box, flag,
flagpole); and finally `fallback` (any `shop=*`/`office=*` → `ShopSign`, any
other `amenity`/`tourism` node → `AmenityMarker`). Each match sets the point kind,
its import layer (`amenities` for most property families, `power lines` for the
power family and poles, `indoor mapping` for doors, `nodes` for signs/lamps,
`boundaries` for barrier props), an optional `variant` and a parsed `height`.

## 8. Parser limits and gaps

- Only ways and node-referenced relations are used. Route members are projected
  from their referenced way's own nodes; if a way is not in the extract, it is
  skipped.
- Multipolygon inner rings are cut out as holes for buildings, water bodies,
  landuse and vegetation areas.
- Relations other than `building`, `multipolygon`, `route`, `restriction`, and
  `boundary` are ignored (`site`, `military`, etc.).
- Node/way `ele` is parsed and kept per node, and road `embankment`/`cutting`
  raise or lower the road ribbon by a metre. `ele` is not yet used as a ground
  surface: there is no DEM sampling or terrain mesh, and every footprint sits
  on the flat zero plane. Roof shapes are approximated with one pyramid per
  convex part; ridge and hip forms, `roof:levels`, `roof:direction` and
  `roof:orientation` are not reconstructed. Textures are not imported.
- An extract may contain objects outside the `<bounds>` element (API map calls
  return complete ways that cross the box). Only `--bounds` filters the layout;
  the file's own `<bounds>` is the projection centre when `--bounds` is absent.
- The full list of tags is in `docs/OSM_XML.md`; download instructions and API
  limits are in `docs/OSM_EXPORT.md`.

## 9. Practical checks

1. `head -c 200 file.osm` starts with `<?xml` and contains `<osm`.
2. Run `osm2valvemaps file.osm -novmf -obj` (or the CLI default) and check
   `Nodes`, `Buildings`, and warnings.
3. For a dense city, run with `--tile auto --link campaign` and inspect the
   `<name>.tiles.json` manifest (tile bounds, buildings, faces, clipnodes, links).
4. Use `bspinfo <name>.bsp` on the compiled result to compare faces, textures
   and entities with the expected source layers.

## 10. `.osm.pbf` input

The binary PBF flavour is read directly: `.osm.pbf`/`.pbf` files, extension-less
downloads whose stream starts with a PBF `OSMHeader` block, and streams with a
`.pbf` extension. `src/Osm2ValveMaps.Core/Osm/Pbf/` owns the container (block
framing, zlib `Blob` decompression, protobuf primitives); `OsmPbfDecoder` maps
nodes/ways/relations onto the same `ParsedOsm` container the XML reader fills,
so geometry, tag interpretation and relation semantics live in one place
(`OsmReader.AddWay` and friends).

Supported: `OsmSchema-V0.6`, `DenseNodes`, `LocationsOnWays` (ignored: way node
coordinates come from the node table either way), `sort.Type_then_ID` (ignored).
`HistoricalInformation` and any other unknown *required* feature are refused
with an error; a history file must be converted to a current-data extract first.
Compression is limited to `raw` and `zlib_data`; `lzma_data`, `lz4_data`,
`zstd_data` and the obsolete `bzip2_data` are refused.

Two quirks worth knowing when debugging: the `OSMHeader` block's `HeaderBBox`
is in nanodegrees and independent of the `granularity` setting (it becomes the
projection centre, avoiding the node-derived-bounds warning), and the string
table index 0 is a real entry in the wire format (usually empty) — the decoder
does not synthesise it.
