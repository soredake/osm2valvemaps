using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Osm2ValveMaps.Core;
using Osm2ValveMaps.Gui.Services;

namespace Osm2ValveMaps.Gui.ViewModels;

public partial class MainWindowViewModel
{
	private readonly IGameLauncher _gameLauncher;

	public bool HasCompiledMap => Results.Any(result => result.IsBsp);
	public string LaunchButtonHint => HasCompiledMap
		? $"Launch the compiled map in {Results.Last(result => result.IsBsp).Target?.ToString().ToLowerInvariant() ?? SelectedProfile.Name}."
		: "Compile a map to BSP first.";

	[RelayCommand]
	private void LaunchCompiledMap()
	{
		ResultItem? compiledMap = Results.LastOrDefault(result => result.IsBsp);
		if (compiledMap is null)
		{
			StatusMessage = "Compile a map to BSP before launching a game.";
			NotifyState();
			return;
		}

		try
		{
			_gameLauncher.Launch(
				compiledMap.Target ?? SelectedProfile.Target,
				compiledMap.Path,
				GameCommonDirectory,
				NormalizeOptional(GameExecutablePath),
				NormalizeOptional(GameDirectory));
			StatusMessage = $"Launched {compiledMap.Path} in {compiledMap.Target?.ToString().ToLowerInvariant() ?? SelectedProfile.Name}.";
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or Win32Exception)
		{
			AddUiError("launch.failed", $"Could not launch the game: {exception.Message}");
		}
	}
}
