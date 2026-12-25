using System.Globalization;

namespace Osm2ValveMaps.Core;

/// <summary>
/// Computes a rectangular sky/ground shell around the generated geometry while staying inside
/// the destination engine's world bounds. Coordinates are in exported Hammer units.
/// </summary>
public sealed class ShellGeometry
{
	public const double Thickness = 64.0;
	public const double Padding = 128.0;
	public const double EmptyHalfExtent = 512.0;
	public const double EmptyClearHeight = 512.0;

	private ShellGeometry(Vec3 outerMin, Vec3 outerMax, Vec3 innerMin, Vec3 innerMax, bool hasBuildings)
	{
		OuterMin = outerMin;
		OuterMax = outerMax;
		InnerMin = innerMin;
		InnerMax = innerMax;
		HasBuildings = hasBuildings;
	}

	public Vec3 OuterMin { get; }
	public Vec3 OuterMax { get; }
	/// <summary>Minimum corner of the clear interior volume (z = floor top = 0).</summary>
	public Vec3 InnerMin { get; }
	/// <summary>Maximum corner of the clear interior volume (z = underside of the sky ceiling).</summary>
	public Vec3 InnerMax { get; }
	public bool HasBuildings { get; }

	/// <summary>Player spawn position in X/Y; exporters set the engine-specific height.</summary>
	public Vec3 SpawnPlanPosition =>
		HasBuildings
			? new Vec3(InnerMin.X + Thickness, (InnerMin.Y + InnerMax.Y) * 0.5, 0)
			: Vec3.Zero;

	/// <summary>A point above the tallest building, below the shell ceiling.</summary>
	public Vec3 LightOrigin => new(
		(InnerMin.X + InnerMax.X) * 0.5,
		(InnerMin.Y + InnerMax.Y) * 0.5,
		InnerMax.Z - Thickness);

	/// <summary>Six non-overlapping shell brushes: top, ground, left, right, north, south.</summary>
	public IReadOnlyList<(Vec3 Min, Vec3 Max)> Boxes
	{
		get
		{
			double top = InnerMax.Z;
			return new[]
			{
				(new Vec3(OuterMin.X, OuterMin.Y, top), new Vec3(OuterMax.X, OuterMax.Y, OuterMax.Z)), // sky ceiling
				(new Vec3(OuterMin.X, OuterMin.Y, OuterMin.Z), new Vec3(OuterMax.X, OuterMax.Y, 0)), // ground slab
				(new Vec3(OuterMin.X, OuterMin.Y, 0), new Vec3(InnerMin.X, OuterMax.Y, top)), // left (-X)
				(new Vec3(InnerMax.X, OuterMin.Y, 0), new Vec3(OuterMax.X, OuterMax.Y, top)), // right (+X)
				(new Vec3(InnerMin.X, InnerMax.Y, 0), new Vec3(InnerMax.X, OuterMax.Y, top)), // north (+Y)
				(new Vec3(InnerMin.X, OuterMin.Y, 0), new Vec3(InnerMax.X, InnerMin.Y, top)) // south (-Y)
			};
		}
	}

	public static ShellGeometry Compute(MapLayout layout, MapOptions options, TargetProfile profile, string formatLabel)
	{
		ArgumentNullException.ThrowIfNull(layout);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(profile);

		double unitsPerMeter = options.UnitsPerMeter;

		if (layout.IsEmpty)
		{
			var innerMin = new Vec3(-EmptyHalfExtent, -EmptyHalfExtent, 0);
			var innerMax = new Vec3(EmptyHalfExtent, EmptyHalfExtent, EmptyClearHeight);
			var outerMin = new Vec3(innerMin.X - Thickness, innerMin.Y - Thickness, -Thickness);
			var outerMax = new Vec3(innerMax.X + Thickness, innerMax.Y + Thickness, innerMax.Z + Thickness);
			ValidateBounds(outerMin, outerMax, options, profile, formatLabel);
			return new ShellGeometry(outerMin, outerMax, innerMin, innerMax, false);
		}

		bool first = true;
		double minX = 0, maxX = 0, minY = 0, maxY = 0, maxZ = 0, maxBuildingAbs = 0;
		foreach (PlacedBuilding building in layout.Buildings)
		{
			foreach (Vec3 vertex in building.Footprint.Vertices)
			{
				// Output map space: X = east, Y = -north, Z = height.
				double x = vertex.X * unitsPerMeter;
				double y = -vertex.Z * unitsPerMeter;
				if (first)
				{
					minX = maxX = x;
					minY = maxY = y;
					first = false;
				}
				else
				{
					minX = Math.Min(minX, x);
					maxX = Math.Max(maxX, x);
					minY = Math.Min(minY, y);
					maxY = Math.Max(maxY, y);
				}
				maxBuildingAbs = Math.Max(maxBuildingAbs, Math.Max(Math.Abs(x), Math.Abs(y)));
			}

			double height = building.Height * unitsPerMeter;
			maxZ = Math.Max(maxZ, height);
			maxBuildingAbs = Math.Max(maxBuildingAbs, height);
		}

		var shellInnerMin = new Vec3(minX - Padding, minY - Padding, 0);
		var shellInnerMax = new Vec3(maxX + Padding, maxY + Padding, maxZ + Padding);
		var shellOuterMin = new Vec3(shellInnerMin.X - Thickness, shellInnerMin.Y - Thickness, -Thickness);
		var shellOuterMax = new Vec3(shellInnerMax.X + Thickness, shellInnerMax.Y + Thickness, shellInnerMax.Z + Thickness);

		double required = MaxAbsCoordinate(shellOuterMin, shellOuterMax);
		if (required > profile.WorldLimit + 1e-6)
		{
			double available = profile.WorldLimit - Padding - Thickness;
			double suggestedScale = maxBuildingAbs > 0 ? options.Scale * available / maxBuildingAbs : options.Scale;
			double? suggested = null;
			string hint = " or choose a profile with a larger world bound";
			if (suggestedScale > 0 && suggestedScale < options.Scale)
			{
				double rounded = Math.Floor(suggestedScale * 1000) / 1000;
				if (rounded > 0)
				{
					suggested = rounded;
					hint = string.Create(CultureInfo.InvariantCulture, $"; try --scale {rounded:0.###}");
				}
			}
			string tilingHint = profile.Family == EngineFamily.GoldSrc
				? " or split the region with --tile auto"
				: string.Empty;
			throw new MapLimitException(
				$"{formatLabel} geometry exceeds the {profile.Name} world limit of ±{Vec3.Format(profile.WorldLimit)} units: the outer shell would reach {Vec3.Format(required)} units. Reduce --scale (currently {Vec3.Format(options.Scale)}){hint}{tilingHint}.",
				suggested);
		}

		return new ShellGeometry(shellOuterMin, shellOuterMax, shellInnerMin, shellInnerMax, true);
	}

	private static void ValidateBounds(Vec3 outerMin, Vec3 outerMax, MapOptions options, TargetProfile profile, string formatLabel)
	{
		double required = MaxAbsCoordinate(outerMin, outerMax);
		if (required > profile.WorldLimit + 1e-6)
		{
			throw new MapLimitException(
				$"{formatLabel} geometry exceeds the {profile.Name} world limit of ±{Vec3.Format(profile.WorldLimit)} units (shell needs {Vec3.Format(required)} units).");
		}
	}

	private static double MaxAbsCoordinate(Vec3 min, Vec3 max)
	{
		return new[] { min.X, min.Y, min.Z, max.X, max.Y, max.Z }.Max(Math.Abs);
	}
}
