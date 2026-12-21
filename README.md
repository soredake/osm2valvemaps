# [OpenStreetMap](www.openstreetmap.org) to [Valve Map Format](https://developer.valvesoftware.com/wiki/Valve_Map_Format) converter

![Screenshot](res/Screenshot.png)

This is a console program that imports [*.osm XML](https://wiki.openstreetmap.org/wiki/OSM_XML) text file, and exports [vmf](https://developer.valvesoftware.com/wiki/VMF_(Valve_Map_Format)), [obj](https://en.wikipedia.org/wiki/Wavefront_.obj_file) and [map](https://developer.valvesoftware.com/wiki/MAP_(file_format)) .
Currently, it uses information only about buildings.

Since only convex polygons can be used in vmf/map, the program uses the [polygon decomposition algorithm created by Mark Bayazit](https://mpen.ca/406/bayazit).

## Documentation

- [Engine and map limits](docs/ENGINE_LIMITS.md) — coordinate bounds, BSP lump limits, and entity budgets for Half-Life 1, Counter-Strike 1.6, Sven Co-op, Xash3D FWGS, and Half-Life 2.
- [Links and references](docs/LINKS.md) — categorized primary sources for formats, engines, compilers, and limits.
- [GUI architecture](docs/GUI_ARCHITECTURE.md) — proposed desktop GUI design, core/CLI/GUI boundaries, and delivery plan; decisions are recorded in [docs/adr/](docs/adr/README.md).

## Releasing

CI builds and smoke-tests pushes and pull requests. Publishing is a separate manual `Release` workflow, triggered by `scripts/release.ps1` through the GitHub CLI (`gh`).

1. Bump the assembly version in `OSM_Parser/Properties/AssemblyInfo.cs`, commit, and push.
2. Create and push an annotated tag:
   ```bash
   git tag -a v1.0.0 -m "Release v1.0.0"
   git push origin v1.0.0
   ```
3. Trigger the release (run from the repository checkout with `gh` authenticated):
   ```powershell
   ./scripts/release.ps1 v1.0.0
   ```
   Add `-Watch` to wait for completion, or `-Draft` / `-Prerelease` to mark the release. The workflow builds the tagged commit for Linux and Windows, checks that the binary reports the tag's version, and publishes both archives on GitHub.

## How to use it

1. Export OSM data from <https://www.openstreetmap.org>.
2. Run `osm2valvemaps <input.osm> [options]` (no arguments or `--help` prints the full option list):

   | Option | Meaning |
   | --- | --- |
   | `-obj` | Export Wavefront OBJ and MTL. |
   | `-map` | Export a Valve 220 `.map`. |
   | `-novmf` | Do not export VMF (use with `-obj` or `-map`). |
   | `--profile <name>` | Target `hl1`, `cs16`, `sven`, `xash`, or `hl2`. Applies to every exported format. |
   | `--scale <factor>` | Multiply the default 30 Hammer units per metre (default `1.0`). |
   | `--rotation <degrees>` | Rotate the projected map counter-clockwise (default `0`). |
   | `--wad <value>` | Value written to the `.map` worldspawn `"wad"` key. |
   | `--wall`, `--roof`, `--ceiling`, `--ground`, `--sky <name>` | Override a texture or material name. |

   Without `--profile`, `.map` uses the `hl1` profile and VMF uses `hl2`.

   | Profile | Game | World limit | Spawn entity | Default textures/materials |
   | --- | --- | --- | --- | --- |
   | `hl1` | Half-Life | ±4096 | `info_player_start` | GoldSrc stock WAD names (`SKY`, `C1A0_*`) |
   | `cs16` | Counter-Strike 1.6 | ±4096 | `info_player_deathmatch` | GoldSrc stock WAD names (`SKY`, `C1A0_*`) |
   | `sven` | Sven Co-op | ±131072 | `info_player_start` | GoldSrc stock WAD names (`SKY`, `C1A0_*`) |
   | `xash` | Xash3D FWGS | ±16384 | `info_player_start` | GoldSrc stock WAD names (`SKY`, `C1A0_*`) |
   | `hl2` | Half-Life 2 | ±16384 | `info_player_start` | Source VMF materials (`building_template/*`, `tools/toolsskybox`) |

   GoldSrc texture overrides are limited to 15 characters (the engine's WAD texture name limit). Coordinates are validated against the selected profile's world limit before any file is written; if the map is too large the error suggests a smaller `--scale`. Sven Co-op maps larger than ±4096 need `largemap_aware` in `liblist.gam`, and Xash3D FWGS maps larger than ±4096 need Big World support.

3. Open the generated `.vmf` in Hammer 4.x / Hammer++, the `.map` in VHE 3.x, J.A.C.K., or TrenchBroom, or the `.obj` in a 3D editor. The exporters add a sky/ground shell, a `light_environment`, and a player spawn; Counter-Strike `func_buyzone` entities are not generated yet. Only building footprints and heights are read from OSM (no multipolygon holes, roads, or terrain).
4. Compile and run the map with your game's tools. The `.map` files use stock GoldSrc texture names when the `hl1`/`cs16`/`sven`/`xash` profile is selected; set `--wad halflife.wad` (or your WAD list) in the worldspawn if your compiler expects it.

## Development

```bash
dotnet build OSM_Parser.sln --configuration Release
dotnet test OSM_Parser.sln --configuration Release
```

The xUnit tests in `OSM_Parser.Tests` cover OSM parsing, measurement tags, convex partitioning, projection, shell bounds, each exporter, and the CLI. CI restores, builds, runs the tests, smoke-tests the published binary, and packages Linux/Windows archives.
