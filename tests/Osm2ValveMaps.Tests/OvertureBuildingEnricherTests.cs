using System.Globalization;

using Osm2ValveMaps.Core;
using Osm2ValveMaps.Cli;

namespace Osm2ValveMaps.Tests;

public class OvertureBuildingEnricherTests
{
	private const string Bounds = """<bounds minlat="0" maxlat="0.0025" minlon="0" maxlon="0.0025"/>""";

	private const string SquareNodes = """
		<node id="1" lat="0" lon="0"/>
		<node id="2" lat="0" lon="0.0001"/>
		<node id="3" lat="0.0001" lon="0.0001"/>
		<node id="4" lat="0.0001" lon="0"/>
		""";

	private static string OsmWithBuilding(string tags)
	{
		return $"""
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
			  {Bounds}
			  {SquareNodes}
			  <way id="10">
			    <nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="1"/>
			    {tags}
			  </way>
			</osm>
			""";
	}

	private static string SquareRing(double minLon, double minLat, double maxLon, double maxLat)
	{
		return string.Create(CultureInfo.InvariantCulture,
			$"[[{minLon},{minLat}],[{maxLon},{minLat}],[{maxLon},{maxLat}],[{minLon},{maxLat}],[{minLon},{minLat}]]");
	}

	private static string SquareFeature(string? id, double minLon, double minLat, double maxLon, double maxLat, string propertiesJson)
	{
		string ring = SquareRing(minLon, minLat, maxLon, maxLat);
		return $"{{\"type\":\"Feature\"{(id is null ? "" : $",\"id\":\"{id}\"")},\"properties\":{propertiesJson},\"geometry\":{{\"type\":\"Polygon\",\"coordinates\":[{ring}]}}}}";
	}

	[Fact]
	public void ParseOvertureGeoJson_ReadsFeatureCollectionPropertiesAndHoles()
	{
		string hole = SquareRing(0.00002, 0.00002, 0.00004, 0.00004);
		string outer = SquareRing(0, 0, 0.0001, 0.0001);
		string json = "{\"type\":\"FeatureCollection\",\"features\":[{\"type\":\"Feature\",\"id\":\"b1\",\"properties\":{\"height\":15.5,\"min_height\":3,\"num_floors\":4,\"min_floor\":1,\"subtype\":\"apartments\"},\"geometry\":{\"type\":\"Polygon\",\"coordinates\":[" + outer + "," + hole + "]}}]}";

		var records = OvertureBuildingEnricher.ParseOvertureGeoJson(json);

		OvertureBuildingRecord record = Assert.Single(records);
		Assert.Equal("b1", record.Id);
		Assert.Equal(15.5, record.HeightMeters);
		Assert.Equal(3.0, record.MinHeightMeters);
		Assert.Equal(4.0, record.NumFloors);
		Assert.Equal(1.0, record.MinFloor);
		Assert.Equal("apartments", record.Subtype);
		Assert.NotNull(record.Coordinates);
		Assert.Equal(4, record.Coordinates!.Count);
		Assert.Equal((0.0001, 0.0), record.Coordinates[1]);
		Assert.NotNull(record.InnerRings);
		Assert.Single(record.InnerRings!);
		Assert.Equal(4, record.InnerRings![0].Count);
	}

	[Fact]
	public void ParseOvertureGeoJson_ReadsGeoJsonSeqAndSkipsMalformedLines()
	{
		string valid1 = SquareFeature("a", 0, 0, 0.0001, 0.0001, """{"height":8}""");
		string valid2 = SquareFeature("b", 0.001, 0.001, 0.0011, 0.0011, """{"num_floors":2}""");
		string text = string.Join("\n", valid1, "{not json", "{\"type\":\"Feature\",\"properties\":{},\"geometry\":{\"type\":\"Point\",\"coordinates\":[0,0]}}", valid2);

		var records = OvertureBuildingEnricher.ParseOvertureGeoJson(text);

		Assert.Equal(3, records.Count);
		Assert.Equal("a", records[0].Id);
		Assert.Equal(8.0, records[0].HeightMeters);
		Assert.Null(records[1].Coordinates); // Point geometry has no building footprint
		Assert.Equal("b", records[2].Id);
		Assert.Equal(2.0, records[2].NumFloors);
	}

	[Fact]
	public void ParseOvertureGeoJson_RejectsImplausibleValuesAndUsesClassFallback()
	{
		string ring = SquareRing(0, 0, 0.0001, 0.0001);
		string json = "{\"type\":\"FeatureCollection\",\"features\":[{\"type\":\"Feature\",\"id\":\"x\",\"properties\":{\"height\":20000,\"num_floors\":5000,\"min_height\":-1,\"min_floor\":2,\"class\":\"residential\"},\"geometry\":{\"type\":\"Polygon\",\"coordinates\":[" + ring + "]}}]}";

		OvertureBuildingRecord record = Assert.Single(OvertureBuildingEnricher.ParseOvertureGeoJson(json));

		Assert.Null(record.HeightMeters);
		Assert.Null(record.NumFloors);
		Assert.Null(record.MinHeightMeters);
		Assert.Equal(2.0, record.MinFloor);
		Assert.Equal("residential", record.Subtype);
	}

	[Fact]
	public void ParseOvertureGeoJson_EmptyOrInvalidInput_ReturnsNoRecords()
	{
		Assert.Empty(OvertureBuildingEnricher.ParseOvertureGeoJson(""));
		Assert.Empty(OvertureBuildingEnricher.ParseOvertureGeoJson("   "));
		Assert.Empty(OvertureBuildingEnricher.ParseOvertureGeoJson("not json at all"));
		Assert.Empty(OvertureBuildingEnricher.ParseOvertureGeoJson("""{"type":"FeatureCollection","features":[]}"""));
	}

	[Fact]
	public void EnrichMap_FillsMissingHeightFromOvertureHeight()
	{
		OsmMap map = OsmReader.LoadXml(OsmWithBuilding("""<tag k="building" v="yes"/>"""));
		OsmBuilding original = Assert.Single(map.Buildings);
		Assert.False(original.HasExplicitHeight);
		Assert.False(original.HasExplicitLevels);
		var records = new List<OvertureBuildingRecord>
		{
			new("rec", 21.5, null, null, null, "apartments", new[] { (0.0, 0.0), (0.0001, 0.0), (0.0001, 0.0001), (0.0, 0.0001) })
		};

		OsmMap enriched = OvertureBuildingEnricher.EnrichMap(map, records);

		OsmBuilding building = Assert.Single(enriched.Buildings);
		Assert.Equal(21.5, building.Height);
		Assert.Equal(OvertureBuildingEnricher.OvertureHeightSourceValue, building.HeightSource);
		Assert.Equal("apartments", building.BuildingKind);
		Assert.Same(original, Assert.Single(map.Buildings)); // source map not mutated
		Assert.Equal(21.5, building.Height);
	}

	[Fact]
	public void EnrichMap_PreservesExplicitOsmHeight_ButFillsMissingLevels()
	{
		OsmMap map = OsmReader.LoadXml(OsmWithBuilding("""<tag k="building" v="yes"/><tag k="height" v="10"/>"""));
		OsmBuilding original = Assert.Single(map.Buildings);
		Assert.True(original.HasExplicitHeight);
		Assert.False(original.HasExplicitLevels);
		var records = new List<OvertureBuildingRecord>
		{
			new("rec", 30.0, null, 8, null, null, new[] { (0.0, 0.0), (0.0001, 0.0), (0.0001, 0.0001), (0.0, 0.0001) })
		};

		OsmBuilding building = Assert.Single(OvertureBuildingEnricher.EnrichMap(map, records).Buildings);

		Assert.Equal(10.0, building.Height);
		Assert.Equal(8.0, building.Levels);
		Assert.Equal(OvertureBuildingEnricher.OvertureHeightSourceValue, building.HeightSource);
	}

	[Fact]
	public void EnrichMap_PreservesExplicitOsmHeightAndLevels()
	{
		OsmMap map = OsmReader.LoadXml(OsmWithBuilding("""<tag k="building" v="yes"/><tag k="height" v="12"/><tag k="building:levels" v="3"/>"""));
		var records = new List<OvertureBuildingRecord>
		{
			new("rec", 30.0, 5, 8, null, null, new[] { (0.0, 0.0), (0.0001, 0.0), (0.0001, 0.0001), (0.0, 0.0001) })
		};

		OsmMap enriched = OvertureBuildingEnricher.EnrichMap(map, records);

		Assert.Same(map, enriched);
		OsmBuilding building = Assert.Single(enriched.Buildings);
		Assert.Equal(12.0, building.Height);
		Assert.Equal(3.0, building.Levels);
		Assert.Null(building.HeightSource);
	}

	[Fact]
	public void EnrichMap_ExplicitLevelsWithDerivedHeight_UsesOvertureHeight()
	{
		OsmMap map = OsmReader.LoadXml(OsmWithBuilding("""<tag k="building" v="yes"/><tag k="building:levels" v="4"/>"""));
		OsmBuilding original = Assert.Single(map.Buildings);
		Assert.False(original.HasExplicitHeight);
		Assert.True(original.HasExplicitLevels);
		Assert.Equal(12.0, original.Height);
		var records = new List<OvertureBuildingRecord>
		{
			new("rec", 20.0, null, 9, null, null, new[] { (0.0, 0.0), (0.0001, 0.0), (0.0001, 0.0001), (0.0, 0.0001) })
		};

		OsmBuilding building = Assert.Single(OvertureBuildingEnricher.EnrichMap(map, records).Buildings);

		Assert.Equal(20.0, building.Height);
		Assert.Equal(4.0, building.Levels);
		Assert.Equal(OvertureBuildingEnricher.OvertureHeightSourceValue, building.HeightSource);
	}

	[Fact]
	public void EnrichMap_UsesNumFloorsAndMinFloorWhenHeightMissing()
	{
		OsmMap map = OsmReader.LoadXml(OsmWithBuilding("""<tag k="building" v="apartments"/>"""));
		var records = new List<OvertureBuildingRecord>
		{
			new("rec", null, null, 5, 1, "apartments", new[] { (0.0, 0.0), (0.0001, 0.0), (0.0001, 0.0001), (0.0, 0.0001) })
		};

		OsmBuilding building = Assert.Single(OvertureBuildingEnricher.EnrichMap(map, records).Buildings);

		Assert.Equal(15.0, building.Height); // 5 floors * 3 m
		Assert.Equal(5.0, building.Levels);
		Assert.Equal(3.0, building.MinHeight); // 1 min_floor * 3 m
		Assert.Equal(OvertureBuildingEnricher.OvertureHeightSourceValue, building.HeightSource);
	}

	[Fact]
	public void EnrichMap_AppliesMinHeightAndPreservesExplicitOsmMinHeight()
	{
		OsmMap map = OsmReader.LoadXml(OsmWithBuilding("""<tag k="building" v="yes"/><tag k="height" v="10"/><tag k="min_height" v="4.5"/>"""));
		var records = new List<OvertureBuildingRecord>
		{
			new("rec", 20.0, 8.0, null, null, null, new[] { (0.0, 0.0), (0.0001, 0.0), (0.0001, 0.0001), (0.0, 0.0001) })
		};

		OsmBuilding building = Assert.Single(OvertureBuildingEnricher.EnrichMap(map, records).Buildings);

		Assert.Equal(4.5, building.MinHeight); // explicit OSM min_height wins
		Assert.Equal(10.0, building.Height);
	}

	[Fact]
	public void EnrichMap_MatchesByPolygonContainmentWhenCentroidsAreFarApart()
	{
		OsmMap map = OsmReader.LoadXml(OsmWithBuilding("""<tag k="building" v="yes"/>"""));
		// Large Overture polygon whose centroid is ~0.0015 degrees from the small OSM building centroid.
		var records = new List<OvertureBuildingRecord>
		{
			new("big", 42.0, null, null, null, null, new[] { (0.0, 0.0), (0.003, 0.0), (0.003, 0.003), (0.0, 0.003) })
		};

		OsmBuilding building = Assert.Single(OvertureBuildingEnricher.EnrichMap(map, records).Buildings);

		Assert.Equal(42.0, building.Height);
		Assert.Equal(OvertureBuildingEnricher.OvertureHeightSourceValue, building.HeightSource);
	}

	[Fact]
	public void EnrichMap_AddsMissingFootprintsWhenEnabled()
	{
		OsmMap map = OsmReader.LoadXml(OsmWithBuilding("""<tag k="building" v="yes"/><tag k="height" v="10"/>"""));
		int originalNodeCount = map.Nodes.Count;
		double[] present = { 0.0, 0.0, 0.0001, 0.0, 0.0001, 0.0001, 0.0, 0.0001 };
		double[] missing = { 0.0018, 0.0018, 0.0019, 0.0018, 0.0019, 0.0019, 0.0018, 0.0019 };
		var records = new List<OvertureBuildingRecord>
		{
			new("present", 30.0, null, null, null, null, ToPoints(present)),
			new("missing", 18.0, 3.0, 4, null, "apartments", ToPoints(missing),
				new IReadOnlyList<(double Lon, double Lat)>[] { new[] { (0.00182, 0.00182), (0.00184, 0.00182), (0.00184, 0.00184), (0.00182, 0.00184) } })
		};

		OsmMap withoutAdding = OvertureBuildingEnricher.EnrichMap(map, records, addMissingFootprints: false);
		OsmBuilding existing = Assert.Single(withoutAdding.Buildings);
		Assert.Equal(10.0, existing.Height); // explicit OSM height preserved
		Assert.Equal(originalNodeCount, withoutAdding.Nodes.Count);

		OsmMap withAdding = OvertureBuildingEnricher.EnrichMap(map, records, addMissingFootprints: true);
		Assert.Equal(2, withAdding.Buildings.Count);
		OsmBuilding added = withAdding.Buildings[1];
		Assert.True(added.Id < 0);
		Assert.Equal("apartments", added.BuildingKind);
		Assert.Equal(18.0, added.Height);
		Assert.Equal(3.0, added.MinHeight);
		Assert.Equal(4.0, added.Levels);
		Assert.Equal(OvertureBuildingEnricher.OvertureHeightSourceValue, added.HeightSource);
		Assert.All(added.NodeIds, id => Assert.True(id < 0));
		Assert.All(added.NodeIds, id => Assert.True(withAdding.Nodes.ContainsKey(id)));
		Assert.Single(added.InnerNodeIds);
		Assert.Equal(originalNodeCount + 8, withAdding.Nodes.Count);
		Assert.Equal(originalNodeCount, map.Nodes.Count); // source map nodes not mutated
	}

	[Fact]
	public void EnrichMap_AddDoesNotDuplicateExplicitOsmBuildingInsideLargeOverturePolygon()
	{
		OsmMap map = OsmReader.LoadXml(OsmWithBuilding("""<tag k="building" v="yes"/><tag k="height" v="10"/><tag k="building:levels" v="2"/>"""));
		var records = new List<OvertureBuildingRecord>
		{
			new("big", 50.0, null, null, null, null, new[] { (0.0, 0.0), (0.003, 0.0), (0.003, 0.003), (0.0, 0.003) })
		};

		OsmMap enriched = OvertureBuildingEnricher.EnrichMap(map, records, addMissingFootprints: true);

		OsmBuilding building = Assert.Single(enriched.Buildings);
		Assert.Equal(10, building.Id);
		Assert.Equal(10.0, building.Height);
	}

	[Fact]
	public void EnrichMap_NoRecordsOrNoMatches_ReturnsSameMap()
	{
		OsmMap map = OsmReader.LoadXml(OsmWithBuilding("""<tag k="building" v="yes"/>"""));

		Assert.Same(map, OvertureBuildingEnricher.EnrichMap(map, Array.Empty<OvertureBuildingRecord>()));
		Assert.Same(map, OvertureBuildingEnricher.EnrichMap(map, Array.Empty<OvertureBuildingRecord>(), addMissingFootprints: true));

		var farRecord = new List<OvertureBuildingRecord>
		{
			new("far", 30.0, null, null, null, null, new[] { (0.02, 0.02), (0.0201, 0.02), (0.0201, 0.0201), (0.02, 0.0201) })
		};
		Assert.Same(map, OvertureBuildingEnricher.EnrichMap(map, farRecord, addMissingFootprints: false));
	}

	[Fact]
	public void EnrichMap_AddedFootprintFallsBackToDefaultHeightWhenNoHeightData()
	{
		OsmMap map = OsmReader.LoadXml(OsmWithBuilding("""<tag k="building" v="yes"/>"""));
		var records = new List<OvertureBuildingRecord>
		{
			new("missing", null, null, null, null, "house", new[] { (0.002, 0.002), (0.0021, 0.002), (0.0021, 0.0021), (0.002, 0.0021) })
		};

		OsmMap enriched = OvertureBuildingEnricher.EnrichMap(map, records, addMissingFootprints: true);

		Assert.Equal(2, enriched.Buildings.Count);
		OsmBuilding added = enriched.Buildings[1];
		Assert.Equal(BuildingVerticalExtent.DefaultHeightMeters("house"), added.Height);
		Assert.Equal(1.0, added.Levels);
		Assert.Equal("house", added.BuildingKind);
		Assert.Equal(OvertureBuildingEnricher.OvertureHeightSourceValue, added.HeightSource);
	}

	[Fact]
	public void EnrichedMap_ProducesTallerPreviewThroughConversionService()
	{
		using var temp = new TempDirectory();
		string input = temp.File("building.osm");
		File.WriteAllText(input, OsmWithBuilding("""<tag k="building" v="yes"/>"""));
		var service = new ConversionService();
		LoadedMap loaded = service.Load(input);
		ConversionAnalysis before = service.Analyze(loaded, new MapOptions());
		double beforeTop = before.Preview.Buildings[0].TopUnits;

		var records = new List<OvertureBuildingRecord>
		{
			new("rec", 24.0, null, null, null, null, new[] { (0.0, 0.0), (0.0001, 0.0), (0.0001, 0.0001), (0.0, 0.0001) })
		};
		LoadedMap enriched = loaded.WithMap(OvertureBuildingEnricher.EnrichMap(loaded.Map, records));
		ConversionAnalysis after = service.Analyze(enriched, new MapOptions());

		Assert.Equal(24.0, enriched.Map.Buildings[0].Height);
		Assert.True(after.Preview.Buildings[0].TopUnits > beforeTop);
		Assert.Equal(24.0 * MapOptions.BaseUnitsPerMeter, after.Preview.Buildings[0].TopUnits, 3);
	}

	[Fact]
	public void Cli_OvertureOptionEnrichesAndAddsBuildings()
	{
		using var temp = new TempDirectory();
		string osm = temp.File("building.osm");
		File.WriteAllText(osm, OsmWithBuilding("""<tag k="building" v="yes"/>"""));
		string overture = temp.File("overture.geojson");
		string json = "{\"type\":\"FeatureCollection\",\"features\":[" + SquareFeature("present", 0, 0, 0.0001, 0.0001, "{\"height\":22}") + "," + SquareFeature("missing", 0.0018, 0.0018, 0.0019, 0.0019, "{\"height\":15}") + "]}";
		File.WriteAllText(overture, json);

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(osm, "--overture", overture, "--verbose");

		Assert.Equal(0, exitCode);
		Assert.Equal(string.Empty, stderr);
		Assert.Contains("Buildings: 2", stdout);
		Assert.True(File.Exists(temp.File("building.vmf")));
	}

	[Fact]
	public void Cli_NoOvertureBuildings_OnlyEnrichesExistingBuildings()
	{
		using var temp = new TempDirectory();
		string osm = temp.File("building.osm");
		File.WriteAllText(osm, OsmWithBuilding("""<tag k="building" v="yes"/>"""));
		string overture = temp.File("overture.geojson");
		string json = "{\"type\":\"FeatureCollection\",\"features\":[" + SquareFeature("present", 0, 0, 0.0001, 0.0001, "{\"height\":22}") + "," + SquareFeature("missing", 0.0018, 0.0018, 0.0019, 0.0019, "{\"height\":15}") + "]}";
		File.WriteAllText(overture, json);

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(osm, "--overture", overture, "--no-overture-buildings");

		Assert.Equal(0, exitCode);
		Assert.Equal(string.Empty, stderr);
		Assert.Contains("Buildings: 1", stdout);
	}

	[Fact]
	public void Cli_OvertureValidation_ReportsUsefulErrors()
	{
		using var temp = new TempDirectory();
		string osm = temp.File("building.osm");
		File.WriteAllText(osm, TestHelpers.SimpleOsm);

		AssertCliError(TestHelpers.RunCli(osm, "--overture"), "Option --overture requires a value.");
		AssertCliError(TestHelpers.RunCli(osm, "--overture-buildings"), "Option --overture-buildings requires a value.");
		AssertCliError(TestHelpers.RunCli(osm, "--overture-buildings", "maybe"), "Invalid --overture-buildings value 'maybe'. Expected true or false.");
		AssertCliError(TestHelpers.RunCli(osm, "--no-overture-buildings"), "--overture-buildings requires --overture <path>.");
		AssertCliError(TestHelpers.RunCli(osm, "--no-overture-buildings=yes"), "Option --no-overture-buildings does not take a value.");
		AssertCliError(TestHelpers.RunCli(osm, "--overture", temp.File("missing.geojson")), "Could not read Overture file");
	}

	private static void AssertCliError((int ExitCode, string Stdout, string Stderr) result, string expected)
	{
		Assert.NotEqual(0, result.ExitCode);
		Assert.Contains(expected, result.Stderr);
	}

	private static IReadOnlyList<(double Lon, double Lat)> ToPoints(double[] lonLatPairs)
	{
		var points = new List<(double Lon, double Lat)>();
		for (int i = 0; i < lonLatPairs.Length; i += 2)
			points.Add((lonLatPairs[i], lonLatPairs[i + 1]));
		return points;
	}
}
