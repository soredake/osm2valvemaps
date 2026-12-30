namespace Osm2ValveMaps.Core;

public enum MapTarget
{
	Hl1,
	Cs16,
	Sven,
	Xash,
	Hl2
}

public enum EngineFamily
{
	GoldSrc,
	Source
}

/// <summary>World limits and default entity/title settings for a destination engine profile.</summary>
public sealed record TargetProfile(string Name, string GameTitle, double WorldLimit, string SpawnClass, EngineFamily Family)
{
	public static readonly TargetProfile Hl1 = new("hl1", "Half-Life", 4096, "info_player_start", EngineFamily.GoldSrc);
	public static readonly TargetProfile Cs16 = new("cs16", "Counter-Strike", 4096, "info_player_deathmatch", EngineFamily.GoldSrc);
	public static readonly TargetProfile Sven = new("sven", "Sven Co-op", 131072, "info_player_start", EngineFamily.GoldSrc);
	public static readonly TargetProfile Xash = new("xash", "Half-Life", 16384, "info_player_start", EngineFamily.GoldSrc);
	public static readonly TargetProfile Hl2 = new("hl2", "Half-Life 2", 16384, "info_player_start", EngineFamily.Source);

	public static TargetProfile From(MapTarget target) => target switch
	{
		MapTarget.Hl1 => Hl1,
		MapTarget.Cs16 => Cs16,
		MapTarget.Sven => Sven,
		MapTarget.Xash => Xash,
		MapTarget.Hl2 => Hl2,
		_ => throw new ArgumentOutOfRangeException(nameof(target))
	};

	public static bool TryParse(string? text, out MapTarget target)
	{
		switch (text?.Trim().ToLowerInvariant())
		{
			case "hl1":
			case "half-life":
			case "halflife":
				target = MapTarget.Hl1;
				return true;
			case "cs16":
			case "cs1.6":
			case "counter-strike":
				target = MapTarget.Cs16;
				return true;
			case "sven":
			case "svencoop":
			case "sven-coop":
				target = MapTarget.Sven;
				return true;
			case "xash":
			case "xash3d":
			case "xash3d-fwgs":
				target = MapTarget.Xash;
				return true;
			case "hl2":
			case "half-life-2":
			case "halflife2":
			case "source":
				target = MapTarget.Hl2;
				return true;
			default:
				target = default;
				return false;
		}
	}
}

/// <summary>Optional per-surface material/texture overrides supplied on the command line.</summary>
public sealed class MaterialOverrides
{
	public string? Wall { get; set; }
	public string? Roof { get; set; }
	public string? Ceiling { get; set; }
	public string? Ground { get; set; }
	public string? Sky { get; set; }
	public string? Water { get; set; }
	public string? Grass { get; set; }
	public string? RailBed { get; set; }
	public string? RailSteel { get; set; }
	public string? Fence { get; set; }
	public string? Route { get; set; }
	public string? Road { get; set; }
}

public sealed record MaterialPalette(string Wall, string Roof, string Ceiling, string Ground, string Sky)
{
	// Outdoor-oriented stock Half-Life textures from halflife.wad (all names <= 15 characters),
	// chosen for real-world plausibility: brick walls, dark roof, natural ground, grass/soil,
	// gravel ballast, galvanized steel, concrete barrier and asphalt streets.
	public const string DefaultHlWall = "OUT_WALL1A";
	public const string DefaultHlRoof = "OUT_ROOF4";
	public const string DefaultHlCeiling = "C1A0_LABFLRB"; // interior ceiling panel
	public const string DefaultHlGround = "OUT_GRAVEL";
	public const string DefaultHlSky = "SKY";
	// Stock translucent water texture from liquids.wad (WAD3 type 0x43).
	public const string DefaultHlWater = "!WATER1";
	public const string DefaultHlGrass = "OUT_GRND1";
	public const string DefaultHlRoad = "OUT_PAVE2"; // dark asphalt
	public const string DefaultHlRoute = "OUT_PAVE1"; // lighter asphalt for overlay ribbons
	public const string DefaultHlRailSteel = "OUT_GALV1"; // galvanized steel
	public const string DefaultHlFence = "OUT_WALL8"; // concrete barrier
	public const string DefaultHlTreeCanopy = "OUT_SHRB1"; // shrub/foliage texture for tree crowns
	public const string DefaultHlTreeTrunk = "TRRM_WOOD"; // bark/wood texture for trunks

