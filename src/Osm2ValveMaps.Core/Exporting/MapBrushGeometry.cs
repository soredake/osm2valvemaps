using System.Globalization;

namespace Osm2ValveMaps.Core;

/// <summary>One plane of a brush: points with <c>Normal · p &lt;= Distance</c> are inside.</summary>
public readonly record struct MapPlane(Vec3 Normal, double Distance)
{
	/// <summary>Signed distance from <paramref name="point"/> to the plane, positive outside.</summary>
	public double SideOf(Vec3 point) => (Normal.X * point.X) + (Normal.Y * point.Y) + (Normal.Z * point.Z) - Distance;
}

/// <summary>A world brush read back from a Valve 220 .map file.</summary>
public sealed record MapBrush(
	int Ordinal,
	int FirstLine,
	int LastLine,
	IReadOnlyList<string> FaceTextures,
	Vec3 Min,
	Vec3 Max,
	IReadOnlyList<MapPlane> Planes,
	IReadOnlyList<Vec3> Vertices)
{
	public int FaceCount => FaceTextures.Count;
}

/// <summary>Reads brushes back from a written .map and rebuilds their volume from the planes.</summary>
public static class MapBrushGeometry
{
	/// <summary>How far outside a plane a point may sit and still count as inside the brush (3 mm).</summary>
	public const double Epsilon = 0.1;

	/// <summary>Brushes of the worldspawn block. Entity brush blocks (gates, triggers) are skipped.</summary>
	public static IReadOnlyList<MapBrush> ReadWorldBrushes(string[] lines)
	{
		var brushes = new List<MapBrush>();
		int worldKey = Array.FindIndex(lines, line => line.Trim() == "\"classname\" \"worldspawn\"");
		int worldStart = worldKey < 0 ? -1 : Array.FindLastIndex(lines, worldKey, line => line.Trim() == "{");
		if (worldStart < 0)
			return brushes;

		var faceLines = new List<int>();
		int depth = 0;
		int brushStart = -1;
		int ordinal = -1;
		for (int i = worldStart; i < lines.Length; i++)
		{
			string text = lines[i].Trim();
			if (text == "{")
			{
				depth++;
				if (depth == 2)
				{
					brushStart = i;
					ordinal++;
					faceLines.Clear();
				}

				continue;
			}

			if (text == "}")
			{
				if (depth == 2 && brushStart >= 0)
				{
					MapBrush? brush = Build(lines, ordinal, brushStart, i, faceLines);
					if (brush is not null)
						brushes.Add(brush);
					brushStart = -1;
				}

				depth--;
				if (depth == 0)
					break; // end of worldspawn
				continue;
			}

			if (depth == 2 && text.StartsWith('('))
				faceLines.Add(i);
		}

		return brushes;
	}

	private static MapBrush? Build(string[] lines, int ordinal, int firstLine, int lastLine, List<int> faceLines)
	{
		if (faceLines.Count < 4)
			return null;

		var planes = new List<MapPlane>(faceLines.Count);
		var textures = new List<string>(faceLines.Count);
		foreach (int index in faceLines)
		{
			if (!TryParseFace(lines[index], out Vec3 a, out Vec3 b, out Vec3 c, out string texture))
				return null;

			// Valve 220 plane points are clockwise as seen from outside the brush, so the
			// outward normal is (c - a) x (b - a). Keeping this convention makes the half-space
			// test correct without relying on the orientation fallback below.
			var normal = new Vec3(
				((c.Y - a.Y) * (b.Z - a.Z)) - ((c.Z - a.Z) * (b.Y - a.Y)),
				((c.Z - a.Z) * (b.X - a.X)) - ((c.X - a.X) * (b.Z - a.Z)),
				((c.X - a.X) * (b.Y - a.Y)) - ((c.Y - a.Y) * (b.X - a.X)));
			double length = Math.Sqrt((normal.X * normal.X) + (normal.Y * normal.Y) + (normal.Z * normal.Z));
			if (length < 1e-9)
				return null;
			normal = new Vec3(normal.X / length, normal.Y / length, normal.Z / length);
			planes.Add(new MapPlane(normal, (normal.X * a.X) + (normal.Y * a.Y) + (normal.Z * a.Z)));
			textures.Add(texture);
		}

		// Face points may sit anywhere on their plane, so the brush volume comes from the half-spaces.
		List<Vec3> vertices = BrushVertices(planes);
		if (vertices.Count < 4)
		{
			// Older files used the opposite winding; keep reading them by flipping the planes.
			for (int i = 0; i < planes.Count; i++)
			{
				Vec3 normal = planes[i].Normal;
				planes[i] = new MapPlane(new Vec3(-normal.X, -normal.Y, -normal.Z), -planes[i].Distance);
			}
			vertices = BrushVertices(planes);
			if (vertices.Count < 4)
				return null;
		}

		var min = new Vec3(vertices.Min(vertex => vertex.X), vertices.Min(vertex => vertex.Y), vertices.Min(vertex => vertex.Z));
		var max = new Vec3(vertices.Max(vertex => vertex.X), vertices.Max(vertex => vertex.Y), vertices.Max(vertex => vertex.Z));
		return new MapBrush(ordinal, firstLine, lastLine, textures, min, max, planes, vertices);
	}

