using System.Globalization;
using System.Text.RegularExpressions;

using Osm2ValveMaps.Core;
using Osm2ValveMaps.Cli;

namespace Osm2ValveMaps.Tests;

public class ExporterTests
{
	private static readonly Regex PlanePointRegex = new(
		"""\(\s*([-+0-9.eE]+)\s+([-+0-9.eE]+)\s+([-+0-9.eE]+)\s*\)""",
		RegexOptions.Compiled | RegexOptions.CultureInvariant);

	[Fact]
	public void ExportHelpers_KeepsOsmNorthOnPositiveY()
	{
		Vec3 map = ExportHelpers.ToMapCoordinates(new Vec3(1, 0, 2), 3, 30);

		Assert.Equal(30, map.X, 6);
		Assert.Equal(60, map.Y, 6);
		Assert.Equal(90, map.Z, 6);
	}

	[Fact]
	public void ObjExporter_WritesOutwardFacesWithRelativeMaterialLibrary()
	{
		using var temp = new TempDirectory();
		string objPath = temp.File("building.obj");
		MapLayout layout = TestHelpers.SimpleLayout(height: 10, minHeight: 4);
		var options = new MapOptions { Target = MapTarget.Hl2 };

		ObjExporter.ObjExportResult result = ObjExporter.Export(objPath, layout, options);

		Assert.Equal(24, result.Vertices);
		Assert.Equal(6, result.Faces);
		Assert.Equal(1, result.Buildings);
		Assert.True(File.Exists(temp.File("building.mtl")));
		string obj = File.ReadAllText(objPath);
		string mtl = File.ReadAllText(temp.File("building.mtl"));
		Assert.StartsWith("mtllib building.mtl\n", obj);
		Assert.Contains("o building\n", obj);
		Assert.Contains("newmtl roof_mat", mtl);
		Assert.Contains("newmtl wall_mat", mtl);

		var vertices = new List<Vec3>();
		var faces = new List<(string Material, int[] Indices)>();
		string material = string.Empty;
		foreach (string rawLine in obj.Split('\n'))
		{
			string line = rawLine.Trim();
			if (line.StartsWith("usemtl ", StringComparison.Ordinal))
			{
				material = line["usemtl ".Length..];
			}
			else if (line.StartsWith("v ", StringComparison.Ordinal))
			{
				double[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1..]
					.Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray();
				vertices.Add(new Vec3(parts[0], parts[1], parts[2]));
			}
			else if (line.StartsWith("f ", StringComparison.Ordinal))
			{
				int[] indices = line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1..]
					.Select(value => int.Parse(value, CultureInfo.InvariantCulture) - 1).ToArray();
				faces.Add((material, indices));
			}
		}

		Assert.Equal(24, vertices.Count);
		Assert.Equal(6, faces.Count);
		var roofAndBottom = faces.Where(face => face.Material == "roof_mat").ToList();
		Assert.Equal(2, roofAndBottom.Count);

		foreach ((string faceMaterial, int[] indices) in faces)
		{
			Vec3 a = vertices[indices[0]];
			Vec3 b = vertices[indices[1]];
			Vec3 c = vertices[indices[2]];
			Vec3 normal = Cross(b - a, c - a);
			double centerX = indices.Average(index => vertices[index].X);
			double centerZ = indices.Average(index => vertices[index].Z);

			if (Math.Abs(normal.Y) > 1e-9)
			{
				// Horizontal face: +Y roof at height 300, or -Y underside at min_height 120.
				if (normal.Y > 0)
				{
					Assert.Equal("roof_mat", faceMaterial);
					Assert.All(indices, index => Assert.Equal(10 * options.UnitsPerMeter, vertices[index].Y, 6));
				}
				else
				{
					Assert.Equal("roof_mat", faceMaterial);
					Assert.All(indices, index => Assert.Equal(4 * options.UnitsPerMeter, vertices[index].Y, 6));
				}
			}
			else
			{
				Assert.Equal("wall_mat", faceMaterial);
				// Walls point away from the building centre at (150, 150).
				Assert.True(normal.X * (centerX - 5 * options.UnitsPerMeter) + normal.Z * (centerZ - 5 * options.UnitsPerMeter) > 0, "Wall normal should face outward.");
			}
		}

