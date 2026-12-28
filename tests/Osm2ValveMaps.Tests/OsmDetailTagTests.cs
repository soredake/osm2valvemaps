using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class OsmDetailTagTests
{
	[Fact]
	public void ParsesLaneDirectionsCyclewayKerbCrossingAndAreaTags()
	{
		const string xml = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
				<node id="1" lat="46.4800" lon="30.7200"/>
				<node id="2" lat="46.4800" lon="30.7210"/>
				<way id="10">
					<nd ref="1"/><nd ref="2"/>
					<tag k="highway" v="residential"/>
					<tag k="lanes:forward" v="2"/>
					<tag k="lanes:backward" v="1"/>
					<tag k="turn:lanes:forward" v="left|through"/>
					<tag k="cycleway:left" v="lane"/>
					<tag k="kerb" v="raised"/>
					<tag k="crossing:markings" v="zebra"/>
					<tag k="crossing:island" v="yes"/>
					<tag k="lane_markings" v="yes"/>
					<tag k="area:highway" v="footway"/>
				</way>
			</osm>
			""";

		OsmMap map = OsmReader.LoadXml(xml);
		OsmRoad road = Assert.Single(map.Roads);
		Assert.Equal(3, road.Lanes);
		Assert.Equal(2, road.LanesForward);
		Assert.Equal(1, road.LanesBackward);
		Assert.True(road.HasCyclewayLeft);
		Assert.False(road.HasCyclewayRight);
		Assert.Equal("raised", road.Kerb);
		Assert.Equal("zebra", road.CrossingMarkings);
		Assert.True(road.CrossingIsland);
		Assert.True(road.LaneMarkings);
		Assert.Equal("footway", road.AreaHighway);
	}

	[Fact]
	public void TurnLanesFallsBackForLaneCount()
	{
		const string xml = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
				<node id="1" lat="46.4800" lon="30.7200"/>
				<node id="2" lat="46.4800" lon="30.7210"/>
				<way id="10">
					<nd ref="1"/><nd ref="2"/>
					<tag k="highway" v="primary"/>
					<tag k="turn:lanes" v="left|through|right"/>
				</way>
			</osm>
			""";

		OsmMap map = OsmReader.LoadXml(xml);
		OsmRoad road = Assert.Single(map.Roads);
		Assert.Equal(3, road.Lanes);
	}

	[Fact]
	public void CrossingPointKeepsKerbAndIslandFlags()
	{
		const string xml = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
				<node id="1" lat="46.4800" lon="30.7200">
					<tag k="highway" v="crossing"/>
					<tag k="kerb" v="raised"/>
					<tag k="crossing:island" v="yes"/>
					<tag k="crossing:markings" v="zebra"/>
				</node>
			</osm>
			""";

		OsmMap map = OsmReader.LoadXml(xml);
		OsmPointFeature point = Assert.Single(map.PointFeatures);
		Assert.Equal(OsmPointKind.Crossing, point.Kind);
		Assert.Equal("raised", point.Kerb);
		Assert.True(point.CrossingIsland);
		Assert.Equal("zebra", point.CrossingMarkings);
	}
}
