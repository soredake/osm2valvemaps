namespace Osm2ValveMaps.Core;

/// <summary>Valve Map Format (VMF, formatversion 100) exporter for Source Engine / Hammer++.</summary>
public static class VmfExporter
{
	private const int LightmapScale = 32;
	private const string Skyname = "sky_day01_01";
	private const double SourcePlayerSpawnHeight = 1.0; // Source player origin is at the feet.
	private const double GoldSrcPlayerSpawnHeight = 36.0; // GoldSrc player hull is centred on the origin.

	public sealed record VmfExportResult(int Solids, int Entities);

	public static VmfExportResult Export(string path, MapLayout layout, MapOptions options, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		ArgumentNullException.ThrowIfNull(layout);
		ArgumentNullException.ThrowIfNull(options);
		options.Validate();

		TargetProfile profile = options.TargetProfile;
		MaterialPalette palette = MaterialPalette.ForProfile(profile, options.Materials);
		ShellGeometry shell = ShellGeometry.Compute(layout, options, profile, $"VMF ({profile.Name})");
		double unitsPerMeter = options.UnitsPerMeter;

		long nextId = 2; // worldspawn uses id 1
		int solidCount = 0;

		using StreamWriter sw = ExportHelpers.CreateWriter(path);
		sw.Write("versioninfo\n{\n\"formatversion\" \"100\"\n\"prefab\" \"1\"\n}\n");
		sw.Write("world\n{\n");
		sw.Write("\"id\" \"1\"\n\"classname\" \"worldspawn\"\n\"skyname\" \"" + Skyname + "\"\n");

		foreach (PlacedBuilding building in layout.Buildings)
		{
			cancellationToken.ThrowIfCancellationRequested();
			double h1 = building.MinHeight * unitsPerMeter;
			double h2 = building.Height * unitsPerMeter;

			foreach (Polygon part in building.Parts)
			{
				sw.Write("solid\n{\n");
				sw.Write($"\t\"id\" \"{nextId++}\"\n");
				solidCount++;

				for (int j = 0; j < part.Count; j++)
				{
					Vec3 a = part.At(j);
					Vec3 b = part.At(j + 1);

					// Wall plane: two points at the bottom edge, one at the top of the next edge.
					Vec3 v1 = ExportHelpers.ToMapCoordinates(a, building.MinHeight, unitsPerMeter);
					Vec3 v2 = ExportHelpers.ToMapCoordinates(b, building.MinHeight, unitsPerMeter);
					Vec3 v3 = ExportHelpers.ToMapCoordinates(b, building.Height, unitsPerMeter);
					Vec3 uaxis = new Vec3(v2.X - v1.X, v2.Y - v1.Y, 0).Normalized();

					WriteBuildingSide(sw, v1, v2, v3, uaxis, palette.Wall);
				}

				// Top and bottom planes use fixed triangles on the horizontal planes z = h2 / h1.
				sw.Write("\tside\n\t{\n");
				sw.Write($"\t\t\"plane\" \"({new Vec3(0, 50, h2)}) ({new Vec3(50, 50, h2)}) ({new Vec3(50, 0, h2)})\"\n");
				sw.Write($"\t\t\"material\" \"{palette.Roof}\"\n");
				sw.Write("\t\t\"uaxis\" \"[1 0 0 0] 0.25\"\n");
				sw.Write("\t\t\"vaxis\" \"[0 -1 0 0] 0.25\"\n");
				sw.Write($"\t\t\"lightmapscale\" \"{LightmapScale}\"\n");
				sw.Write("\t}\n");

				sw.Write("\tside\n\t{\n");
				sw.Write($"\t\t\"plane\" \"({new Vec3(0, 0, h1)}) ({new Vec3(50, 0, h1)}) ({new Vec3(50, 50, h1)})\"\n");
				sw.Write($"\t\t\"material\" \"{palette.Ceiling}\"\n");
				sw.Write("\t\t\"uaxis\" \"[1 0 0 0] 0.25\"\n");
				sw.Write("\t\t\"vaxis\" \"[0 -1 0 0] 0.25\"\n");
				sw.Write($"\t\t\"lightmapscale\" \"{LightmapScale}\"\n");
				sw.Write("\t}\n");

				sw.Write("}\n");
			}
		}

		IReadOnlyList<(Vec3 Min, Vec3 Max)> boxes = shell.Boxes;
		for (int i = 0; i < boxes.Count; i++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			string material = i == 1 ? palette.Ground : palette.Sky;
			WriteBoxSolid(sw, nextId++, boxes[i].Min, boxes[i].Max, material);
			solidCount++;
		}

		sw.Write("}\n"); // end world

		long environmentId = nextId++;
		WriteEntity(sw, environmentId, new (string Key, string Value)[]
		{
			("classname", "light_environment"),
			("origin", shell.LightOrigin.ToString()),
			("angles", "0 345 0"),
			("pitch", "-60"),
			("SunSpreadAngle", "1"),
			("_ambient", "255 255 255 20"),
			("_ambientHDR", "-1 -1 -1 1"),
			("_AmbientScaleHDR", "1"),
			("_light", "255 255 255 200"),
			("_lightHDR", "-1 -1 -1 1"),
			("_lightscaleHDR", "1")
		});

		Vec3 spawn = shell.SpawnPlanPosition;
		double spawnHeight = profile.Family == EngineFamily.Source ? SourcePlayerSpawnHeight : GoldSrcPlayerSpawnHeight;
		WriteEntity(sw, nextId++, new (string Key, string Value)[]
		{
			("classname", profile.SpawnClass),
			("origin", new Vec3(spawn.X, spawn.Y, spawnHeight).ToString()),
			("angles", "0 0 0")
		});

		return new VmfExportResult(solidCount, 2);
	}

