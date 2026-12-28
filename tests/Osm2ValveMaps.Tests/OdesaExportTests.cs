using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

/// <summary>
/// Pins the Odessa export to known numbers. Every plane cut, shape change or new layer shows up
/// here as a failing count, so the size of the output cannot drift without a reviewer noticing.
/// The numbers match the tables in docs/VERIFICATION.md; update both together on purpose.
/// </summary>
public class OdesaExportTests
{
	private static readonly Dictionary<string, int> ExpectedFacesPerTexture = new(StringComparer.Ordinal)
	{
		["OUT_WALL1A"] = 6523,     // building walls, road/sidewalk sides, poles, signs
		["OUT_GALV1"] = 1608,      // rails
		["OUT_SHRB1"] = 1610,     // one crown cone per tree
		["OUT_ROOF4"] = 3124,     // roofs, pitched roof caps, signal heads, wire
		["TRRM_WOOD"] = 1610,      // tree trunks
		["C1A0_LABFLRB"] = 1370,  // building bottoms, zebra stripes, indoor slabs
		["OUT_GRAVEL"] = 734,      // ground patches, road and sidewalk undersides
		["OUT_WALL8"] = 258,      // barriers and fences
		["OUT_PAVE2"] = 159,      // road surfaces
		["OUT_PAVE1"] = 368,      // route ribbons and raised sidewalk tops
		["SKY"] = 30,              // six shell boxes
		["OUT_GRND1"] = 1,         // grass patch
	};

	[Fact]
	public void MapExport_KeepsTheKnownBrushAndPlaneCounts()
	{
		using var temp = new TempDirectory();
		string mapPath = temp.File("odesa.map");
		MapLayout layout = BuildOdesaLayout();

		MapExporter.MapExportResult result = MapExporter.Export(
			mapPath,
			layout,
			new MapOptions { Target = MapTarget.Sven });

		Assert.Equal(2720, result.Brushes);
		Assert.Equal(17395, result.PlaneDefinitions);
		Assert.Equal(68, result.HiddenBrushesRemoved);
		Assert.Equal(5, result.DiscardedDegenerateParts);
		Assert.Equal(result.Brushes, MapExporter.CountSledgeSolids(mapPath));

		Dictionary<string, int> faces = CountFacesPerTexture(mapPath);
		Assert.Equal(ExpectedFacesPerTexture.Count, faces.Count);
		foreach ((string texture, int expected) in ExpectedFacesPerTexture)
			Assert.True(expected == faces.GetValueOrDefault(texture), $"{texture}: expected {expected} faces, found {faces.GetValueOrDefault(texture)}");

		// The total must be the sum of the parts, so a new texture cannot slip in unseen.
		Assert.Equal(ExpectedFacesPerTexture.Values.Sum(), result.PlaneDefinitions);

		// --stats prints these, so they must agree with the file and with the totals.
		MapStats stats = Assert.IsType<MapStats>(result.Stats);
		Assert.Equal(result.Brushes, stats.Brushes);
		Assert.Equal(result.PlaneDefinitions, stats.Planes);
		Assert.Equal(result.Entities, stats.Entities);
		Assert.Equal(result.PlaneDefinitions, stats.Faces);
		Assert.Equal(faces.Count, stats.FacesPerTexture.Count);
		foreach ((string texture, int expected) in faces)
			Assert.Equal(expected, stats.FacesPerTexture[texture]);
		Assert.Contains(stats.Layers, layer => layer.Layer == "buildings" && layer.Brushes > 0);
		Assert.Contains(stats.Layers, layer => layer.Layer == "routes" && layer.Planes == 78);
	}

	[Fact]
	public void Odesa_ResolvesServiceSidewalkWidthAndBuildingYesHeight()
	{
		MapLayout layout = BuildOdesaLayout();

		Assert.Equal(1.5, RealisticDimensions.SidewalkWidthFor("service"));
		Assert.Equal(5.0, RealisticDimensions.DefaultRoadWidthMeters("service"));
		PlacedBuilding yes = layout.Buildings.First(building => building.Source.BuildingKind == "yes");
		Assert.True(yes.Height > 0, "building=yes must resolve to a positive height");
	}

	[Fact]
	public void Convert_Odesa_ReportsGoldSrcBudgetWarningWithTilingHint()
	{
		using var temp = new TempDirectory();
		var service = new ConversionService();
		LoadedMap map = service.Load(FindFixture());

		ConversionResult result = service.Convert(
			map,
			new ConversionRequest([new ConversionJob(ExportFormat.Map, new MapOptions { Target = MapTarget.Sven }, temp.File("odesa.map"))]));

		ConversionIssue warning = Assert.Single(result.Issues, issue =>
			issue.Severity == IssueSeverity.Warning && issue.Message.Contains("face-plane", StringComparison.Ordinal));
		Assert.Contains("--tile auto", warning.Message, StringComparison.Ordinal);
	}

	private static MapLayout BuildOdesaLayout()
	{
		string path = FindFixture();
		OsmMap map = OsmReader.LoadXml(File.ReadAllText(path));
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		return MapLayout.Build(map, projection);
	}

	private static string FindFixture()
	{
		DirectoryInfo? directory = new(AppContext.BaseDirectory);
		while (directory is not null)
		{
			string candidate = Path.Combine(directory.FullName, "testdata", "odesa.osm");
			if (File.Exists(candidate))
				return candidate;
			directory = directory.Parent;
		}

		throw new FileNotFoundException("testdata/odesa.osm is missing; it ships with the tests");
	}

	/// <summary>Counts face lines per texture in a written .map.</summary>
	private static Dictionary<string, int> CountFacesPerTexture(string path)
	{
		var counts = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (string line in File.ReadLines(path))
		{
			string text = line.Trim();
			if (!text.StartsWith('('))
				continue;
			int close = text.LastIndexOf(')');
			if (close < 0)
				continue;
			string[] parts = text[(close + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
			if (parts.Length == 0)
				continue;
			counts[parts[0]] = counts.GetValueOrDefault(parts[0]) + 1;
		}

		return counts;
	}
}
