namespace Osm2ValveMaps.Core;

/// <summary>Wavefront OBJ + MTL exporter (Y-up, metres scaled by the map scale).</summary>
public static class ObjExporter
{
	public sealed record ObjExportResult(int Vertices, int Faces, int Buildings);

	public static ObjExportResult Export(
		string objPath,
		MapLayout layout,
		MapOptions options,
		CancellationToken cancellationToken = default,
		string? contentBaseName = null)
	{
		cancellationToken.ThrowIfCancellationRequested();
		ArgumentNullException.ThrowIfNull(layout);
		ArgumentNullException.ThrowIfNull(options);
		options.Validate();

		double unitsPerMeter = options.UnitsPerMeter;
		string mtlPath = Path.ChangeExtension(objPath, ".mtl");
		string materialLibrary = (contentBaseName ?? Path.GetFileNameWithoutExtension(objPath)) + ".mtl";
		string objectName = contentBaseName ?? Path.GetFileNameWithoutExtension(objPath);

		using (StreamWriter mtl = ExportHelpers.CreateWriter(mtlPath))
		{
			mtl.Write("newmtl roof_mat\n");
			mtl.Write("Ka 0.2 0.2 0.2\nKd 0.72 0.72 0.72\nKs 0 0 0\nNs 10\nd 1\nillum 1\n\n");
			mtl.Write("newmtl wall_mat\n");
			mtl.Write("Ka 0.2 0.2 0.2\nKd 0.78 0.72 0.64\nKs 0 0 0\nNs 10\nd 1\nillum 1\n");
		}

		using StreamWriter sw = ExportHelpers.CreateWriter(objPath);
		sw.Write($"mtllib {materialLibrary}\n");
		sw.Write($"o {objectName}\n\n");

		long vertexCount = 0;
		int faceCount = 0;

		foreach (PlacedBuilding building in layout.Buildings)
		{
			cancellationToken.ThrowIfCancellationRequested();
			var extent = BuildingVerticalExtent.Resolve(building.Height, building.MinHeight);
			double bottomMeters = extent.BottomMeters;
			double topMeters = extent.TopMeters;

			// Flat roof: reverse the counter-clockwise X/Z order so the face normal points +Y.
			sw.Write("usemtl roof_mat\ns off\n");
			foreach (Polygon part in building.Parts)
			{
				long first = vertexCount + 1;
				for (int k = part.Count - 1; k >= 0; k--)
				{
					Vec3 vertex = ExportHelpers.ToObjCoordinates(part.At(k), topMeters, unitsPerMeter);
					sw.Write($"v {vertex}\n");
					vertexCount++;
				}
				WriteFace(sw, first, part.Count);
				faceCount++;
			}

			// Bottom at min_height (or ground level): counter-clockwise X/Z order gives a downward normal.
			foreach (Polygon part in building.Parts)
			{
				long first = vertexCount + 1;
				for (int k = 0; k < part.Count; k++)
				{
					Vec3 vertex = ExportHelpers.ToObjCoordinates(part.At(k), bottomMeters, unitsPerMeter);
					sw.Write($"v {vertex}\n");
					vertexCount++;
				}
				WriteFace(sw, first, part.Count);
				faceCount++;
			}

			// Walls follow the original footprint ring; the vertex order faces outward.
			sw.Write("usemtl wall_mat\ns off\n");
			Polygon footprint = building.Footprint;
			for (int j = 0; j < footprint.Count; j++)
			{
				Vec3 a = footprint.At(j);
				Vec3 b = footprint.At(j + 1);
				long first = vertexCount + 1;
				sw.Write($"v {ExportHelpers.ToObjCoordinates(a, topMeters, unitsPerMeter)}\n");
				sw.Write($"v {ExportHelpers.ToObjCoordinates(b, topMeters, unitsPerMeter)}\n");
				sw.Write($"v {ExportHelpers.ToObjCoordinates(b, bottomMeters, unitsPerMeter)}\n");
				sw.Write($"v {ExportHelpers.ToObjCoordinates(a, bottomMeters, unitsPerMeter)}\n");
				vertexCount += 4;
				sw.Write($"f {first} {first + 1} {first + 2} {first + 3}\n");
				faceCount++;
			}

			sw.Write("\n");
		}

		return new ObjExportResult((int)Math.Min(vertexCount, int.MaxValue), faceCount, layout.Buildings.Count);
	}

	// Roads and vegetation export methods would be added here for OBJ format
	// Currently not implemented as OBJ is primarily for building visualization

	private static void WriteFace(StreamWriter sw, long first, int count)
	{
		sw.Write("f");
		for (int i = 0; i < count; i++)
			sw.Write($" {first + i}");
		sw.Write("\n");
	}
}
