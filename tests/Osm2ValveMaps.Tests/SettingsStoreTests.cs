using Osm2ValveMaps.Core;
using Osm2ValveMaps.Gui.Services;

namespace Osm2ValveMaps.Tests;

public class SettingsStoreTests
{
	[Fact]
	public void Load_MissingFile_ReturnsDefaults()
	{
		using var temp = new TempDirectory();
		var store = new JsonSettingsStore(temp.File("settings.json"));

		AppSettings settings = store.Load();

		Assert.Equal(MapTarget.Hl2, settings.Profile);
		Assert.True(settings.ExportVmf);
		Assert.False(settings.ExportMap);
		Assert.False(settings.ExportObj);
		Assert.Equal("1", settings.ScaleText);
		Assert.Null(settings.RememberOverwrite);
	}

	[Fact]
	public void SaveAndLoad_RoundTripsAllFields()
	{
		using var temp = new TempDirectory();
		string directory = Path.Combine(temp.Path, "nested");
		Directory.CreateDirectory(directory);
		var store = new JsonSettingsStore(Path.Combine(directory, "settings.json"));
		var settings = new AppSettings
		{
			Profile = MapTarget.Sven,
			ExportVmf = false,
			ExportMap = true,
			ExportObj = true,
			ScaleText = "0.25",
			RotationText = "90",
			Wad = "cstrike.wad;halflife.wad",
			Wall = "WALL_X",
			Roof = "ROOF_X",
			Ceiling = "CEIL_X",
			Ground = "GROUND_X",
			Sky = "SKY_X",
			CompileAfterExport = true,
			ToolsDirectory = "tools",
			GameDirectory = "game",
			MapsDirectory = "maps",
			GameCommonDirectory = "steam-common",
			GameExecutablePath = "hl.exe",
			RunVisibility = false,
			RunLighting = false,
			CompileThreadsText = "6",
			RememberOverwrite = false
		};

		store.Save(settings);
		AppSettings loaded = store.Load();

		Assert.Equal(settings.Profile, loaded.Profile);
		Assert.Equal(settings.ExportVmf, loaded.ExportVmf);
		Assert.Equal(settings.ExportMap, loaded.ExportMap);
		Assert.Equal(settings.ExportObj, loaded.ExportObj);
		Assert.Equal(settings.ScaleText, loaded.ScaleText);
		Assert.Equal(settings.RotationText, loaded.RotationText);
		Assert.Equal(settings.Wad, loaded.Wad);
		Assert.Equal(settings.Wall, loaded.Wall);
		Assert.Equal(settings.Roof, loaded.Roof);
		Assert.Equal(settings.Ceiling, loaded.Ceiling);
		Assert.Equal(settings.Ground, loaded.Ground);
		Assert.Equal(settings.Sky, loaded.Sky);
		Assert.Equal(settings.CompileAfterExport, loaded.CompileAfterExport);
		Assert.Equal(settings.ToolsDirectory, loaded.ToolsDirectory);
		Assert.Equal(settings.GameDirectory, loaded.GameDirectory);
		Assert.Equal(settings.MapsDirectory, loaded.MapsDirectory);
		Assert.Equal(settings.GameCommonDirectory, loaded.GameCommonDirectory);
		Assert.Equal(settings.GameExecutablePath, loaded.GameExecutablePath);
		Assert.Equal(settings.RunVisibility, loaded.RunVisibility);
		Assert.Equal(settings.RunLighting, loaded.RunLighting);
		Assert.Equal(settings.CompileThreadsText, loaded.CompileThreadsText);
		Assert.Equal(settings.RememberOverwrite, loaded.RememberOverwrite);
	}

	[Fact]
	public void Save_WritesProfileAsString()
	{
		using var temp = new TempDirectory();
		string path = temp.File("settings.json");
		var store = new JsonSettingsStore(path);

		store.Save(new AppSettings { Profile = MapTarget.Sven });

		Assert.Contains("\"Profile\": \"Sven\"", File.ReadAllText(path));
	}

	[Fact]
	public void Load_InvalidJson_ReturnsDefaults()
	{
		using var temp = new TempDirectory();
		string path = temp.File("settings.json");
		File.WriteAllText(path, "{ definitely not json");
		var store = new JsonSettingsStore(path);

		AppSettings settings = store.Load();

		Assert.Equal(MapTarget.Hl2, settings.Profile);
		Assert.True(settings.ExportVmf);
		Assert.Null(settings.RememberOverwrite);
	}

	[Fact]
	public void Clone_IsIndependent()
	{
		var settings = new AppSettings { ExportMap = true, Wall = "WALL" };

		AppSettings clone = settings.Clone();
		clone.ExportMap = false;
		clone.Wall = "OTHER";

		Assert.True(settings.ExportMap);
		Assert.Equal("WALL", settings.Wall);
	}
}