	/// <summary>Corners of the convex volume that all listed planes bound.</summary>
	public static List<Vec3> BrushVertices(IReadOnlyList<MapPlane> planes)
	{
		var vertices = new List<Vec3>();
		for (int i = 0; i < planes.Count; i++)
		{
			for (int j = i + 1; j < planes.Count; j++)
			{
				for (int k = j + 1; k < planes.Count; k++)
				{
					if (!TryIntersectPlanes(planes[i], planes[j], planes[k], out Vec3 point))
						continue;
					bool inside = true;
					foreach (MapPlane plane in planes)
					{
						if (plane.SideOf(point) > Epsilon)
						{
							inside = false;
							break;
						}
					}

					if (inside)
						vertices.Add(point);
				}
			}
		}

		return vertices;
	}

	public static bool TryIntersectPlanes(MapPlane first, MapPlane second, MapPlane third, out Vec3 point)
	{
		var a = first.Normal;
		var b = second.Normal;
		var c = third.Normal;
		var crossBC = new Vec3(
			(b.Y * c.Z) - (b.Z * c.Y),
			(b.Z * c.X) - (b.X * c.Z),
			(b.X * c.Y) - (b.Y * c.X));
		double determinant = (a.X * crossBC.X) + (a.Y * crossBC.Y) + (a.Z * crossBC.Z);
		if (Math.Abs(determinant) < 1e-9)
		{
			point = default;
			return false;
		}

		var crossCA = new Vec3(
			(c.Y * a.Z) - (c.Z * a.Y),
			(c.Z * a.X) - (c.X * a.Z),
			(c.X * a.Y) - (c.Y * a.X));
		var crossAB = new Vec3(
			(a.Y * b.Z) - (a.Z * b.Y),
			(a.Z * b.X) - (a.X * b.Z),
			(a.X * b.Y) - (a.Y * b.X));
		point = new Vec3(
			((first.Distance * crossBC.X) + (second.Distance * crossCA.X) + (third.Distance * crossAB.X)) / determinant,
			((first.Distance * crossBC.Y) + (second.Distance * crossCA.Y) + (third.Distance * crossAB.Y)) / determinant,
			((first.Distance * crossBC.Z) + (second.Distance * crossCA.Z) + (third.Distance * crossAB.Z)) / determinant);
		return double.IsFinite(point.X) && double.IsFinite(point.Y) && double.IsFinite(point.Z);
	}

	/// <summary>Reads the three plane points and the texture name of one face line.</summary>
	public static bool TryParseFace(string line, out Vec3 a, out Vec3 b, out Vec3 c, out string texture)
	{
		texture = string.Empty;
		Span<double> values = stackalloc double[9];
		int found = 0;
		int position = 0;
		int close = -1;
		while (found < 9)
		{
			int open = line.IndexOf('(', position);
			if (open < 0)
				break;
			close = line.IndexOf(')', open);
			if (close < 0)
				break;
			string[] parts = line[(open + 1)..close].Split(' ', StringSplitOptions.RemoveEmptyEntries);
			if (parts.Length != 3)
				break;
			bool parsed = true;
			foreach (string part in parts)
			{
				if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out values[found]))
				{
					parsed = false;
					break;
				}

				found++;
			}

			if (!parsed)
				break;
			position = close + 1;
		}

		if (found != 9 || close < 0)
		{
			a = default;
			b = default;
			c = default;
			return false;
		}

		string tail = line[(close + 1)..].Trim();
		int space = tail.IndexOf(' ');
		texture = space < 0 ? tail : tail[..space];
		a = new Vec3(values[0], values[1], values[2]);
		b = new Vec3(values[3], values[4], values[5]);
		c = new Vec3(values[6], values[7], values[8]);
		return true;
	}
}
