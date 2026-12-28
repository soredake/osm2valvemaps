using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class ResearchFeatureTests
{
	private const string RoofOsm = """
		<?xml version="1.0" encoding="UTF-8"?>
		<osm version="0.6">
			<bounds minlat="0" maxlat="0.001" minlon="0" maxlon="0.001"/>
			<node id="1" lat="0.0002" lon="0.0002"/>
			<node id="2" lat="0.0002" lon="0.0008"/>
			<node id="3" lat="0.0008" lon="0.0008"/>
			<node id="4" lat="0.0008" lon="0.0002"/>
			<way id="10">
				<nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="1"/>
				<tag k="building" v="yes"/><tag k="height" v="10"/>
				{0}
			</way>
		</osm>
		""";

	[Fact]
	public void RoofShape_AddsPitchedRoofBrush()
	{
		OsmMap flatMap = OsmReader.LoadXml(RoofOsm.Replace("{0}", string.Empty));
		OsmMap pitchedMap = OsmReader.LoadXml(RoofOsm.Replace("{0}", "<tag k=\"roof:shape\" v=\"pyramidal\"/><tag k=\"roof:height\" v=\"2.5\"/>"));

		OsmBuilding flatBuilding = Assert.Single(flatMap.Buildings);
		OsmBuilding pitchedBuilding = Assert.Single(pitchedMap.Buildings);
		Assert.Null(flatBuilding.RoofShape);
		Assert.Equal("pyramidal", pitchedBuilding.RoofShape);
		Assert.Equal(2.5, pitchedBuilding.RoofHeight ?? 0, 3);

		using var temp = new TempDirectory();
		var options = new MapOptions { Target = MapTarget.Hl1, Wad = "halflife.wad" };
		var projection = new MapProjection(flatMap.Bounds.CenterLat, flatMap.Bounds.CenterLon, 0);
		MapLayout flatLayout = MapLayout.Build(flatMap, projection);
		MapLayout pitchedLayout = MapLayout.Build(pitchedMap, projection);
		MapExporter.MapExportResult flatResult = MapExporter.Export(temp.File("flat.map"), flatLayout, options);
		MapExporter.MapExportResult pitchedResult = MapExporter.Export(temp.File("pitched.map"), pitchedLayout, options);

		Assert.Equal(flatResult.Brushes + 1, pitchedResult.Brushes);
		Assert.Equal(flatResult.PlaneDefinitions + 5, pitchedResult.PlaneDefinitions);

		string vmf = temp.File("pitched.vmf");
		VmfExporter.Export(vmf, pitchedLayout, options);
		Assert.Contains("\"material\" \"OUT_ROOF4\"", File.ReadAllText(vmf));
	}

	[Fact]
	public void WaterMultipolygon_CutsInnerRingAsIsland()
	{
		const string xml = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
				<bounds minlat="0" maxlat="0.001" minlon="0" maxlon="0.001"/>
				<node id="1" lat="0.0002" lon="0.0002"/>
				<node id="2" lat="0.0002" lon="0.0008"/>
				<node id="3" lat="0.0008" lon="0.0008"/>
				<node id="4" lat="0.0008" lon="0.0002"/>
				<node id="5" lat="0.0004" lon="0.0004"/>
				<node id="6" lat="0.0004" lon="0.0006"/>
				<node id="7" lat="0.0006" lon="0.0006"/>
				<node id="8" lat="0.0006" lon="0.0004"/>
				<way id="10"><nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="1"/></way>
				<way id="11"><nd ref="5"/><nd ref="6"/><nd ref="7"/><nd ref="8"/><nd ref="5"/></way>
				<relation id="20">
					<member type="way" ref="10" role="outer"/>
					<member type="way" ref="11" role="inner"/>
					<tag k="type" v="multipolygon"/>
					<tag k="natural" v="water"/>
				</relation>
			</osm>
			""";
		OsmMap map = OsmReader.LoadXml(xml);
		OsmWaterBody water = Assert.Single(map.WaterBodies);
		Assert.Single(water.InnerNodeIds);

		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection);
		PlacedWaterBody placed = Assert.Single(layout.WaterBodies);
		Assert.NotNull(placed.Footprint);
		Assert.True(placed.Footprint!.Count > 4, "The inner ring should be cut out via the bridged-hole seam.");
	}

	[Fact]
	public void RoadEmbankmentCuttingAndElevation_TagsAreParsedAndPlaced()
	{
		const string xml = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
				<bounds minlat="0" maxlat="0.001" minlon="0" maxlon="0.001"/>
				<node id="1" lat="0.0001" lon="0.0001"><tag k="ele" v="42.5"/></node>
				<node id="2" lat="0.0001" lon="0.0005"/>
				<node id="3" lat="0.0003" lon="0.0001"/>
				<node id="4" lat="0.0003" lon="0.0005"/>
				<node id="5" lat="0.0005" lon="0.0001"/>
				<node id="6" lat="0.0005" lon="0.0005"/>
				<way id="20">
					<nd ref="1"/><nd ref="2"/>
					<tag k="highway" v="residential"/><tag k="width" v="6"/><tag k="embankment" v="yes"/><tag k="height" v="2"/>
				</way>
				<way id="21">
					<nd ref="3"/><nd ref="4"/>
					<tag k="highway" v="residential"/><tag k="width" v="6"/><tag k="cutting" v="yes"/>
				</way>
				<way id="22">
					<nd ref="5"/><nd ref="6"/>
					<tag k="highway" v="residential"/><tag k="width" v="6"/><tag k="ele" v="12.5"/>
				</way>
			</osm>
			""";
		OsmMap map = OsmReader.LoadXml(xml);
		Assert.Equal(42.5, map.Nodes[1].ElevationMeters ?? 0, 3);

		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection);
		Assert.Equal(2.0, Assert.Single(layout.Roads, road => road.Source.Id == 20).VerticalOffsetMeters, 3);
		Assert.Equal(-RealisticDimensions.DefaultEmbankmentHeightMeters,
			Assert.Single(layout.Roads, road => road.Source.Id == 21).VerticalOffsetMeters, 3);
		Assert.Equal(12.5, Assert.Single(map.Roads, road => road.Id == 22).ElevationMeters ?? 0, 3);
	}
}