	public const string DefaultVmfWall = "building_template/building_template007c";
	public const string DefaultVmfRoof = "building_template/roof_template001a";
	public const string DefaultVmfCeiling = "concrete/concretefloor001a";
	public const string DefaultVmfGround = "concrete/concretefloor005a";
	public const string DefaultVmfSky = "tools/toolsskybox";
	// HL2 has no water/water_grey01; canals water is a stock Water material.
	public const string DefaultVmfWater = "nature/water_canals_water_clear";
	// HL2 ships grassfloor001a.vtf but no .vmt for it; 002a is the valid grass floor material.
	public const string DefaultVmfGrass = "nature/grassfloor002a";
	// HL2 has no concrete/asphalt_001a; concretefloor028c is the City 17 street asphalt.
	public const string DefaultVmfRoad = "concrete/concretefloor028c";

	/// <summary>Water surface texture/material (water bodies layer).</summary>
	public string Water { get; init; } = DefaultHlWater;

	/// <summary>Grass/meadow texture/material (grass layer and grass vegetation).</summary>
	public string Grass { get; init; } = DefaultHlGrass;

	/// <summary>Railway track-bed texture/material; defaults to the ground material.</summary>
	public string RailBed { get; init; } = DefaultHlGround;

	/// <summary>Rail steel texture/material; defaults to a galvanized-metal GoldSrc texture.</summary>
	public string RailSteel { get; init; } = DefaultHlRailSteel;

	/// <summary>Fence/wall barrier texture/material; defaults to a concrete GoldSrc texture.</summary>
	public string Fence { get; init; } = DefaultHlFence;

	/// <summary>Route ribbon texture/material; defaults to a lighter asphalt GoldSrc texture.</summary>
	public string Route { get; init; } = DefaultHlRoute;

	/// <summary>Tree crown texture/material (foliage).</summary>
	public string TreeCanopy { get; init; } = DefaultHlTreeCanopy;

	/// <summary>Tree trunk texture/material (bark/wood).</summary>
	public string TreeTrunk { get; init; } = DefaultHlTreeTrunk;

	/// <summary>Road surface texture/material (roads layer).</summary>
	public string Road { get; init; } = DefaultHlRoad;

	public static MaterialPalette ForGoldSrc(MaterialOverrides? overrides)
	{
		var palette = new MaterialPalette(
			overrides?.Wall ?? DefaultHlWall,
			overrides?.Roof ?? DefaultHlRoof,
			overrides?.Ceiling ?? DefaultHlCeiling,
			overrides?.Ground ?? DefaultHlGround,
			overrides?.Sky ?? DefaultHlSky)
		{
			Water = overrides?.Water ?? DefaultHlWater,
			Grass = overrides?.Grass ?? DefaultHlGrass,
			RailBed = overrides?.RailBed ?? DefaultHlGround,
			RailSteel = overrides?.RailSteel ?? DefaultHlRailSteel,
			Fence = overrides?.Fence ?? DefaultHlFence,
			Route = overrides?.Route ?? DefaultHlRoute,
			Road = overrides?.Road ?? DefaultHlRoad,
			TreeCanopy = DefaultHlTreeCanopy,
			TreeTrunk = DefaultHlTreeTrunk
		};
		foreach (string name in palette.All())
			ValidateGoldSrcName(name);
		return palette;
	}

