using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace Osm2ValveMaps.Gui.Services;

/// <summary>Avalonia storage-provider file pickers and the overwrite confirmation dialog.</summary>
public sealed class AvaloniaDialogService(Func<Window?> ownerAccessor) : IDialogService
{
	public async Task<string?> PickOpenFileAsync()
	{
		Window? owner = ownerAccessor();
		if (owner is null)
			return null;

		var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
		{
			Title = "Open OpenStreetMap file",
			AllowMultiple = false,
			FileTypeFilter =
			[
				new FilePickerFileType("OpenStreetMap XML") { Patterns = ["*.osm"] },
				new FilePickerFileType("OpenStreetMap PBF") { Patterns = ["*.osm.pbf", "*.pbf"] },
				FilePickerFileTypes.All
			]
		});

		return files.Count == 0 ? null : files[0].TryGetLocalPath();
	}

	public async Task<string?> PickDirectoryAsync(string startDirectory)
	{
		Window? owner = ownerAccessor();
		if (owner is null)
			return null;

		IStorageFolder? suggested = null;
		if (!string.IsNullOrWhiteSpace(startDirectory))
		{
			try
			{
				suggested = await owner.StorageProvider.TryGetFolderFromPathAsync(startDirectory);
			}
			catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
			{
				suggested = null;
			}
		}

		var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
		{
			Title = "Choose output directory",
			AllowMultiple = false,
			SuggestedStartLocation = suggested
		});

		return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
	}

	public async Task<OverwriteDecision> ConfirmOverwriteAsync(string message)
	{
		Window? owner = ownerAccessor();
		if (owner is null)
			return new OverwriteDecision(false, false);

		var result = new TaskCompletionSource<OverwriteDecision>(TaskCreationOptions.RunContinuationsAsynchronously);
		var rememberBox = new CheckBox
		{
			Content = "Remember my choice (reset it later in Settings)",
			Margin = new Avalonia.Thickness(0, 4, 0, 0)
		};
		var overwriteButton = new Button
		{
			Content = "Overwrite",
			Classes = { "accent" },
			IsDefault = true,
			MinWidth = 100
		};
		var cancelButton = new Button
		{
			Content = "Cancel",
			IsCancel = true,
			MinWidth = 100
		};

		var dialog = new Window
		{
			Title = "File already exists",
			Width = 520,
			SizeToContent = Avalonia.Controls.SizeToContent.Height,
			CanResize = false,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			ShowInTaskbar = false,
			Content = new StackPanel
			{
				Margin = new Avalonia.Thickness(24),
				Spacing = 12,
				Children =
				{
					new TextBlock
					{
						Text = "Replace existing files?",
						FontSize = 20,
						FontWeight = FontWeight.SemiBold,
						TextWrapping = TextWrapping.Wrap
					},
					new TextBlock
					{
						Text = message,
						TextWrapping = TextWrapping.Wrap
					},
					rememberBox,
					new StackPanel
					{
						Orientation = Orientation.Horizontal,
						HorizontalAlignment = HorizontalAlignment.Right,
						Spacing = 8,
						Margin = new Avalonia.Thickness(0, 8, 0, 0),
						Children = { cancelButton, overwriteButton }
					}
				}
			}
		};

		overwriteButton.Click += (_, _) =>
		{
			result.TrySetResult(new OverwriteDecision(true, rememberBox.IsChecked == true));
			dialog.Close();
		};
		cancelButton.Click += (_, _) =>
		{
			result.TrySetResult(new OverwriteDecision(false, rememberBox.IsChecked == true));
			dialog.Close();
		};
		dialog.Closing += (_, _) => result.TrySetResult(new OverwriteDecision(false, false));

		await dialog.ShowDialog(owner);
		return await result.Task;
	}
}
