using Osm2ValveMaps.Core;
using Osm2ValveMaps.Core.Acquisition;

namespace Osm2ValveMaps.Tests;

public class OsmExtractCleanerTests
{
	// Bounds of the Odessa selection that produced the warning-heavy extract.
	private static readonly GeoSelection OdessaBounds = new(46.4840534, 46.4858267, 30.7331685, 30.7357695);

	private static string AssetPath(string name) => Path.Combine(AppContext.BaseDirectory, "Assets", name);

	private static string TempFile(string extension)
	{
		string directory = Path.Combine(Path.GetTempPath(), "osm2valvemaps-cleaner-test-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		return Path.Combine(directory, "cleaned" + extension);
	}

	[Fact]
	public void Clean_OdessaExtract_LoadsWithoutWarningsAndKeepsCompleteBuildings()
	{
		string rawPath = AssetPath("odessa-map.osm");
		OsmMap raw = OsmReader.LoadXml(File.ReadAllText(rawPath));
		Assert.NotEmpty(raw.Warnings);

		string output = TempFile(".osm");
		try
		{
			OsmExtractCleaner.Clean(rawPath, output, OdessaBounds);
			string xml = File.ReadAllText(output);
			OsmMap map = OsmReader.LoadXml(xml);

			Assert.Empty(map.Warnings);
			Assert.False(map.BoundsDerivedFromNodes);
			Assert.Equal(OdessaBounds.MinLat, map.Bounds.MinLat);
			Assert.Equal(OdessaBounds.MaxLat, map.Bounds.MaxLat);
			Assert.Equal(OdessaBounds.MinLon, map.Bounds.MinLon);
			Assert.Equal(OdessaBounds.MaxLon, map.Bounds.MaxLon);
			Assert.Equal(17, map.Buildings.Count);

			// The unfinished building and the multipolygon that depended on it are removed together.
			Assert.DoesNotContain("""<way id="160122346">""", xml);
			Assert.DoesNotContain("""<relation id="2181453">""", xml);
			Assert.Contains("<bounds ", xml);

			// A surviving street relation keeps only members that still exist in the extract.
			Assert.Contains("""<relation id="2460097">""", xml);
			Assert.DoesNotContain("""<member type="way" ref="160454448" role="house" />""", xml);

			List<OvertureBuildingRecord> records = OvertureBuildingEnricher.ParseOvertureGeoJson(
				File.ReadAllText(AssetPath("odessa-map.overture.geojson")));
			OsmMap enriched = OvertureBuildingEnricher.EnrichMap(map, records, addMissingFootprints: true);
			Assert.Empty(enriched.Warnings);
			Assert.True(enriched.Buildings.Count >= map.Buildings.Count);
		}
		finally
		{
			Directory.Delete(Path.GetDirectoryName(output)!, recursive: true);
		}
	}

	[Fact]
	public void Clean_RemovesIncompleteBuildingsAndDanglingMembers()
	{
		const string input = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
			  <node id="1" lat="0" lon="0"/>
			  <node id="2" lat="0" lon="0.001"/>
			  <node id="3" lat="0.001" lon="0.001"/>
			  <way id="10"><nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="1"/><tag k="building" v="yes"/></way>
			  <way id="11"><nd ref="1"/><nd ref="2"/><nd ref="4"/><tag k="building" v="yes"/></way>
			  <way id="20"><nd ref="1"/><nd ref="2"/><nd ref="4"/><tag k="highway" v="footway"/></way>
			  <relation id="100">
			    <member type="way" ref="11" role="outer"/>
			    <tag k="type" v="multipolygon"/>
			    <tag k="building" v="yes"/>
			  </relation>
			  <relation id="200">
			    <member type="way" ref="20" role="from"/>
			    <member type="node" ref="4" role="via"/>
			    <member type="node" ref="1" role="to"/>
			    <tag k="type" v="restriction"/>
			  </relation>
			</osm>
			""";
		var bounds = new GeoSelection(0, 0.002, 0, 0.002);
		string directory = Path.Combine(Path.GetTempPath(), "osm2valvemaps-cleaner-test-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		string inputPath = Path.Combine(directory, "input.osm");
		string outputPath = Path.Combine(directory, "output.osm");
		try
		{
			File.WriteAllText(inputPath, input);

			OsmExtractCleaner.Clean(inputPath, outputPath, bounds);

			string xml = File.ReadAllText(outputPath);
			OsmMap map = OsmReader.LoadXml(xml);
			Assert.Empty(map.Warnings);
			OsmBuilding building = Assert.Single(map.Buildings);
			Assert.Equal(10, building.Id);
			Assert.DoesNotContain("""<way id="11">""", xml);
			Assert.DoesNotContain("""<relation id="100">""", xml);
			Assert.DoesNotContain("ref=\"4\"", xml);
			Assert.Contains("""<way id="20"><nd ref="1" /><nd ref="2" /><tag k="highway" v="footway" /></way>""", xml);
			Assert.Contains("""<relation id="200">""", xml);
			Assert.Contains("<bounds minlat=\"0\" minlon=\"0\" maxlat=\"0.002\" maxlon=\"0.002\" />", xml);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}
}