	public static MaterialPalette ForVmf(MaterialOverrides? overrides)
	{
		var palette = new MaterialPalette(
			overrides?.Wall ?? DefaultVmfWall,
			overrides?.Roof ?? DefaultVmfRoof,
			overrides?.Ceiling ?? DefaultVmfCeiling,
			overrides?.Ground ?? DefaultVmfGround,
			overrides?.Sky ?? DefaultVmfSky)
		{
			Water = overrides?.Water ?? DefaultVmfWater,
			Grass = overrides?.Grass ?? DefaultVmfGrass,
			RailBed = overrides?.RailBed ?? DefaultVmfGround,
			RailSteel = overrides?.RailSteel ?? DefaultVmfWall,
			Fence = overrides?.Fence ?? DefaultVmfWall,
			Route = overrides?.Route ?? DefaultVmfRoof,
			Road = overrides?.Road ?? DefaultVmfRoad,
			TreeCanopy = DefaultVmfGrass,
			TreeTrunk = DefaultVmfWall
		};
		foreach (string name in palette.All())
			ValidateMaterialName(name);
		return palette;
	}

	public static MaterialPalette ForProfile(TargetProfile profile, MaterialOverrides? overrides)
	{
		ArgumentNullException.ThrowIfNull(profile);
		return profile.Family == EngineFamily.Source ? ForVmf(overrides) : ForGoldSrc(overrides);
	}

	public IEnumerable<string> All()
	{
		yield return Wall;
		yield return Roof;
		yield return Ceiling;
		yield return Ground;
		yield return Sky;
		yield return Water;
		yield return Grass;
		yield return Road;
		yield return RailBed;
		yield return RailSteel;
		yield return Fence;
		yield return Route;
		yield return TreeCanopy;
		yield return TreeTrunk;
	}

	/// <summary>Returns a copy with one material replaced; used by tests and the GUI material pickers.</summary>
	public MaterialPalette With(string kind, string material) => kind switch
	{
		nameof(Wall) => this with { Wall = material },
		nameof(Roof) => this with { Roof = material },
		nameof(Ceiling) => this with { Ceiling = material },
		nameof(Ground) => this with { Ground = material },
		nameof(Sky) => this with { Sky = material },
		nameof(Water) => this with { Water = material },
		nameof(Grass) => this with { Grass = material },
		nameof(Road) => this with { Road = material },
		nameof(RailBed) => this with { RailBed = material },
		nameof(RailSteel) => this with { RailSteel = material },
		nameof(Fence) => this with { Fence = material },
		nameof(Route) => this with { Route = material },
		nameof(TreeCanopy) => this with { TreeCanopy = material },
		nameof(TreeTrunk) => this with { TreeTrunk = material },
		_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown material kind")
	};

	public static void ValidateMaterialName(string name)
	{
		if (string.IsNullOrWhiteSpace(name))
			throw new ArgumentException("Material names must not be empty.");
		if (name.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c == '"' || c == '\\'))
			throw new ArgumentException($"Invalid material name '{name}'.");
	}

	public static void ValidateGoldSrcName(string name)
	{
		ValidateMaterialName(name);
		if (name.Length > 15)
			throw new ArgumentException($"GoldSrc texture name '{name}' is longer than 15 characters.");
	}
}

/// <summary>Options controlling projection, export scale and target-specific behaviour.</summary>
public sealed class MapOptions
{
	/// <summary>World geometry scale for Source: 16 Hammer units per foot (52.49 HU/m).</summary>
	public const double BaseUnitsPerMeter = 52.49;
	public const double GoldSrcUnitsPerMeter = BaseUnitsPerMeter * 0.75;
	private const double GoldSrcScaleFactor = 0.75;

	public double Scale { get; set; } = 1.0;
	public double RotationDegrees { get; set; } = 0.0;
	/// <summary>Destination profile. Defaults to HL2 because VMF is the default export format; the CLI applies format-aware defaults.</summary>
	public MapTarget Target { get; set; } = MapTarget.Hl2;
	/// <summary>Optional geographic crop. Buildings are assigned by footprint centroid.</summary>
	public GeoBounds? Bounds { get; set; }
	public string? Wad { get; set; }
	public MaterialOverrides Materials { get; set; } = new();
	/// <summary>Whether highway/road features are imported and exported.</summary>
	public bool ImportRoads { get; set; } = true;
	/// <summary>Whether trees and vegetation areas are imported and exported.</summary>
	public bool ImportVegetation { get; set; } = true;
	/// <summary>Enabled import layers. Buildings are always imported and are not part of this set.</summary>
	public OsmLayerSet Layers { get; set; } = OsmLayerSet.All;
	/// <summary>Optional campaign transitions written by the GoldSrc MAP exporter.</summary>
	public IReadOnlyList<CampaignGate>? CampaignGates { get; set; }

