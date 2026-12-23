using Avalonia.Controls;

namespace Osm2ValveMaps.Gui.Views;

public partial class MainWindow : Window
{
	public MainWindow()
	{
		InitializeComponent();
	}

	private void OnPreviewModeClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
	{
		if (DataContext is ViewModels.MainWindowViewModel viewModel && sender is Avalonia.Controls.Button button
			&& bool.TryParse(button.CommandParameter?.ToString(), out bool is3D))
			viewModel.Is3DPreview = is3D;
	}
}
