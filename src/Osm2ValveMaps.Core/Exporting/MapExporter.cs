namespace Osm2ValveMaps.Core;

/// <summary>Valve 220 .map exporter for the selected target profile.</summary>
public static class MapExporter
{
	private const string Skyname = "sky_day01_01";
	private const double SourcePlayerSpawnHeight = 1.0; // Source player origin is at the feet.
	private const double GoldSrcPlayerSpawnHeight = 36.0; // GoldSrc player hull is centred on the origin.

	public sealed record MapExportResult(int Brushes, int Entities);

	public static MapExportResult Export(string path, MapLayout layout, MapOptions options, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		ArgumentNullException.ThrowIfNull(layout);
		ArgumentNullException.ThrowIfNull(options);
		options.Validate();

		TargetProfile profile = options.TargetProfile;
		MaterialPalette palette = MaterialPalette.ForProfile(profile, options.Materials);
		ShellGeometry shell = ShellGeometry.Compute(layout, options, profile, $".map ({profile.Name})");
		double unitsPerMeter = options.UnitsPerMeter;

		int brushCount = 0;
		using StreamWriter sw = ExportHelpers.CreateWriter(path);

		sw.Write($"// Game: {profile.GameTitle}\n");
		sw.Write("// Format: Valve\n\n{\n");
		sw.Write($"\"wad\" \"{options.Wad ?? string.Empty}\"\n");
		sw.Write("\"classname\" \"worldspawn\"\n");
		sw.Write("\"mapversion\" \"220\"\n");
		sw.Write($"\"skyname\" \"{Skyname}\"\n");

		foreach (PlacedBuilding building in layout.Buildings)
		{
			cancellationToken.ThrowIfCancellationRequested();
			double h1 = building.MinHeight * unitsPerMeter;
			double h2 = building.Height * unitsPerMeter;

			foreach (Polygon part in building.Parts)
			{
				sw.Write("\n{\n");
				brushCount++;

				for (int j = 0; j < part.Count; j++)
				{
					Vec3 a = part.At(j);
					Vec3 b = part.At(j + 1);
					Vec3 v1 = ExportHelpers.ToMapCoordinates(a, building.MinHeight, unitsPerMeter);
					Vec3 v2 = ExportHelpers.ToMapCoordinates(b, building.MinHeight, unitsPerMeter);
					Vec3 v3 = ExportHelpers.ToMapCoordinates(b, building.Height, unitsPerMeter);
					Vec3 uaxis = new Vec3(v2.X - v1.X, v2.Y - v1.Y, 0).Normalized();
					WriteFace(sw, v1, v2, v3, palette.Wall, uaxis, new Vec3(0, 0, -1));
				}

				// Top and bottom planes use fixed triangles on the horizontal planes z = h2 / h1.
				WriteFace(sw,
					new Vec3(0, 50, h2), new Vec3(50, 50, h2), new Vec3(50, 0, h2),
					palette.Roof, new Vec3(1, 0, 0), new Vec3(0, -1, 0));
				WriteFace(sw,
					new Vec3(0, 0, h1), new Vec3(50, 0, h1), new Vec3(50, 50, h1),
					palette.Ceiling, new Vec3(1, 0, 0), new Vec3(0, -1, 0));

				sw.Write("}\n");
			}
		}

		IReadOnlyList<(Vec3 Min, Vec3 Max)> boxes = shell.Boxes;
		for (int i = 0; i < boxes.Count; i++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			string material = i == 1 ? palette.Ground : palette.Sky;
			WriteBoxSolid(sw, boxes[i].Min, boxes[i].Max, material);
			brushCount++;
		}

		sw.Write("}\n"); // end world

		sw.Write("\n{\n");
		sw.Write("\"classname\" \"light_environment\"\n");
		sw.Write($"\"origin\" \"{shell.LightOrigin}\"\n");
		sw.Write("\"angles\" \"0 345 0\"\n");
		sw.Write("\"pitch\" \"-60\"\n");
		sw.Write("\"_light\" \"255 255 255 200\"\n");
		sw.Write("\"_ambient\" \"255 255 255 20\"\n");
		sw.Write("}\n");

		Vec3 spawn = shell.SpawnPlanPosition;
		double spawnHeight = profile.Family == EngineFamily.Source ? SourcePlayerSpawnHeight : GoldSrcPlayerSpawnHeight;
		sw.Write("\n{\n");
		sw.Write($"\"classname\" \"{profile.SpawnClass}\"\n");
		sw.Write($"\"origin\" \"{new Vec3(spawn.X, spawn.Y, spawnHeight)}\"\n");
		sw.Write("\"angles\" \"0 0 0\"\n");
		sw.Write("}\n");

		return new MapExportResult(brushCount, 2);
	}

	private static void WriteFace(StreamWriter sw, Vec3 v1, Vec3 v2, Vec3 v3, string material, Vec3 uaxis, Vec3 vaxis)
	{
		sw.Write($"( {v1} ) ( {v2} ) ( {v3} ) {material} ");
		sw.Write($"{ExportHelpers.TextureAxis(uaxis)} {ExportHelpers.TextureAxis(vaxis)} 0 1.0 1.0\n");
	}

	/// <summary>Writes an axis-aligned box as a six-sided GoldSrc brush using the established outward plane ordering.</summary>
	private static void WriteBoxSolid(StreamWriter sw, Vec3 bbmin, Vec3 bbmax, string material)
	{
		sw.Write("\n{\n");
		WriteBoxFace(sw, new Vec3(bbmin.X, bbmax.Y, bbmax.Z), bbmax, new Vec3(bbmax.X, bbmin.Y, bbmax.Z), new Vec3(0, -1, 0), material);
		WriteBoxFace(sw, new Vec3(bbmin.X, bbmax.Y, bbmax.Z), new Vec3(bbmin.X, bbmin.Y, bbmax.Z), bbmin, new Vec3(0, 0, -1), material);
		WriteBoxFace(sw, new Vec3(bbmax.X, bbmax.Y, bbmin.Z), new Vec3(bbmax.X, bbmin.Y, bbmin.Z), new Vec3(bbmax.X, bbmin.Y, bbmax.Z), new Vec3(0, 0, -1), material);
		WriteBoxFace(sw, bbmax, new Vec3(bbmin.X, bbmax.Y, bbmax.Z), new Vec3(bbmin.X, bbmax.Y, bbmin.Z), new Vec3(0, 0, -1), material);
		WriteBoxFace(sw, new Vec3(bbmax.X, bbmin.Y, bbmin.Z), bbmin, new Vec3(bbmin.X, bbmin.Y, bbmax.Z), new Vec3(0, 0, -1), material);
		WriteBoxFace(sw, new Vec3(bbmax.X, bbmin.Y, bbmin.Z), new Vec3(bbmax.X, bbmax.Y, bbmin.Z), new Vec3(bbmin.X, bbmax.Y, bbmin.Z), new Vec3(-1, 0, 0), material);
		sw.Write("}\n");
	}

	private static void WriteBoxFace(StreamWriter sw, Vec3 v1, Vec3 v2, Vec3 v3, Vec3 vaxis, string material)
	{
		Vec3 uaxis = new Vec3(v2.X - v1.X, v2.Y - v1.Y, 0).Normalized();
		WriteFace(sw, v1, v2, v3, material, uaxis, vaxis);
	}
}
