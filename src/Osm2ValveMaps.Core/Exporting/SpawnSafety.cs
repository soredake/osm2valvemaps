using System.Text;

namespace Osm2ValveMaps.Core;

/// <summary>
/// Moves the player spawn off solid world geometry. A spawn inside a brush kills or traps
/// the player as soon as the map loads, and a tiled run hides the bad tile among the good
/// ones. The check runs on the written file, so it sees the brushes the compiler will.
/// </summary>
public static class SpawnSafety
{
	/// <summary>Horizontal half-size of the player hull used for clearance checks.</summary>
	private const double PlayerHullHalfSize = 16.0;

	/// <summary>Step between candidate spawn positions while searching for free space.</summary>
	private const double SearchStep = 64.0;

	/// <summary>How many steps the search walks out from the original spot.</summary>
	private const int SearchRings = 24;

	/// <summary>Candidate angles tried at every ring.</summary>
	private const int SearchDirections = 16;

	/// <summary>
	/// True when the player hull at <paramref name="origin"/> overlaps any world brush.
	/// The test uses the corner points of the hull, not just its centre, so a spawn beside
	/// a thin pole or a wall corner is reported too.
	/// </summary>
	public static bool IsBlocked(Vec3 origin, IReadOnlyList<MapBrush> brushes)
	{
		foreach (MapBrush brush in brushes)
		{
			foreach (Vec3 point in HullPoints(origin))
			{
				if (Contains(brush, point))
					return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Reads the exported <c>.map</c>, moves the spawn (and the Counter-Strike buy zone) when
	/// the current origin sits inside world geometry, and returns the origin used.
	/// </summary>
	public static Vec3 RelocateIfBlocked(
		string path,
		ShellGeometry shell,
		string spawnClass,
		string? buyzoneClass,
		Vec3 spawn,
		double spawnHeight)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(shell);
		ArgumentException.ThrowIfNullOrWhiteSpace(spawnClass);

		string[] lines = File.ReadAllLines(path);
		IReadOnlyList<MapBrush> brushes = MapBrushGeometry.ReadWorldBrushes(lines);

		// Probe at the player's actual spawn height: the plan position sits at z = 0,
		// exactly on the ground slab's top plane, which would read as "inside" everywhere.
		var probe = new Vec3(spawn.X, spawn.Y, spawnHeight);
		if (!IsBlocked(probe, brushes))
			return spawn;

		if (!TryFindSafeSpawn(probe, shell.InnerMin, shell.InnerMax, brushes, out Vec3 safe))
			return spawn;

		string oldOrigin = new Vec3(spawn.X, spawn.Y, spawnHeight).ToString();
		string newOrigin = new Vec3(safe.X, safe.Y, spawnHeight).ToString();
		bool changed = false;
		foreach (string className in buyzoneClass is null ? new[] { spawnClass } : new[] { spawnClass, buyzoneClass })
		{
			int classLine = Array.FindIndex(lines, line => string.Equals(line.Trim(), $"\"classname\" \"{className}\"", StringComparison.Ordinal));
			if (classLine < 0)
				continue;

			int originLine = Array.FindIndex(lines, classLine + 1, line => line.Contains("\"origin\"", StringComparison.Ordinal));
			if (originLine < 0)
				continue;

			string expected = $"\"origin\" \"{oldOrigin}\"";
			string replacement = $"\"origin\" \"{newOrigin}\"";
			if (lines[originLine].Trim() != expected)
				continue;

			lines[originLine] = replacement;
			changed = true;
		}

		if (!changed)
			return spawn;

		File.WriteAllText(path, string.Join('\n', lines) + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		return safe;
	}

	/// <summary>
	/// Finds the nearest point in the shell interior where the player hull touches no brush.
	/// The original spot is tried first, then expanding rings around it.
	/// </summary>
	public static bool TryFindSafeSpawn(
		Vec3 start,
		Vec3 innerMin,
		Vec3 innerMax,
		IReadOnlyList<MapBrush> brushes,
		out Vec3 safe)
	{
		if (IsFree(start, innerMin, innerMax, brushes))
		{
			safe = start;
			return true;
		}

		for (int ring = 1; ring <= SearchRings; ring++)
		{
			double radius = ring * SearchStep;
			for (int direction = 0; direction < SearchDirections; direction++)
			{
				double angle = (Math.PI * 2.0 * direction) / SearchDirections;
				var candidate = new Vec3(
					start.X + (Math.Cos(angle) * radius),
					start.Y + (Math.Sin(angle) * radius),
					start.Z);
				if (IsFree(candidate, innerMin, innerMax, brushes))
				{
					safe = candidate;
					return true;
				}
			}
		}

		safe = start;
		return false;
	}

	private static bool IsFree(Vec3 origin, Vec3 innerMin, Vec3 innerMax, IReadOnlyList<MapBrush> brushes)
	{
		if (origin.X < innerMin.X || origin.X > innerMax.X)
			return false;
		if (origin.Y < innerMin.Y || origin.Y > innerMax.Y)
			return false;

		return !IsBlocked(origin, brushes);
	}

	private static IEnumerable<Vec3> HullPoints(Vec3 origin)
	{
		yield return origin;
		yield return new Vec3(origin.X + PlayerHullHalfSize, origin.Y + PlayerHullHalfSize, origin.Z);
		yield return new Vec3(origin.X + PlayerHullHalfSize, origin.Y - PlayerHullHalfSize, origin.Z);
		yield return new Vec3(origin.X - PlayerHullHalfSize, origin.Y + PlayerHullHalfSize, origin.Z);
		yield return new Vec3(origin.X - PlayerHullHalfSize, origin.Y - PlayerHullHalfSize, origin.Z);
	}

	private static bool Contains(MapBrush brush, Vec3 point)
	{
		if (point.X < brush.Min.X - MapBrushGeometry.Epsilon || point.X > brush.Max.X + MapBrushGeometry.Epsilon)
			return false;
		if (point.Y < brush.Min.Y - MapBrushGeometry.Epsilon || point.Y > brush.Max.Y + MapBrushGeometry.Epsilon)
			return false;
		if (point.Z < brush.Min.Z - MapBrushGeometry.Epsilon || point.Z > brush.Max.Z + MapBrushGeometry.Epsilon)
			return false;

		foreach (MapPlane plane in brush.Planes)
		{
			if (plane.SideOf(point) > MapBrushGeometry.Epsilon)
				return false;
		}

		return true;
	}
}
