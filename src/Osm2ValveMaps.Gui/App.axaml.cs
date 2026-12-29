using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Osm2ValveMaps.Core;
using Osm2ValveMaps.Core.Acquisition;
using Osm2ValveMaps.Gui.Services;
using Osm2ValveMaps.Gui.ViewModels;
using Osm2ValveMaps.Gui.Views;

namespace Osm2ValveMaps.Gui;

public partial class App : Application
{
	public override void Initialize()
	{
		AvaloniaXamlLoader.Load(this);
	}

	public override void OnFrameworkInitializationCompleted()
	{
		if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
		{
			var window = new MainWindow();
			var dialogs = new AvaloniaDialogService(() => window);
			var settings = new JsonSettingsStore();
			window.DataContext = new MainWindowViewModel(
				new ConversionService(), settings, dialogs, dataService: new DataAcquisitionService());
			desktop.MainWindow = window;
		}

		base.OnFrameworkInitializationCompleted();
	}
}
