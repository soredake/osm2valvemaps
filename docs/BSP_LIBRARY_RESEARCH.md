# BSP library research

Checked 2026-12-26 against upstream repositories and project sites. This is a
capability survey, not an interoperability test or a dependency recommendation.

## Existing project tools

`bspinfo` already reads compiled BSP data and reports the clipnode count;
`mappreview` renders a top-down view of exported MAP geometry. Neither an
independent BSP reader nor a top-down MAP preview proves that a compiled map
plays correctly or that OSM objects are correctly placed.

## Candidates

- [bsp_tool](https://github.com/snake-biscuits/bsp_tool) is a Python library
  for BSP analysis. Its [GoldSrc definitions](https://github.com/snake-biscuits/bsp_tool/blob/master/bsp_tool/branches/valve/goldsrc.py)
  include BSP version 30 and typed clipnodes. It is the strongest candidate for
  a **separate, independent** comparison of clipnode counts and lump data against
  `bspinfo`. Verify its behavior on the actual Sven Co-op BSP before relying on
  it, especially if extended formats are involved. Its repository declares
  GPL-3.0: check license implications before distributing or integrating it.
- [LibBSP](https://github.com/wfowler1/LibBSP) is a C# BSP library. Its
  [reader](https://github.com/wfowler1/LibBSP/blob/master/LibBSP/Source/Util/BSPReader.cs)
  recognizes `MapType.GoldSrc`; this does not by itself establish clipnode or
  extended-format coverage. Useful to evaluate as a .NET second reader if the
  Python tool proves insufficient. The repository identifies its license as CC0.
- [goldutil](https://github.com/L-P/goldutil) is a Go library and CLI for GoldSrc,
  including WAD and MAP tooling. Its [BSP implementation](https://github.com/L-P/goldutil/blob/master/goldsrc/bsp/bsp.go)
  calls itself incomplete and keeps clipnodes as a raw lump. WAD and MAP tools
  are worth exploring, but it is not a demonstrated clipnode geometry analyzer.
  The project is MIT-licensed; see its [CLI documentation](https://l-p.github.io/goldutil/).
- [gsparser](https://github.com/robmikh/gsparser) is an MIT-licensed Rust
  GoldSrc format parser whose [modules](https://github.com/robmikh/gsparser/blob/main/src/lib.rs)
  include BSP, MDL, and WAD3. The README does not establish collision analysis
  or rendering support; investigate the implementation before selecting it.
- [srctools](https://github.com/TeamSpen210/srctools) targets Source formats:
  its README lists VMF, Source BSP, and FGD reading/writing. It is relevant to
  validation of this project's Source exports, not an established GoldSrc BSP
  solution. The [license](https://github.com/TeamSpen210/srctools/blob/master/LICENSE)
  notes an exception for bundled libsquish.
- [sourcepp](https://github.com/craftablescience/sourcepp), also documented on
  its [site](https://sourcepp.org/), lists BSP versions 17–27, WAD v3, and
  C#/Python wrappers for selected libraries. These listed BSP versions do not
  establish GoldSrc BSP30 support. WAD support may help texture inspection;
  confirm wrapper functionality before choosing an integration. MIT license.

## Recommended experiment

Compile one small GoldSrc map with known compiler and profile settings. Save the
compiler report and BSP; compare its clipnode count and other lump counts from
`bspinfo` and `bsp_tool` independently, recording versions and discrepancies.
Only after this should either be trusted as a cross-check for that target.
Separately, test visual placement and player scale in an actual engine or a
verified 3D viewer; none of the capabilities above has been established here
as an automatic fix for collisions, misplaced objects, or road appearance.