		int roofFaces = faces.Count(face =>
		{
			Vec3 normal = Cross(vertices[face.Indices[1]] - vertices[face.Indices[0]], vertices[face.Indices[2]] - vertices[face.Indices[0]]);
			return normal.Y > 0;
		});
		int bottomFaces = faces.Count(face =>
		{
			Vec3 normal = Cross(vertices[face.Indices[1]] - vertices[face.Indices[0]], vertices[face.Indices[2]] - vertices[face.Indices[0]]);
			return normal.Y < 0;
		});
		Assert.Equal(1, roofFaces);
		Assert.Equal(1, bottomFaces);
	}

	[Fact]
	public void ObjExporter_HonorsScale()
	{
		using var temp = new TempDirectory();
		MapLayout layout = TestHelpers.SimpleLayout();
		var options = new MapOptions { Scale = 2.0, Target = MapTarget.Hl2 };

		ObjExporter.Export(temp.File("scaled.obj"), layout, options);

		string obj = File.ReadAllText(temp.File("scaled.obj"));
		Assert.Contains("v 0 1049.8 0\n", obj); // 10 m × Source HU/m × user multiplier
		Assert.Contains("v 0 0 0\n", obj); // bottom vertex at the origin
	}

	[Fact]
	public void MapExporter_Hl1_WritesValidBrushesEntitiesAndTextures()
	{
		using var temp = new TempDirectory();
		string path = temp.File("building.map");
		MapLayout layout = TestHelpers.SimpleLayout(height: 10, minHeight: 4);
		var options = new MapOptions { Target = MapTarget.Hl1, Wad = "halflife.wad" };

		MapExporter.MapExportResult result = MapExporter.Export(path, layout, options);

		Assert.Equal(7, result.Brushes); // one building brush + six shell brushes
		Assert.Equal(2, result.Entities);
		Assert.Equal(42, result.PlaneDefinitions); // six building faces plus six six-sided shell brushes
		Assert.Equal(0, result.DiscardedDegenerateParts);
		string map = File.ReadAllText(path);
		Assert.StartsWith("// Game: Half-Life\n// Format: Valve\n", map);
		Assert.Contains("\"wad\" \"halflife.wad\"", map);
		Assert.Contains("\"classname\" \"worldspawn\"", map);
		Assert.Contains("\"mapversion\" \"220\"", map);
		Assert.Contains("\"skyname\" \"sky_day01_01\"", map);
		Assert.Contains("\"classname\" \"light_environment\"", map);
		Assert.Contains("\"classname\" \"info_player_start\"", map);
		Assert.DoesNotContain("info_player_deathmatch", map);
		foreach (string texture in new[] { "OUT_WALL1A", "OUT_ROOF4", "C1A0_LABFLRB", "OUT_GRAVEL", "SKY" })
			Assert.Contains(" " + texture + " ", map);

		List<Vec3> points = ParsePlanePoints(map);
		Assert.NotEmpty(points);
		Assert.All(points, point =>
		{
			Assert.True(Math.Abs(point.X) <= 4096);
			Assert.True(Math.Abs(point.Y) <= 4096);
			Assert.True(Math.Abs(point.Z) <= 4096);
		});
		Assert.Contains(points, point => Math.Abs(point.Z - 10 * MapOptions.GoldSrcUnitsPerMeter) < 1e-6);
		Assert.Contains(points, point => Math.Abs(point.Z - 4 * MapOptions.GoldSrcUnitsPerMeter) < 1e-6);
		Assert.DoesNotContain(points, point => point.Z > 10 * MapOptions.GoldSrcUnitsPerMeter + 192 + 1e-6);
		Assert.Equal(36.0, GetSpawnOriginZ(map));
	}

	[Theory]
	[InlineData(1.0)]
	[InlineData(0.1)]
	public void MapExporter_RemovesBoundaryVerticesBelowGoldSrcPrecisionThreshold(double scale)
	{
		using var temp = new TempDirectory();
		string path = temp.File("nearly-collinear.map");
		var footprint = new Polygon(new[]
		{
			new Vec3(0, 0, 0),
			new Vec3(10, 0, 0),
			new Vec3(10, 0, 10),
			new Vec3(5, 0, 10.001),
			new Vec3(0, 0, 10)
		}).EnsureCcw();
		var building = new OsmBuilding(1, new long[] { 1, 2, 3, 4, 5 }, 10, 0, 0, false);
		MapLayout layout = TestHelpers.Layout(new PlacedBuilding(building, footprint, new[] { footprint }));

		MapExporter.Export(path, layout, new MapOptions { Target = MapTarget.Sven, Scale = scale });

		string map = File.ReadAllText(path);
		int wallFaces = map.Split(" OUT_WALL1A ", StringSplitOptions.None).Length - 1;
		Assert.Equal(4, wallFaces);
	}

	[Theory]
	[InlineData(1.0)]
	[InlineData(0.1)]
	public void MapExporter_PreservesBoundaryVertexAboveCsgSafetyThreshold(double scale)
	{
		using var temp = new TempDirectory();
		string path = temp.File("preserved-corner.map");
		var footprint = new Polygon(new[]
		{
			new Vec3(0, 0, 0),
			new Vec3(10, 0, 0),
			new Vec3(10, 0, 10),
			new Vec3(5, 0, 10.2),
			new Vec3(0, 0, 10)
		}).EnsureCcw();
		var building = new OsmBuilding(1, new long[] { 1, 2, 3, 4, 5 }, 10, 0, 0, false);
		MapLayout layout = TestHelpers.Layout(new PlacedBuilding(building, footprint, new[] { footprint }));

		MapExporter.MapExportResult result = MapExporter.Export(path, layout, new MapOptions { Target = MapTarget.Sven, Scale = scale });

		string map = File.ReadAllText(path);
		int wallFaces = map.Split(" OUT_WALL1A ", StringSplitOptions.None).Length - 1;
		Assert.Equal(5, wallFaces);
		Assert.Equal(43, result.PlaneDefinitions);
		Assert.Equal(0, result.DiscardedDegenerateParts);
	}

	[Fact]
	public void MapExporter_Cs16_UsesDeathmatchSpawnAndCounterStrikeHeader()
	{
		using var temp = new TempDirectory();
		string path = temp.File("building.map");
		MapLayout layout = TestHelpers.SimpleLayout();
		var options = new MapOptions { Target = MapTarget.Cs16 };

		MapExporter.Export(path, layout, options);

		string map = File.ReadAllText(path);
		Assert.StartsWith("// Game: Counter-Strike\n", map);
		Assert.Contains("\"classname\" \"info_player_deathmatch\"", map);
		Assert.DoesNotContain("\"classname\" \"info_player_start\"", map);
		Assert.Equal(36.0, GetSpawnOriginZ(map));
	}

	[Fact]
	public void MapExporter_Hl2Profile_AllowsSourceMaterialPathsAndFeetSpawnOrigin()
	{
		using var temp = new TempDirectory();
		string path = temp.File("building.map");
		MapLayout layout = TestHelpers.SimpleLayout();
		var options = new MapOptions { Target = MapTarget.Hl2 };

		MapExporter.Export(path, layout, options);

		string map = File.ReadAllText(path);
		Assert.StartsWith("// Game: Half-Life 2\n", map);
		Assert.Contains(" building_template/building_template007c ", map);
		Assert.Contains("\"classname\" \"info_player_start\"", map);
		Assert.Equal(1.0, GetSpawnOriginZ(map));
		Assert.All(ParsePlanePoints(map), point => Assert.True(Math.Abs(point.X) <= 16384 && Math.Abs(point.Z) <= 16384));
	}

	[Fact]
	public void MapExporter_UsesMaterialOverrides()
	{
		using var temp = new TempDirectory();
		string path = temp.File("building.map");
		MapLayout layout = TestHelpers.SimpleLayout();
		var options = new MapOptions
		{
			Target = MapTarget.Hl1,
			Materials = new MaterialOverrides { Wall = "MYWALL", Roof = "MYROOF", Ceiling = "MYFLOOR", Ground = "MYGROUND", Sky = "MYSKY" }
		};

		MapExporter.Export(path, layout, options);

		string map = File.ReadAllText(path);
		foreach (string texture in new[] { "MYWALL", "MYROOF", "MYFLOOR", "MYGROUND", "MYSKY" })
			Assert.Contains(" " + texture + " ", map);
	}

	[Fact]
	public void MapExporter_RejectsGoldSrcTextureNameLongerThan15Characters()
	{
		using var temp = new TempDirectory();
		string path = temp.File("building.map");
		MapLayout layout = TestHelpers.SimpleLayout();
		var options = new MapOptions
		{
			Target = MapTarget.Hl1,
			Materials = new MaterialOverrides { Wall = "THIS_NAME_IS_TOO_LONG" }
		};

		Assert.Throws<ArgumentException>(() => MapExporter.Export(path, layout, options));
		Assert.False(File.Exists(path));
	}

	[Fact]
	public void MapExporter_WorldLimitFailure_LeavesNoOutputFile()
	{
		using var temp = new TempDirectory();
		string path = temp.File("building.map");
		MapLayout layout = TestHelpers.SimpleLayout();
		var options = new MapOptions { Target = MapTarget.Hl1, Scale = 20 };

		MapLimitException error = Assert.Throws<MapLimitException>(() => MapExporter.Export(path, layout, options));

		Assert.Contains("±4096", error.Message);
		Assert.False(File.Exists(path));
	}

	[Fact]
	public void VmfExporter_Hl2_WritesUniqueIdsEntitiesAndSourceMaterials()
	{
		using var temp = new TempDirectory();
		string path = temp.File("building.vmf");
		MapLayout layout = TestHelpers.SimpleLayout(height: 10, minHeight: 4);
		var options = new MapOptions { Target = MapTarget.Hl2 };

		VmfExporter.VmfExportResult result = VmfExporter.Export(path, layout, options);

		Assert.Equal(7, result.Solids); // one building solid + six shell solids
		Assert.Equal(2, result.Entities);
		string vmf = File.ReadAllText(path);
		Assert.Contains("\"editorversion\" \"400\"", vmf);
		Assert.Contains("\"editorbuild\" \"8860\"", vmf);
		Assert.Contains("\"mapversion\" \"1\"", vmf);
		Assert.Contains("\"formatversion\" \"100\"", vmf);
		Assert.Contains("\"prefab\" \"0\"", vmf);
		Assert.DoesNotContain("\"prefab\" \"1\"", vmf);
		Assert.Contains("visgroups\n{\n}", vmf);
		Assert.Contains("viewsettings\n{", vmf);
		Assert.Contains("\"bSnapToGrid\" \"1\"", vmf);
		Assert.Contains("\"id\" \"1\"\n\"classname\" \"worldspawn\"\n\"mapversion\" \"1\"", vmf);
		Assert.Contains("\"skyname\" \"sky_day01_01\"", vmf);
		Assert.Contains("\"detailvbsp\" \"detail.vbsp\"", vmf);
		Assert.Contains("\"detailmaterial\" \"detail/detailsprites\"", vmf);
		Assert.Contains("\"classname\" \"light_environment\"", vmf);
		Assert.Contains("\"classname\" \"info_player_start\"", vmf);
		Assert.Contains("\"classname\" \"func_detail\"", vmf);
		Assert.Contains("\"material\" \"building_template/building_template007c\"", vmf);
		Assert.Contains("\"material\" \"building_template/roof_template001a\"", vmf);
		Assert.Contains("\"material\" \"concrete/concretefloor001a\"", vmf);
		Assert.Contains("\"material\" \"concrete/concretefloor005a\"", vmf);
		Assert.Contains("\"material\" \"tools/toolsskybox\"", vmf);

		List<long> ids = Regex.Matches(vmf, "\"id\" \"([0-9]+)\"").Select(match => long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
		Assert.Equal(11, ids.Count); // worldspawn + 7 solids + func_detail + 2 entities
		Assert.Equal(ids.Count, ids.Distinct().Count());

		List<Vec3> points = ParsePlanePoints(vmf);
		Assert.All(points, point =>
		{
			Assert.True(Math.Abs(point.X) <= 16384);
			Assert.True(Math.Abs(point.Y) <= 16384);
			Assert.True(Math.Abs(point.Z) <= 16384);
		});
		Assert.Contains(points, point => Math.Abs(point.Z - 10 * options.UnitsPerMeter) < 1e-6);
		Assert.Contains(points, point => Math.Abs(point.Z - 4 * options.UnitsPerMeter) < 1e-6);
		Assert.DoesNotContain(points, point => point.Z > 10 * options.UnitsPerMeter + 192 + 1e-6);
		Assert.Equal(1.0, GetSpawnOriginZ(vmf));
	}

	[Fact]
	public void VmfExporter_Cs16Profile_UsesDeathmatchSpawnGoldSrcTexturesAndCentredSpawn()
	{
		using var temp = new TempDirectory();
		string path = temp.File("building.vmf");
		MapLayout layout = TestHelpers.SimpleLayout();
		var options = new MapOptions { Target = MapTarget.Cs16 };

		VmfExporter.Export(path, layout, options);

		string vmf = File.ReadAllText(path);
		Assert.Contains("\"classname\" \"info_player_deathmatch\"", vmf);
		Assert.DoesNotContain("\"classname\" \"info_player_start\"", vmf);
		Assert.DoesNotContain("\"classname\" \"func_detail\"", vmf); // GoldSrc has no func_detail
		Assert.DoesNotContain("\"detailvbsp\"", vmf); // Source detail props only
		Assert.DoesNotContain("\"detailmaterial\"", vmf);
		Assert.Contains("\"material\" \"OUT_WALL1A\"", vmf);
		Assert.Contains("\"material\" \"SKY\"", vmf);
		Assert.Equal(36.0, GetSpawnOriginZ(vmf));
		Assert.All(ParsePlanePoints(vmf), point => Assert.True(Math.Abs(point.X) <= 4096 && Math.Abs(point.Z) <= 4096));
	}

	[Fact]
	public void VmfExporter_Hl1Profile_EnforcesGoldSrcWorldLimit()
	{
		using var temp = new TempDirectory();
		string path = temp.File("building.vmf");
		MapLayout layout = TestHelpers.SimpleLayout(maxX: 200, maxZ: 10);
		var options = new MapOptions { Target = MapTarget.Hl1 };

		MapLimitException error = Assert.Throws<MapLimitException>(() => VmfExporter.Export(path, layout, options));

		Assert.Contains("VMF (hl1)", error.Message);
		Assert.False(File.Exists(path));

		// The same building is fine under the default Source (hl2) bounds.
		VmfExporter.Export(path, layout, options.WithTarget(MapTarget.Hl2));
		Assert.True(File.Exists(path));
	}

	private static Vec3 Cross(Vec3 a, Vec3 b)
	{
		return new Vec3(
			a.Y * b.Z - a.Z * b.Y,
			a.Z * b.X - a.X * b.Z,
			a.X * b.Y - a.Y * b.X);
	}

	private static List<Vec3> ParsePlanePoints(string text)
	{
		var points = new List<Vec3>();
		foreach (Match match in PlanePointRegex.Matches(text))
		{
			points.Add(new Vec3(
				double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
				double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture),
				double.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture)));
		}
		return points;
	}

	private static double GetSpawnOriginZ(string text)
	{
		Match match = Regex.Match(text, "\"classname\" \"info_player_(?:start|deathmatch)\"\\s*\\n\\s*\"origin\" \"([^\"]+)\"");
		Assert.True(match.Success, "Spawn entity origin not found.");
		string[] parts = match.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		Assert.Equal(3, parts.Length);
		return double.Parse(parts[2], CultureInfo.InvariantCulture);
	}

	[Fact]
	public void MapExporter_DropsBrushesHiddenInsideAnotherSolidBrush()
	{
		// The same footprint twice (a duplicate OSM feature) and a small building inside a big one
		// are both invisible in the game, so neither should reach the file.
		using var temp = new TempDirectory();
		string path = temp.File("hidden.map");
		MapLayout layout = TestHelpers.Layout(
			TestHelpers.Building(0, 0, 20, 20),
			TestHelpers.Building(0, 0, 20, 20, id: 2),
			TestHelpers.Building(5, 5, 10, 10, 4, id: 3));
		var options = new MapOptions { Target = MapTarget.Hl1, Wad = "halflife.wad" };

		MapExporter.MapExportResult result = MapExporter.Export(path, layout, options);

		Assert.Equal(2, result.HiddenBrushesRemoved);
		Assert.Equal(7, result.Brushes); // one visible building plus six shell brushes
		Assert.Equal(42, result.PlaneDefinitions);
		Assert.Equal(result.Brushes, MapExporter.CountSledgeSolids(path));
	}

	[Fact]
	public void MapExporter_KeepsBrushesThatStickOutOfTheirNeighbour()
	{
		// A low annexe pokes one metre past the tower's south wall, so it is visible and must stay.
		using var temp = new TempDirectory();
		MapLayout layout = TestHelpers.Layout(
			TestHelpers.Building(0, 0, 20, 20),
			TestHelpers.Building(0, -1, 10, 10, 4, id: 2));

		MapExporter.MapExportResult result = MapExporter.Export(
			temp.File("annexe.map"),
			layout,
			new MapOptions { Target = MapTarget.Hl1, Wad = "halflife.wad" });

		Assert.Equal(0, result.HiddenBrushesRemoved);
		Assert.Equal(8, result.Brushes);
	}

	[Fact]
	public void VmfExporter_IndoorPassageIncludesCeilingSlab()
	{
		using var temp = new TempDirectory();
		var options = new MapOptions { Target = MapTarget.Hl2 };
		var centerline = new[] { new Vec3(0, 0, 0), new Vec3(10, 0, 0) };
		var passage = new PlacedIndoorPassage(new OsmIndoorPassage(1, [1, 2], 3.0), centerline, 3.0);
		var empty = new MapLayout([], [], [], [], 0, 0, 0);
		var withPassage = new MapLayout([], [], [], [], 0, 0, 0, indoorPassages: [passage]);

		int baseSolids = VmfExporter.Export(temp.File("empty.vmf"), empty, options).Solids;
		int passageSolids = VmfExporter.Export(temp.File("passage.vmf"), withPassage, options).Solids;

		// Floor, two side walls and the ceiling slab.
		Assert.Equal(baseSolids + 4, passageSolids);
	}

	[Fact]
	public void VmfExporter_StreetTramOmitsBallastWhileRailKeepsIt()
	{
		using var temp = new TempDirectory();
		var options = new MapOptions { Target = MapTarget.Hl2 };
		var centerline = new[] { new Vec3(0, 0, 0), new Vec3(10, 0, 0) };
		var tram = new PlacedRailway(new OsmRailway(1, [1, 2], "tram", null, null, false), centerline, 1.435);
		var rail = new PlacedRailway(new OsmRailway(2, [1, 2], "rail", null, null, false), centerline, 1.435);
		var empty = new MapLayout([], [], [], [], 0, 0, 0);
		var tramLayout = new MapLayout([], [], [], [], 0, 0, 0, railways: [tram]);
		var railLayout = new MapLayout([], [], [], [], 0, 0, 0, railways: [rail]);

		int baseSolids = VmfExporter.Export(temp.File("empty.vmf"), empty, options).Solids;
		int tramSolids = VmfExporter.Export(temp.File("tram.vmf"), tramLayout, options).Solids;
		int railSolids = VmfExporter.Export(temp.File("rail.vmf"), railLayout, options).Solids;

		Assert.Equal(baseSolids + 2, tramSolids);
		Assert.Equal(baseSolids + 3, railSolids);
	}

	[Fact]
	public void VmfExporter_PointPropsFollowResolvedDirection()
	{
		using var temp = new TempDirectory();
		var options = new MapOptions { Target = MapTarget.Hl2 };
		var position = new Vec3(0, 0, 0);
		PlacedPoint Point(string? direction) => new(
			new OsmPointFeature(1, 1, OsmPointKind.TrafficSignals, OsmLayer.Nodes, null, direction),
			position);
		var north = new MapLayout([], [], [], [], 0, 0, 0, points: [Point("N")]);
		var east = new MapLayout([], [], [], [], 0, 0, 0, points: [Point("E")]);

		VmfExporter.Export(temp.File("north.vmf"), north, options);
		VmfExporter.Export(temp.File("east.vmf"), east, options);

		string northVmf = File.ReadAllText(temp.File("north.vmf"));
		string eastVmf = File.ReadAllText(temp.File("east.vmf"));
		Assert.NotEqual(northVmf, eastVmf);
	}
}
