using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Gui.Services;

/// <summary>User preferences persisted between GUI sessions.</summary>
public sealed class AppSettings
{
	public static string DefaultGameCommonDirectory()
	{
		if (OperatingSystem.IsWindows())
			return @"C:\Program Files (x86)\Steam\steamapps\common";

		string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		return OperatingSystem.IsMacOS()
			? Path.Combine(home, "Library", "Application Support", "Steam", "steamapps", "common")
			: Path.Combine(home, ".local", "share", "Steam", "steamapps", "common");
	}

	public MapTarget Profile { get; set; } = MapTarget.Hl2;
	public bool ExportVmf { get; set; } = true;
	public bool ExportMap { get; set; }
	public bool ExportObj { get; set; }
	public string? OverturePath { get; set; }
	public bool AddOvertureBuildings { get; set; } = true;
	public bool ImportRoads { get; set; } = true;
	public bool ImportVegetation { get; set; } = true;
	/// <summary>Enabled import layers mask (<see cref="OsmLayerSet.AllMask"/> = all layers on).</summary>
	public int LayersMask { get; set; } = OsmLayerSet.AllMask;
	public string ScaleText { get; set; } = "1";
	public string RotationText { get; set; } = "0";
	public string? Wad { get; set; }
	public string? Wall { get; set; }
	public string? Roof { get; set; }
	public string? Ceiling { get; set; }
	public string? Ground { get; set; }
	public string? Sky { get; set; }
	public string? Road { get; set; }
	public string? Water { get; set; }
	public string? Grass { get; set; }
	public string? RailBed { get; set; }
	public string? RailSteel { get; set; }
	public string? Fence { get; set; }
	public string? Route { get; set; }
	public bool CompileAfterExport { get; set; }
	public bool TileEnabled { get; set; }
	public string TileMaxFacesText { get; set; } = "4000";
	public bool LinkCampaign { get; set; }
	public string? ToolsDirectory { get; set; }
	public string? GameDirectory { get; set; }
	public string? MapsDirectory { get; set; }
	public string GameCommonDirectory { get; set; } = DefaultGameCommonDirectory();
	public string? GameExecutablePath { get; set; }
	public bool RunVisibility { get; set; } = true;
	public bool RunLighting { get; set; } = true;
	public string CompileThreadsText { get; set; } = string.Empty;
	public bool SuppressConsole { get; set; } = true;
	public bool FastVis { get; set; }
	public bool FastRad { get; set; }
	public string VisMaxDistanceText { get; set; } = string.Empty;
	public bool LowMemoryRad { get; set; }
	public string TexDataKbText { get; set; } = string.Empty;
	public string LightDataKbText { get; set; } = string.Empty;
	public bool OnlyEntities { get; set; }
	public bool IncrementalRad { get; set; }

	/// <summary>null = ask every time, true = always overwrite, false = never overwrite.</summary>
	public bool? RememberOverwrite { get; set; }

	public AppSettings Clone() => (AppSettings)MemberwiseClone();
}

public interface ISettingsStore
{
	AppSettings Load();
	void Save(AppSettings settings);
}
