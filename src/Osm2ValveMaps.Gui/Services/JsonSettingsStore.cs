using System.Text.Json;
using System.Text.Json.Serialization;

namespace Osm2ValveMaps.Gui.Services;

/// <summary>Stores GUI settings as JSON in the per-user application data directory.</summary>
public sealed class JsonSettingsStore : ISettingsStore
{
	private readonly string _settingsPath;

	public JsonSettingsStore(string? settingsPath = null)
	{
		_settingsPath = settingsPath ?? Path.Combine(
			Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
			"osm2valvemaps",
			"gui-settings.json");
	}

	public string SettingsPath => _settingsPath;

	public AppSettings Load()
	{
		try
		{
			if (!File.Exists(_settingsPath))
				return new AppSettings();
			string json = File.ReadAllText(_settingsPath);
			return JsonSerializer.Deserialize(json, SettingsJsonContext.Default.AppSettings) ?? new AppSettings();
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
		{
			return new AppSettings();
		}
	}

	public void Save(AppSettings settings)
	{
		ArgumentNullException.ThrowIfNull(settings);
		try
		{
			string? directory = Path.GetDirectoryName(_settingsPath);
			if (!string.IsNullOrEmpty(directory))
				Directory.CreateDirectory(directory);
			File.WriteAllText(_settingsPath, JsonSerializer.Serialize(settings, SettingsJsonContext.Default.AppSettings));
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
		{
			// Settings are a convenience; a read-only profile directory must not break exporting.
		}
	}
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext
{
}
