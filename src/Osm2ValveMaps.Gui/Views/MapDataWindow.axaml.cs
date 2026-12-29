using Avalonia.Controls;
using Avalonia.Input;
using Osm2ValveMaps.Gui.ViewModels;

namespace Osm2ValveMaps.Gui.Views;

public partial class MapDataWindow : Window
{
	public MapDataWindow()
	{
		InitializeComponent();
		KeyDown += OnWindowKeyDown;
		Closed += (_, _) => (DataContext as MapDataViewModel)?.CancelAll();
	}

	private void OnWindowKeyDown(object? sender, KeyEventArgs e)
	{
		if (e.Key != Key.Escape || DataContext is not MapDataViewModel vm)
			return;

		if (vm.IsDownloading)
			vm.CancelDownloadCommand.Execute(null);
		else
			vm.CloseCommand.Execute(null);
		e.Handled = true;
	}
}
