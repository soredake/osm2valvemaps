using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class TerrainWaterTests
{
	[Fact]
	public void WaterSurface_LevelsProfileToMedian()
	{
		double[] leveled = WaterSurface.Level([10, 12, 14, 500]);

		Assert.All(leveled, h => Assert.Equal(13, h));
	}

	[Fact]
	public void WaterSurface_LeavesShortProfilesUnchanged()
	{
		double[] single = [7];
		Assert.Same(single, WaterSurface.Level(single));
		Assert.Empty(WaterSurface.Level([]));
	}

	[Fact]
	public void RoadJunctions_FindsCrossingRoadsAndIgnoresSharedEndpoint()
	{
		const string crossing = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
				<node id="1" lat="46.4800" lon="30.7200"/>
				<node id="2" lat="46.4800" lon="30.7210"/>
				<node id="3" lat="46.4795" lon="30.7205"/>
				<node id="4" lat="46.4805" lon="30.7205"/>
				<way id="10"><nd ref="1"/><nd ref="2"/><tag k="highway" v="residential"/></way>
				<way id="11"><nd ref="3"/><nd ref="4"/><tag k="highway" v="residential"/></way>
			</osm>
			""";
		OsmMap map = OsmReader.LoadXml(crossing);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection);
		RoadJunction junction = Assert.Single(RoadJunctions.Find(layout.Roads));
		Assert.True(junction.RadiusMeters >= 4.0);

		const string tee = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
				<node id="1" lat="46.4800" lon="30.7200"/>
				<node id="2" lat="46.4800" lon="30.7210"/>
				<node id="3" lat="46.4805" lon="30.7210"/>
				<way id="10"><nd ref="1"/><nd ref="2"/><tag k="highway" v="residential"/></way>
				<way id="11"><nd ref="2"/><nd ref="3"/><tag k="highway" v="residential"/></way>
			</osm>
			""";
		OsmMap map2 = OsmReader.LoadXml(tee);
		var projection2 = new MapProjection(map2.Bounds.CenterLat, map2.Bounds.CenterLon, 0);
		MapLayout layout2 = MapLayout.Build(map2, projection2);
		Assert.Empty(RoadJunctions.Find(layout2.Roads));
	}

	[Fact]
	public void RowHouses_DetectsAttachedBuildingsOnly()
	{
		const string xml = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
				<node id="1" lat="46.4800" lon="30.7200"/>
				<node id="2" lat="46.4800" lon="30.7205"/>
				<node id="3" lat="46.4805" lon="30.7205"/>
				<node id="4" lat="46.4805" lon="30.7200"/>
				<node id="5" lat="46.4800" lon="30.7205"/>
				<node id="6" lat="46.4800" lon="30.7210"/>
				<node id="7" lat="46.4805" lon="30.7210"/>
				<node id="8" lat="46.4805" lon="30.7205"/>
				<way id="10"><nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="1"/><tag k="building" v="house"/></way>
				<way id="11"><nd ref="5"/><nd ref="6"/><nd ref="7"/><nd ref="8"/><nd ref="5"/><tag k="building" v="house"/></way>
			</osm>
			""";
		OsmMap map = OsmReader.LoadXml(xml);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection);
		Assert.Single(RowHouses.FindSharedWalls(layout.Buildings));
	}

	[Fact]
	public void Building_LevelsOnLowestTerrainPointUnderFootprint()
	{
		const string xml = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
				<node id="1" lat="46.4800" lon="30.7200"><tag k="ele" v="10"/></node>
				<node id="2" lat="46.4800" lon="30.7205"><tag k="ele" v="30"/></node>
				<node id="3" lat="46.4805" lon="30.7205"><tag k="ele" v="20"/></node>
				<node id="4" lat="46.4805" lon="30.7200"><tag k="ele" v="25"/></node>
				<way id="10">
					<nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="1"/>
					<tag k="building" v="yes"/>
				</way>
			</osm>
			""";
		OsmMap map = OsmReader.LoadXml(xml);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection);

		PlacedBuilding building = Assert.Single(layout.Buildings);
		Assert.Equal(0.0, building.GroundHeightMeters, 3);
	}

	[Fact]
	public void Bridge_WithoutLayer_ClearsGroundByBridgeClearance()
	{
		const string xml = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
				<node id="1" lat="46.4800" lon="30.7200"/>
				<node id="2" lat="46.4805" lon="30.7200"/>
				<way id="10">
					<nd ref="1"/><nd ref="2"/>
					<tag k="highway" v="residential"/><tag k="bridge" v="yes"/>
				</way>
			</osm>
			""";
		OsmMap map = OsmReader.LoadXml(xml);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection);

		PlacedRoad road = Assert.Single(layout.Roads);
		Assert.Equal(RealisticDimensions.BridgeClearanceMeters, road.VerticalOffsetMeters, 3);
	}

	[Fact]
	public void TerrainElevation_RejectsOneAbsurdElevationOutlier()
	{
		var projection = new MapProjection(46.48, 30.72, 0);
		OsmNode[] nodes =
		[
			new OsmNode(1, 46.480, 30.720) { ElevationMeters = 10 },
			new OsmNode(2, 46.481, 30.721) { ElevationMeters = 11 },
			new OsmNode(3, 46.482, 30.722) { ElevationMeters = 12 },
			new OsmNode(4, 46.483, 30.723) { ElevationMeters = 5000 },
		];

		TerrainElevation terrain = TerrainElevation.FromNodes(nodes, projection);

		Assert.Equal(3, terrain.SampleCount);
		Assert.Equal(10, terrain.BaseHeightMeters);
		Assert.Equal(250, TerrainElevation.MaxOffsetMeters);
	}
}
