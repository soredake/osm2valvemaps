using Osm2ValveMaps.Gui.ViewModels;

namespace Osm2ValveMaps.Gui.Services;

/// <summary>Result of the overwrite confirmation dialog.</summary>
public sealed record OverwriteDecision(bool Proceed, bool Remember);

/// <summary>User interactions the main view model needs; abstracted so view models can be tested without a window.</summary>
public interface IDialogService
{
	Task<string?> PickOpenFileAsync();

	Task<string?> PickOvertureFileAsync(string startDirectory);

	Task<string?> PickDirectoryAsync(string startDirectory);

	Task<OverwriteDecision> ConfirmOverwriteAsync(string message);

	/// <summary>Shows the Get Map Data dialog modally; the view model closes it when a download succeeds.</summary>
	Task ShowGetMapDataAsync(MapDataViewModel viewModel);
}
