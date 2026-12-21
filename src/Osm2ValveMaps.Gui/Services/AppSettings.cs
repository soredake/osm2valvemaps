using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Gui.Services;

/// <summary>User preferences persisted between GUI sessions.</summary>
public sealed class AppSettings
{
	public MapTarget Profile { get; set; } = MapTarget.Hl2;
	public bool ExportVmf { get; set; } = true;
	public bool ExportMap { get; set; }
	public bool ExportObj { get; set; }
	public string ScaleText { get; set; } = "1";
	public string RotationText { get; set; } = "0";
	public string? Wad { get; set; }
	public string? Wall { get; set; }
	public string? Roof { get; set; }
	public string? Ceiling { get; set; }
	public string? Ground { get; set; }
	public string? Sky { get; set; }
	public bool CompileAfterExport { get; set; }
	public string? ToolsDirectory { get; set; }
	public string? GameDirectory { get; set; }
	public string? MapsDirectory { get; set; }
	public bool RunVisibility { get; set; } = true;
	public bool RunLighting { get; set; } = true;

	/// <summary>null = ask every time, true = always overwrite, false = never overwrite.</summary>
	public bool? RememberOverwrite { get; set; }

	public AppSettings Clone() => (AppSettings)MemberwiseClone();
}

public interface ISettingsStore
{
	AppSettings Load();
	void Save(AppSettings settings);
}
