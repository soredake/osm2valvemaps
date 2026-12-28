using Osm2ValveMaps.Core;
using Osm2ValveMaps.Cli;

namespace Osm2ValveMaps.Tests;

public class OsmReaderTests
{
	private const string Bounds = """<bounds minlat="0" maxlat="0.001" minlon="0" maxlon="0.001"/>""";

	private const string SquareNodes = """
		<node id="1" lat="0" lon="0"/>
		<node id="2" lat="0" lon="0.0001"/>
		<node id="3" lat="0.0001" lon="0.0001"/>
		<node id="4" lat="0.0001" lon="0"/>
		""";

	private static string Osm(string body, string version = "0.6")
	{
		return $"""<?xml version="1.0" encoding="UTF-8"?><osm version="{version}">{body}</osm>""";
	}

	private static string ClosedWay(long id, string tags)
	{
		return $"""<way id="{id}"><nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="1"/>{tags}</way>""";
	}

	[Fact]
	public void LoadXml_ReadsNodesBoundsAndBuildingTags()
	{
		string xml = Osm(Bounds + SquareNodes + ClosedWay(10,
			"""<tag k="building" v="yes"/><tag k="height" v="12 m"/><tag k="min_height" v="4.5"/><tag k="building:levels" v="3"/>"""));

		OsmMap map = OsmReader.LoadXml(xml);

		Assert.Equal("0.6", map.Version);
		Assert.Equal(4, map.Nodes.Count);
		Assert.False(map.BoundsDerivedFromNodes);
		Assert.Equal(0.0, map.Bounds.MinLat);
		Assert.Equal(0.001, map.Bounds.MaxLon);
		OsmBuilding building = Assert.Single(map.Buildings);
		Assert.Equal(10, building.Id);
		Assert.Equal(new long[] { 1, 2, 3, 4 }, building.NodeIds);
		Assert.Equal(12.0, building.Height);
		Assert.Equal(4.5, building.MinHeight);
		Assert.Equal(3.0, building.Levels);
		Assert.False(building.IsPart);
		Assert.Equal(0, map.SkippedBuildings);
		Assert.Empty(map.Warnings);
	}

	[Fact]
	public void LoadXml_UsesLevelsAndDefaultLevelHeightWhenHeightIsMissing()
	{
		string xml = Osm(Bounds + SquareNodes + ClosedWay(10, """<tag k="building" v="yes"/><tag k="building:levels" v="4"/>"""));

		OsmMap map = OsmReader.LoadXml(xml);

		OsmBuilding building = Assert.Single(map.Buildings);
		Assert.Equal(12.0, building.Height);
		Assert.Equal(0.0, building.MinHeight);
		Assert.Equal(4.0, building.Levels);
	}

	[Fact]
	public void LoadXml_UsesBuildingKindHeightWhenMeasurementsAreMissing()
	{
		string xml = Osm(Bounds + SquareNodes
			+ ClosedWay(10, """<tag k="building" v="apartments"/>""")
			+ ClosedWay(11, """<tag k="building" v="house"/>"""));

		OsmMap map = OsmReader.LoadXml(xml);

		Assert.Equal(15.0, map.Buildings.Single(building => building.Id == 10).Height);
		Assert.Equal(7.0, map.Buildings.Single(building => building.Id == 11).Height);
	}

	[Fact]
	public void LoadXml_KeepsTunnelHighwaysForUndergroundPlacement()
	{
		string xml = Osm(Bounds + SquareNodes
			+ """<way id="10"><nd ref="1"/><nd ref="2"/><tag k="highway" v="residential"/><tag k="tunnel" v="yes"/></way>""");

		OsmMap map = OsmReader.LoadXml(xml);

		Assert.True(Assert.Single(map.Roads).IsTunnel);
	}

