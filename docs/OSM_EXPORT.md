# Getting OSM data for osm2valvemaps

The converter reads an OpenStreetMap XML `.osm` file. This guide covers how to get
one, how big an area can be, and what each source costs in accuracy, completeness,
and server load. The supported data shape and what the parser ignores are in
[OSM_XML.md](OSM_XML.md); this page only covers acquisition.

## Rules that apply to every download

- **Format is `.osm` XML or `.osm.pbf`; `.osm.gz` must be decompressed.** The
  parser reads both XML text and binary PBF directly, so an extract provider's
  `.osm.pbf` download works without conversion. Use `osmium cat` only when you
  need a different format or a `.gz` wrapper removed (see
  [Large areas](#large-areas) below).
- **Use a descriptive User-Agent.** `osm2valvemaps/1.0 (+your contact or repo URL)`.
  The OSM API policy blocks clients that fake another application's identity.
- **The editing API is for small extracts, not bulk work.** It is meant for
  editing; OSM's policy says large or frequent data users must use
  [Planet.osm or an extract provider](https://operations.osmfoundation.org/policies/api/).
  One or two requests per destination while mapping is fine; a loop over a city is not.
- **Attribution.** Exported maps derive from ODbL data; keep
  `© OpenStreetMap contributors` visible wherever the result is published.
- **Export what the map needs, no more.** Buildings are always imported. Every
  other feature group is a layer; a smaller extract with only the layers you need
  compiles faster. See the **Import layers** table in the [README](../README.md).

## Small areas: openstreetmap.org Export tab

The browser path, and the easiest one when a human is choosing the area:

1. Open <https://www.openstreetmap.org/export> (the **Export** item in the
   sidebar of the main map).
2. Zoom so the area of interest is in view, or edit the four fields to set the
   box. The layout is a box outline with `minlon` at the left, `maxlon` at the
   right, `maxlat` on top, and `minlat` at the bottom.
3. Click **Export**, then accept the "Download XML Data" confirmation.
4. If the page says *"This area is too large to be exported as OpenStreetMap XML
   Data"*, shrink the box or use one of the sources below.

Those four fields are exactly the order the converter's `--bounds` option takes.

The Export tab posts to `/export/finish` with a CSRF token, so it is not a stable
scriptable endpoint; for automation use the API or Overpass below.

## Empirically measured limits

Measured 2026-12-24 against `api.openstreetmap.org`:

| Attempt | Result |
| --- | --- |
| `bbox=13.3777,52.5163,13.3828,52.5188` (~0.005° × 0.0025°, Brandenburg Gate) | `200`, `application/xml`, 2.54 MB, 3,485 nodes, 80 buildings |
| `bbox=13.0,52.0,13.5,52.5` (0.5° × 0.5° = 0.25 sq°) | `400`: *"You requested too many nodes (limit is 50000). Either request a smaller area, or use planet.osm"* |

Two separate ceilings apply to the map call and the one hit first wins:

- **Area:** 0.25 square degrees (the API advertises `<area maximum="0.25"/>`).
- **Size:** 50,000 nodes. A dense city block hits this long before 0.25 sq°.

For Valve maps the node ceiling is the practical one: 50k nodes is already more
buildings and road vertices than a single GoldSrc map can compile without
`--tile auto`. Budget roughly 2–3 km² of dense city, or a few km² of suburbs,
per request.

An **empty** `<osm>` document is not an error response: an API box that lands on
ocean returns `200` with no elements. Check that the box is where you expect, and
treat an element count of zero as a wrong box rather than as data.

Overpass was returning `502`/`504` ("at capacity") from every public endpoint
during the same test window, so treat it as best-effort and retry with backoff
rather than assuming the query is wrong.

## Scripted downloads: `scripts/fetch-osm.ps1`

The repository helper wraps both automated sources. It retries `429`/`502`/`503`/`504`
with exponential backoff, rejects non-`<osm>` responses (Overpass error pages,
HTML), and writes through a temporary file so an interrupted write cannot
corrupt an existing extract.

```powershell
# Editing-API map call for a small box (minLat,minLon,maxLat,maxLon, same as --bounds)
./scripts/fetch-osm.ps1 -Bounds 52.5163,13.3777,52.5188,13.3828 -Out testdata/brandenburg-gate.osm

# Overpass query (must end in an XML out statement)
./scripts/fetch-osm.ps1 -Out testdata/buildings.osm `
  -Query '[out:xml][timeout:120];(way["building"](52.50,13.37,52.52,13.39););out body;>;out skel qt;'
```

The bounds path is a thin wrapper over the API call below; the query path posts
to Overpass. Without the script, the API call is one `curl`:

```bash
curl -A "osm2valvemaps/1.0 (+https://github.com/soredake/osm2valvemaps)" \
  -o area.osm "https://api.openstreetmap.org/api/0.6/map?bbox=13.3777,52.5163,13.3828,52.5188"
```

### The API map call

```
GET https://api.openstreetmap.org/api/0.6/map?bbox=left,bottom,right,top
```

`left,bottom,right,top` is `minLon,minLat,maxLon,maxLat` — **longitude first**,
the opposite order from the converter's `--bounds`. Getting this wrong silently
returns the wrong place (often the Gulf of Guinea).

What it returns ([API v0.6](https://wiki.openstreetmap.org/wiki/API_v0.6#Retrieving_map_data_by_bounding_box:_GET_.2Fapi.2F0.6.2Fmap)):

- Nodes inside the box, plus relations referencing them.
- Ways with at least one node inside the box, plus nodes of those ways that fall
  outside the box (so building outlines crossing the edge stay closed).
- Relations referencing those nodes/ways — **not** recursively, so a
  multipolygon whose outer way lies fully outside the box is incomplete.
- Ways that cross the box without a node inside are **not** returned. A clipped
  building may be missing its walls entirely; pad the box slightly.

## Medium areas: Overpass API

[Overpass](https://wiki.openstreetmap.org/wiki/Overpass_API) queries can exceed
the API limits and filter by tag, which is exactly what a partial import wants.

- Endpoint: `POST https://overpass-api.de/api/interpreter` with form field `data`
  holding the query (a GET with `?data=` also works). Mirrors exist
  (`overpass.kumi.systems`, `overpass.private.coffee`); switch when one is down.
- **Ask for XML**, not the default JSON: start with `[out:xml]`.
- Recursion is required for the converter: `out body;>;out skel qt;` emits ways
  and then the nodes they reference, so building footprints are complete.

Buildings only, for a box:

```
[out:xml][timeout:120];
(way["building"](52.5163,13.3777,52.5188,13.3828););
out body;>;
out skel qt;
```

Everything the converter's layers understand, for the same box (multipolygon
relations included). Repeat the bbox on relation-member ways and their nodes:
a bbox filter on the relation query does **not** limit recursive expansion, so
the simpler `out body;>;out skel qt;` form pulls whole country boundaries,
routes, and coastlines into a small extract:

```
[out:xml][timeout:180];
(
  node(52.5163,13.3777,52.5188,13.3828);
  way(52.5163,13.3777,52.5188,13.3828);
  relation(52.5163,13.3777,52.5188,13.3828);
)->.wanted;
way(r.wanted)(52.5163,13.3777,52.5188,13.3828)->.members;
(
  node(w.wanted)(52.5163,13.3777,52.5188,13.3828);
  node(w.members)(52.5163,13.3777,52.5188,13.3828);
)->.waynodes;
(
  .wanted;
  .members;
  .waynodes;
);
out body qt;
```

Ways crossing the box lose nodes outside it and are skipped, which is expected
for a clipped extract. The GUI's **Get Map Data** uses this form.

Overpass can be slower than the API for a whole box and is a shared public
resource: prefer one query per destination, ask for `[timeout:...]` rather than
retrying blindly, and honor `429`/`502`/`504` by backing off.

## Large areas

Above the 50k-node ceiling the map call is the wrong tool. Two paths:

- **Geofabrik / regional extracts** — <https://download.geofabrik.de/> and
  <https://download.openstreetmap.fr/extracts/> publish up-to-date `.osm.pbf`
  per country/region. These are binary; feed the `.osm.pbf` to `osm2valvemaps`
  directly (it reads PBF), crop with `--bounds`, and convert only if you need
  XML for another tool ([Osmium](https://osmcode.org/osmium-tool/):
  `osmium cat region.osm.pbf -o region.osm`).
- **Planet.osm** — <https://planet.openstreetmap.org/> for the whole world; only
  sane with Osmium/Osmosis filtering, never loaded whole.

Then tile the result: `--tile auto` splits a large extract into maps that fit
the compiler's face and clipnode budgets (see **Large areas** in the
[README](../README.md)). A too-large single extract fails at compile time, not at
download time.

## Verifying a download

A usable extract starts like this and contains `node`, `way`, and often
`relation` elements:

```xml
<?xml version="1.0" encoding="UTF-8"?>
<osm version="0.6" generator="openstreetmap-cgimap ...">
  <bounds minlat="52.5163" minlon="13.3777" maxlat="52.5188" maxlon="13.3828"/>
  <node id="..." lat="..." lon="..."/>
  <way id="..."><nd ref="..."/></way>
```

Quick checks before converting:

- The file opens with `<?xml` and the root is `<osm` (an HTML error page saved
  with a `.osm` extension is the most common failure).
- `Buildings:` in the converter's output is non-zero. Zero means the box missed
  the built-up area or the tags are absent.
- Convert to OBJ first (`-novmf -obj`) to confirm the area before compiling.

## Source guide

- <https://www.openstreetmap.org/export> — Export tab, box fields, size guard.
- [API v0.6 — retrieving map data by bounding box](https://wiki.openstreetmap.org/wiki/API_v0.6#Retrieving_map_data_by_bounding_box:_GET_.2Fapi.2F0.6.2Fmap)
  — map call semantics and relation non-recursion.
- [API usage policy](https://operations.osmfoundation.org/policies/api/) — User-Agent,
  thread caps, bulk-use rule.
- [RU:Экспорт](https://wiki.openstreetmap.org/wiki/RU:%D0%AD%D0%BA%D1%81%D0%BF%D0%BE%D1%80%D1%82) —
  Russian-language walkthrough of the Export tab and bulk alternatives.
- [Export](https://wiki.openstreetmap.org/wiki/Export) — format and alternative-source overview.
- [Overpass API](https://wiki.openstreetmap.org/wiki/Overpass_API) and
  [Overpass QL](https://wiki.openstreetmap.org/wiki/Overpass_API/Overpass_QL) — query language.
- [Geofabrik](https://download.geofabrik.de/), [OpenStreetMap France](https://download.openstreetmap.fr/extracts/),
  [Planet.osm](https://planet.openstreetmap.org/), [Osmium](https://osmcode.org/osmium-tool/)
  — large extracts and PBF conversion.
- [OSM XML](https://wiki.openstreetmap.org/wiki/OSM_XML) — document shape read by the parser.
