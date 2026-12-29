# ADR-0004: In-app map data acquisition for OpenStreetMap and Overture Buildings

## Status

Accepted

## Date

2026-12-29

## Context

The GUI previously required users to export `.osm` data from openstreetmap.org and
obtain Overture Buildings files externally before opening them in the app. Arnis
shows a friendlier workflow: choose an area on a map, pick data sources, and let the
application download the source data for generation. Our CLI already supports
`--overture` enrichment, but the GUI had no Overture picker and no download flow.

At the same time, the GUI's original security requirement was fully offline
operation. Downloading third-party data changes that privacy and security surface,
so the network access must stay explicit, narrow, and documented rather than
becoming a background feature.

## Decision

1. Add a user-initiated **Get Map Data** dialog. Users search a place with
   Nominatim, adjust a bounding box or preset radius, choose a destination folder
   and file name, and select OpenStreetMap (`.osm`) and/or Overture Buildings
   (`.overture.geojson`). Only pressing Search or Download makes network requests.
2. Put acquisition logic in `Osm2ValveMaps.Core.Acquisition`, behind
   `IDataAcquisitionService`, so view models remain display-free and testable.
   OpenStreetMap data comes from the Overpass API; Overture Buildings come from
   Overture's release discovery and PMTiles vector tiles via HTTP range requests,
   decoded from MVT to GeoJSON in Core. Release metadata has a dated fallback when
   the live listing is unavailable.
3. Treat all remote responses as untrusted input: validate status codes and
   payload sizes, enforce response timeouts and bounded retries for transient
   errors, validate destination paths (rejecting directories and symbolic links),
   and write each file to a temporary sibling before moving it into place.
4. Persist the selected Overture file in GUI settings. Enrichment runs on the
   original loaded map so choosing or clearing the Overture file reapplies
   deterministically without stacking edits. If only Overture is downloaded, keep
   it selected for the next OSM file opened.
5. Update the architecture requirements so "local and offline" means conversion
   is offline except for these explicit downloads; telemetry and background
   network activity remain out of scope.

## Consequences

### Positive

- Users can go from place search to `.osm` plus Overture Buildings files without
  leaving the desktop app, matching the Arnis-style workflow.
- Overture enrichment works interactively for any opened OSM file and can be
  cleared back to the base map.
- Network parsing and file safety are testable in Core without a GUI display.

### Negative

- The GUI now depends on third-party public services and their rate limits or
  availability; downloads can fail and must surface clear errors and retry hints.
- The privacy posture is less strict than a fully offline tool; this is limited to
  explicit user actions over HTTPS and documented here and in the README.

## Alternatives considered

- **Keep external-only export/import.** Rejected because it leaves the main
  usability gap described by the request.
- **Bundle a map picker with direct Overpass and Overture calls in the GUI.**
  Rejected to keep HTTP, MVT/PMTiles parsing, retries, and validation out of views
  and testable in Core.
- **Download raw Overture GeoParquet.** Requires much heavier parsing and larger
  files; PMTiles buildings at zoom 14 provide the needed height/floor attributes in
  small range requests and match Arnis's approach.

## References

- [Arnis](https://github.com/louis-e/arnis)
- [Overpass API](https://wiki.openstreetmap.org/wiki/Overpass_API)
- [Nominatim usage policy](https://operations.osmfoundation.org/policies/nominatim/)
- [Overture Maps – Buildings theme](https://docs.overturemaps.org/schema/reference/buildings/building/)
- [PMTiles specification](https://github.com/protomaps/PMTiles/blob/main/spec/v3/spec.md)