	[Fact]
	public void LoadXml_ExplicitHeightWinsOverLevels()
	{
		string xml = Osm(Bounds + SquareNodes + ClosedWay(10,
			"""<tag k="building" v="yes"/><tag k="building:levels" v="2"/><tag k="height" v="15"/>"""));

		OsmBuilding building = Assert.Single(OsmReader.LoadXml(xml).Buildings);

		Assert.Equal(15.0, building.Height);
		Assert.Equal(2.0, building.Levels);
	}

	[Fact]
	public void LoadXml_BuildingNoIsExcluded_AndBuildingPartIsIncluded()
	{
		string xml = Osm(Bounds + SquareNodes
			+ ClosedWay(10, """<tag k="building" v="no"/>""")
			+ ClosedWay(11, """<tag k="building:part" v="yes"/><tag k="height" v="5"/>"""));

		OsmMap map = OsmReader.LoadXml(xml);

		OsmBuilding building = Assert.Single(map.Buildings);
		Assert.Equal(11, building.Id);
		Assert.True(building.IsPart);
		Assert.Equal(5.0, building.Height);
	}

	[Fact]
	public void LoadXml_ProhibitsDtdAndExternalEntities()
	{
		string xml = """
			<?xml version="1.0"?>
			<!DOCTYPE osm [<!ENTITY xxe SYSTEM "file:///c:/windows/win.ini">]>
			<osm version="0.6">&xxe;</osm>
			""";

		OsmFormatException error = Assert.Throws<OsmFormatException>(() => OsmReader.LoadXml(xml));
		Assert.Contains("Invalid OSM XML", error.Message);
	}

	[Theory]
	[InlineData("<notosm/>")]
	[InlineData("<osm version=\"0.6\"><bounds minlat=\"0\" maxlat=\"1\" minlon=\"0\" maxlon=\"1\"/></osm>")]
	[InlineData("")]
	public void LoadXml_RejectsInvalidOrEmptydocuments(string xml)
	{
		Assert.Throws<OsmFormatException>(() => OsmReader.LoadXml(xml));
	}

	[Fact]
	public void LoadXml_DerivesBoundsFromNodesWhenBoundsAreMissing()
	{
		string xml = Osm(SquareNodes + ClosedWay(10, """<tag k="building" v="yes"/>"""));

		OsmMap map = OsmReader.LoadXml(xml);

		Assert.True(map.BoundsDerivedFromNodes);
		Assert.Equal(0.0, map.Bounds.MinLat);
		Assert.Equal(0.0001, map.Bounds.MaxLat);
		Assert.Equal(0.0, map.Bounds.MinLon);
		Assert.Equal(0.0001, map.Bounds.MaxLon);
		Assert.Contains(map.Warnings, warning => warning.Contains("derived", StringComparison.OrdinalIgnoreCase));
	}

	[Fact]
	public void LoadXml_DerivesBoundsWhenBoundsElementIsInvalid()
	{
		string xml = Osm("""<bounds minlat="5" maxlat="1" minlon="0" maxlon="1"/>""" + SquareNodes
			+ ClosedWay(10, """<tag k="building" v="yes"/>"""));

		OsmMap map = OsmReader.LoadXml(xml);

		Assert.True(map.BoundsDerivedFromNodes);
		Assert.Equal(0.0001, map.Bounds.MaxLat);
	}

	[Fact]
	public void LoadXml_SkipsWayWithMissingNode()
	{
		string xml = Osm(Bounds + SquareNodes
			+ """<way id="10"><nd ref="1"/><nd ref="2"/><nd ref="99"/><nd ref="1"/><tag k="building" v="yes"/></way>""");

		OsmMap map = OsmReader.LoadXml(xml);

		Assert.Empty(map.Buildings);
		Assert.Equal(1, map.SkippedBuildings);
		Assert.Contains(map.Warnings, warning => warning.Contains("node 99 is missing"));
	}

	[Fact]
	public void LoadXml_SkipsWayWithFewerThanThreeNodes()
	{
		string xml = Osm(Bounds + SquareNodes
			+ """<way id="10"><nd ref="1"/><nd ref="2"/><nd ref="1"/><tag k="building" v="yes"/></way>""");

		OsmMap map = OsmReader.LoadXml(xml);

		Assert.Empty(map.Buildings);
		Assert.Equal(1, map.SkippedBuildings);
		Assert.Contains(map.Warnings, warning => warning.Contains("fewer than three"));
	}

