using System.Globalization;
using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

/// <summary>Tests for the real-world size defaults (lane widths, tree allometry, track ballast).</summary>
public class RealisticSizeTests
{
	[Fact]
	public void LaneAndRoadWidths_MatchRealRoadClasses()
	{
		Assert.Equal(3.75, RealisticDimensions.LaneWidthMeters("motorway"));
		Assert.Equal(3.75, RealisticDimensions.LaneWidthMeters("trunk"));
		Assert.Equal(3.5, RealisticDimensions.LaneWidthMeters("primary"));
		Assert.Equal(3.5, RealisticDimensions.LaneWidthMeters("secondary"));
		Assert.Equal(3.25, RealisticDimensions.LaneWidthMeters("tertiary"));
		Assert.Equal(3.0, RealisticDimensions.LaneWidthMeters("residential"));
		Assert.Equal(3.0, RealisticDimensions.LaneWidthMeters("service"));

		Assert.Equal(15.0, RealisticDimensions.DefaultRoadWidthMeters("motorway"));
		Assert.Equal(9.5, RealisticDimensions.DefaultRoadWidthMeters("primary"));
		Assert.Equal(7.5, RealisticDimensions.DefaultRoadWidthMeters("secondary"));
		Assert.Equal(6.5, RealisticDimensions.DefaultRoadWidthMeters("residential"));
		Assert.Equal(3.5, RealisticDimensions.DefaultRoadWidthMeters("service"));
		Assert.Equal(2.5, RealisticDimensions.DefaultRoadWidthMeters("footway"));
		Assert.Equal(2.0, RealisticDimensions.DefaultRoadWidthMeters("cycleway"));
	}

	[Fact]
	public void TreeDimensions_ScaleWithHeightAndClamp()
	{
		Assert.Equal(10.0, RealisticDimensions.TreeHeightMeters(null));
		Assert.Equal(3.0, RealisticDimensions.TreeHeightMeters(3));
		Assert.Equal(1.0, RealisticDimensions.TreeHeightMeters(0.2));
		Assert.Equal(40.0, RealisticDimensions.TreeHeightMeters(90));

		// Sapling: thin trunk, narrow crown. Mature tree: both scale up roughly linearly.
		Assert.Equal(0.096, RealisticDimensions.TreeTrunkRadiusMeters(3), precision: 6);
		Assert.Equal(0.81, RealisticDimensions.TreeCanopyRadiusMeters(3), precision: 6);
		Assert.Equal(0.32, RealisticDimensions.TreeTrunkRadiusMeters(10), precision: 6);
		Assert.Equal(2.7, RealisticDimensions.TreeCanopyRadiusMeters(10), precision: 6);
		Assert.Equal(0.45, RealisticDimensions.TreeTrunkRadiusMeters(30));
		Assert.Equal(6.5, RealisticDimensions.TreeCanopyRadiusMeters(30));
		Assert.True(RealisticDimensions.TreeCanopyRadiusMeters(20) > RealisticDimensions.TreeCanopyRadiusMeters(5));
	}

	[Fact]
	public void RailwayBallast_TramSlabNarrowerThanRailBallast()
	{
		// Odessa tram gauge 1.524 m on a street slab; standard-gauge rail on ballast needs shoulders.
		Assert.Equal(2.724, RealisticDimensions.RailwayBallastWidthMeters(1.524, "tram"), precision: 6);
		Assert.Equal(2.635, RealisticDimensions.RailwayBallastWidthMeters(1.435, "light_rail"), precision: 6);
		Assert.Equal(4.235, RealisticDimensions.RailwayBallastWidthMeters(1.435, "rail"), precision: 6);
		Assert.Equal(3.035, RealisticDimensions.RailwayBallastWidthMeters(1.435, null), precision: 6);
	}

	private static MapLayout LayoutForRoad(string highwayType, string extraTags)
	{
		string xml = $$"""
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
			  <bounds minlat="0" minlon="0" maxlat="0.001" maxlon="0.001"/>
			  <node id="1" lat="0.0005" lon="0.0005"/>
			  <node id="2" lat="0.0005" lon="0.0006"/>
			  <way id="20">
			    <nd ref="1"/><nd ref="2"/>
			    <tag k="highway" v="{{highwayType}}"/>{{extraTags}}
			  </way>
			</osm>
			""";
		OsmMap map = OsmReader.LoadXml(xml);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		return MapLayout.Build(map, projection);
	}

	[Fact]
	public void RoadWidths_ExplicitWidthWinsLanesScaleDefaultsApply()
	{
		// Explicit width tag wins over everything.
		Assert.Equal(6.0, Assert.Single(LayoutForRoad("residential", """<tag k="width" v="6"/><tag k="lanes" v="2"/>""").Roads).Width);
		// Lanes × real lane width for the class.
		Assert.Equal(6.0, Assert.Single(LayoutForRoad("residential", """<tag k="lanes" v="2"/>""").Roads).Width);
		Assert.Equal(7.0, Assert.Single(LayoutForRoad("primary", """<tag k="lanes" v="2"/>""").Roads).Width);
		Assert.Equal(15.0, Assert.Single(LayoutForRoad("motorway", """<tag k="lanes" v="4"/>""").Roads).Width);
		// No tags: realistic default carriageway widths.
		Assert.Equal(6.5, Assert.Single(LayoutForRoad("residential", "").Roads).Width);
		Assert.Equal(15.0, Assert.Single(LayoutForRoad("motorway", "").Roads).Width);
		Assert.Equal(2.0, Assert.Single(LayoutForRoad("cycleway", "").Roads).Width);
	}

	private static double ObjMaxRadiusMeters(string objPath)
	{
		double max = 0;
		foreach (string line in File.ReadLines(objPath))
		{
			if (!line.StartsWith("v ", StringComparison.Ordinal))
				continue;
			string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			double x = double.Parse(parts[1], CultureInfo.InvariantCulture);
			double z = double.Parse(parts[3], CultureInfo.InvariantCulture);
			double radiusUnits = Math.Sqrt((x * x) + (z * z));
			max = Math.Max(max, radiusUnits);
		}
		// OBJ vertices are written in Hammer units at the default 30 units per metre.
		return max / MapOptions.BaseUnitsPerMeter;
	}

	private static (string ObjPath, TempDirectory Temp) ExportSingleTreeObj(double taggedHeight)
	{
		var temp = new TempDirectory();
		string xml = $$"""
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
			  <bounds minlat="0" minlon="0" maxlat="0.001" maxlon="0.001"/>
			  <node id="1" lat="0.0005" lon="0.0005">
			    <tag k="natural" v="tree"/><tag k="height" v="{{taggedHeight.ToString(CultureInfo.InvariantCulture)}}"/>
			  </node>
			</osm>
			""";
		OsmMap map = OsmReader.LoadXml(xml);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection);
		string objPath = temp.File("tree.obj");
		ObjExporter.Export(objPath, layout, new MapOptions());
		return (objPath, temp);
	}

	[Fact]
	public void ObjTree_CrownScalesWithTaggedHeight()
	{
		(string saplingPath, TempDirectory saplingTemp) = ExportSingleTreeObj(3);
		using (saplingTemp)
			Assert.Equal(0.81, ObjMaxRadiusMeters(saplingPath), precision: 1);

		(string maturePath, TempDirectory matureTemp) = ExportSingleTreeObj(24);
		using (matureTemp)
			Assert.Equal(6.48, ObjMaxRadiusMeters(maturePath), precision: 1);
	}
}