	/// <summary>
	/// The original place name the ASCII map name was transliterated from. Recorded in the
	/// <c>.map</c> and <c>.obj</c> comment headers so a folded file name stays traceable. Null when
	/// no transliteration was needed.
	/// </summary>
	public string? SourceDisplayName { get; set; }

	/// <summary>
	/// Source only: write each building as a <c>func_detail</c> entity instead of world geometry.
	/// func_detail is merged into the world at compile time, so it removes the same planes from
	/// the BSP but stops walls from splitting visleaves and portals. GoldSrc ignores this option.
	/// </summary>
	public bool FuncDetail { get; set; } = true;

	public double UnitsPerMeter => BaseUnitsPerMeter * (TargetProfile.Family == EngineFamily.GoldSrc ? GoldSrcScaleFactor : 1.0) * Scale;
	public TargetProfile TargetProfile => TargetProfile.From(Target);

	/// <summary>Returns a copy of these options that exports against another profile.</summary>
	public MapOptions WithTarget(MapTarget target)
	{
		MapOptions copy = Clone();
		copy.Target = target;
		return copy;
	}

	/// <summary>Returns a copy of these options restricted to a geographic region.</summary>
	public MapOptions WithBounds(GeoBounds? bounds)
	{
		MapOptions copy = Clone();
		copy.Bounds = bounds;
		return copy;
	}

	public MapOptions Clone()
	{
		return new MapOptions
		{
			Scale = Scale,
			RotationDegrees = RotationDegrees,
			Target = Target,
			Bounds = Bounds,
			Wad = Wad,
			ImportRoads = ImportRoads,
			ImportVegetation = ImportVegetation,
			Layers = Layers,
			CampaignGates = CampaignGates,
			SourceDisplayName = SourceDisplayName,
			FuncDetail = FuncDetail,
			Materials = new MaterialOverrides
			{
				Wall = Materials.Wall,
				Roof = Materials.Roof,
				Ceiling = Materials.Ceiling,
				Ground = Materials.Ground,
				Sky = Materials.Sky,
				Water = Materials.Water,
				Grass = Materials.Grass,
				RailBed = Materials.RailBed,
				RailSteel = Materials.RailSteel,
				Fence = Materials.Fence,
				Route = Materials.Route,
				Road = Materials.Road
			}
		};
	}

	public void Validate()
	{
		if (!double.IsFinite(Scale) || Scale <= 0)
			throw new ArgumentOutOfRangeException(nameof(Scale), "Scale must be a finite number greater than zero.");
		if (!double.IsFinite(RotationDegrees))
			throw new ArgumentOutOfRangeException(nameof(RotationDegrees), "Rotation must be a finite number of degrees.");
		if (Bounds is GeoBounds bounds && !bounds.IsValid)
			throw new ArgumentException("Bounds must be a valid geographic box with minLat < maxLat and minLon < maxLon.");
		if (Wad is not null && Wad.Any(c => c == '"' || c == '\r' || c == '\n'))
			throw new ArgumentException("The WAD value must not contain quotes or line breaks.");
	}
}

/// <summary>Raised when generated geometry does not fit the destination engine's world bounds.</summary>
public sealed class MapLimitException : Exception
{
	public MapLimitException(string message, double? suggestedScale = null) : base(message)
	{
		SuggestedScale = suggestedScale;
	}

	/// <summary>The scale the CLI or GUI can apply to fit the map into the selected profile, when one is known.</summary>
	public double? SuggestedScale { get; }
}