	[Fact]
	public void LoadXml_AcceptsUnclosedRingWithWarning()
	{
		string xml = Osm(Bounds + SquareNodes
			+ """<way id="10"><nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><tag k="building" v="yes"/></way>""");

		OsmMap map = OsmReader.LoadXml(xml);

		OsmBuilding building = Assert.Single(map.Buildings);
		Assert.Equal(new long[] { 1, 2, 3, 4 }, building.NodeIds);
		Assert.Contains(map.Warnings, warning => warning.Contains("not explicitly closed"));
	}

	[Fact]
	public void LoadXml_ToleratesMalformedMeasurementTags()
	{
		string xml = Osm(Bounds + SquareNodes + ClosedWay(10,
			"""<tag k="building" v="yes"/><tag k="height" v="tall"/><tag k="min_height" v="abc"/><tag k="building:levels" v="many"/>"""));

		OsmBuilding building = Assert.Single(OsmReader.LoadXml(xml).Buildings);

		Assert.Equal(3.0, building.Height);
		Assert.Equal(0.0, building.MinHeight);
	}

	[Fact]
	public void LoadXml_ParsesImperialHeightAndClampsInvalidMinHeight()
	{
		string xml = Osm(Bounds + SquareNodes
			+ ClosedWay(10, """<tag k="building" v="yes"/><tag k="height" v="20 ft"/>""")
			+ ClosedWay(11, """<tag k="building" v="yes"/><tag k="height" v="10"/><tag k="min_height" v="12"/>"""));

		OsmMap map = OsmReader.LoadXml(xml);

		Assert.Equal(2, map.Buildings.Count);
		Assert.Equal(6.096, map.Buildings[0].Height, 6);
		Assert.Equal(0.0, map.Buildings[1].MinHeight);
		Assert.Contains(map.Warnings, warning => warning.Contains("min_height >= height"));
	}

	[Fact]
	public void LoadXml_BuildingRelation_ExtrudesPartsAndSkipsOutline()
	{
		string xml = Osm(Bounds + SquareNodes
			+ ClosedWay(1, """<tag k="building" v="yes"/>""")
			+ ClosedWay(2, """<tag k="building:part" v="yes"/><tag k="height" v="20"/>""")
			+ ClosedWay(3, """<tag k="building:part" v="yes"/><tag k="height" v="7"/>""")
			+ """
			  <relation id="100">
			    <member type="way" ref="1" role="outline"/>
			    <member type="way" ref="2" role="part"/>
			    <member type="way" ref="3" role="part"/>
			    <tag k="type" v="building"/>
			  </relation>
			  """);

		OsmMap map = OsmReader.LoadXml(xml);

		Assert.Equal(2, map.Buildings.Count);
		Assert.Equal(2, map.Buildings[0].Id);
		Assert.True(map.Buildings[0].IsPart);
		Assert.Equal(20.0, map.Buildings[0].Height);
		Assert.Equal(3, map.Buildings[1].Id);
		Assert.True(map.Buildings[1].IsPart);
		Assert.Equal(7.0, map.Buildings[1].Height);
		Assert.DoesNotContain(map.Buildings, building => building.Id == 1);
	}

	[Fact]
	public void LoadXml_BuildingRelationWithoutParts_KeepsOutline()
	{
		string xml = Osm(Bounds + SquareNodes
			+ ClosedWay(1, """<tag k="building" v="yes"/><tag k="height" v="8"/>""")
			+ """
			  <relation id="100">
			    <member type="way" ref="1" role="outline"/>
			    <tag k="type" v="building"/>
			  </relation>
			  """);

		OsmBuilding building = Assert.Single(OsmReader.LoadXml(xml).Buildings);

		Assert.Equal(1, building.Id);
		Assert.Equal(8.0, building.Height);
	}
}
