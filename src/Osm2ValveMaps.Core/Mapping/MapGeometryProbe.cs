namespace Osm2ValveMaps.Core;

/// <summary>Reads an exported Valve 220 <c>.map</c> and reports the geometry the compilers will see.</summary>
/// <remarks>
/// The clipnode budget in <see cref="TilePlanner"/> is an estimate taken before export; this probe
/// measures the file that will actually be handed to CSG, which is the only way to warn about a
/// single-map build that cannot fit. Counting is textual on purpose: the MAP dialect the exporter
/// writes puts every brush at brace depth 2 (one <c>{</c> for the entity, one for the brush), and
/// every face plane starts with a <c>(</c>.
/// </remarks>
public static class MapGeometryProbe
{
	/// <summary>Solid brushes in the file: one brush per brace opened at entity scope.</summary>
	public static int CountBrushes(string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		int depth = 0;
		int brushes = 0;
		foreach (string line in File.ReadLines(path))
		{
			string trimmed = line.Trim();
			if (trimmed.Length == 0 || trimmed.StartsWith("//", StringComparison.Ordinal))
				continue;

			foreach (char c in trimmed)
			{
				if (c == '{')
				{
					depth++;
					if (depth == 2)
						brushes++;
				}
				else if (c == '}')
				{
					depth--;
				}
			}
		}

		return brushes;
	}

	/// <summary>Source face-plane definitions in the file; every face line starts with "(".</summary>
	public static int CountPlaneDefinitions(string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		int planes = 0;
		foreach (string line in File.ReadLines(path))
		{
			// Face lines are "<( x y z )>..."; an entity key is "name" "value" and never
			// starts with a parenthesis.
			if (line.TrimStart().StartsWith('('))
				planes++;
		}

		return planes;
	}

	/// <summary>True when even the cheapest observed packing would overflow the compiler ceiling.</summary>
	public static bool CertainlyExceeds(int planes, int limit = ClipnodeEstimate.GoldSrcLimit)
		=> ClipnodeEstimate.LowerBound(planes) > limit;

	/// <summary>Builds the pre-compile verdict for a GoldSrc <c>.map</c>, or null when no warning is due.</summary>
	/// <remarks>
	/// The warning is based on the <b>cheapest</b> observed cost, not the planning estimate: the
	/// planning estimate is biased high on purpose, and using it here would warn on maps that the
	/// compiler accepts in full (a 3,152-brush map at 21,427 planes overflowed, but 15,288 planes
	/// compiled at 25,341). This reports the risk of the file actually being written.
	/// </remarks>
	public static string? DescribeClipnodeRisk(string mapPath)
	{
		int brushes = CountBrushes(mapPath);
		int planes = CountPlaneDefinitions(mapPath);
		if (!ClipnodeEstimate.PlausiblyExceeds(planes))
			return null;

		int floor = ClipnodeEstimate.LowerBound(planes);
		int ceiling = ClipnodeEstimate.GoldSrcLimit;
		string counts = $"This map has {planes} source face planes in {brushes} solid brushes, which cannot fit the {ceiling} collision clipnodes even at the cheapest measured cost (~{floor} at {ClipnodeEstimate.MinimumCostPerPlane}/plane).";
		string tiling = " Re-export with '--tile auto' to split the region into maps that each fit the budget; dropping '--no-import-roads' and unused layers also cuts the plane count.";

		return CertaintyPhrase(planes) + counts + tiling;
	}

	private static string CertaintyPhrase(int planes)
		=> ClipnodeEstimate.LowerBound(planes) > ClipnodeEstimate.GoldSrcLimit
			? "MAX_MAP_CLIPNODES is certain. "
			: "The BSP stage will likely fail with MAX_MAP_CLIPNODES. ";
}