	private static void WriteBuildingSide(StreamWriter sw, Vec3 v1, Vec3 v2, Vec3 v3, Vec3 uaxis, string material)
	{
		sw.Write("\tside\n\t{\n");
		sw.Write($"\t\t\"plane\" \"({v1}) ({v2}) ({v3})\"\n");
		sw.Write($"\t\t\"material\" \"{material}\"\n");
		sw.Write($"\t\t\"uaxis\" \"[{Vec3.Format(uaxis.X)} {Vec3.Format(uaxis.Y)} 0 0] 0.25\"\n");
		sw.Write("\t\t\"vaxis\" \"[0 0 -1 0] 0.25\"\n");
		sw.Write($"\t\t\"lightmapscale\" \"{LightmapScale}\"\n");
		sw.Write("\t}\n");
	}

	private static void WriteEntity(StreamWriter sw, long id, IEnumerable<(string Key, string Value)> keys)
	{
		sw.Write("entity\n{\n");
		sw.Write($"\t\"id\" \"{id}\"\n");
		foreach ((string key, string value) in keys)
			sw.Write($"\t\"{key}\" \"{value}\"\n");
		sw.Write("}\n");
	}

	/// <summary>Writes an axis-aligned box as a six-sided VMF solid using the established outward plane ordering.</summary>
	private static void WriteBoxSolid(StreamWriter sw, long solidId, Vec3 bbmin, Vec3 bbmax, string material)
	{
		sw.Write("solid\n{\n");
		sw.Write($"\t\"id\" \"{solidId}\"\n");

		WriteBoxSide(sw, new Vec3(bbmin.X, bbmax.Y, bbmax.Z), bbmax, new Vec3(bbmax.X, bbmin.Y, bbmax.Z), new Vec3(0, -1, 0), material);
		WriteBoxSide(sw, new Vec3(bbmin.X, bbmax.Y, bbmax.Z), new Vec3(bbmin.X, bbmin.Y, bbmax.Z), bbmin, new Vec3(0, 0, -1), material);
		WriteBoxSide(sw, new Vec3(bbmax.X, bbmax.Y, bbmin.Z), new Vec3(bbmax.X, bbmin.Y, bbmin.Z), new Vec3(bbmax.X, bbmin.Y, bbmax.Z), new Vec3(0, 0, -1), material);
		WriteBoxSide(sw, bbmax, new Vec3(bbmin.X, bbmax.Y, bbmax.Z), new Vec3(bbmin.X, bbmax.Y, bbmin.Z), new Vec3(0, 0, -1), material);
		WriteBoxSide(sw, new Vec3(bbmax.X, bbmin.Y, bbmin.Z), bbmin, new Vec3(bbmin.X, bbmin.Y, bbmax.Z), new Vec3(0, 0, -1), material);
		WriteBoxSide(sw, new Vec3(bbmax.X, bbmin.Y, bbmin.Z), new Vec3(bbmax.X, bbmax.Y, bbmin.Z), new Vec3(bbmin.X, bbmax.Y, bbmin.Z), new Vec3(-1, 0, 0), material);

		sw.Write("}\n");
	}

	private static void WriteBoxSide(StreamWriter sw, Vec3 v1, Vec3 v2, Vec3 v3, Vec3 vaxis, string material)
	{
		Vec3 uaxis = new Vec3(v2.X - v1.X, v2.Y - v1.Y, 0).Normalized();

		sw.Write("\tside\n\t{\n");
		sw.Write($"\t\t\"plane\" \"({v1}) ({v2}) ({v3})\"\n");
		sw.Write($"\t\t\"material\" \"{material}\"\n");
		sw.Write($"\t\t\"uaxis\" \"[{Vec3.Format(uaxis.X)} {Vec3.Format(uaxis.Y)} 0 0] 0.25\"\n");
		sw.Write($"\t\t\"vaxis\" \"[{Vec3.Format(vaxis.X)} {Vec3.Format(vaxis.Y)} {Vec3.Format(vaxis.Z)} 0] 0.25\"\n");
		sw.Write($"\t\t\"lightmapscale\" \"{LightmapScale}\"\n");
		sw.Write("\t}\n");
	}
}
