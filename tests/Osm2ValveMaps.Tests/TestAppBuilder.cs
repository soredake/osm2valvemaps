using Avalonia;
using Avalonia.Headless;
using Osm2ValveMaps.Gui;

[assembly: AvaloniaTestApplication(typeof(Osm2ValveMaps.Tests.TestAppBuilder))]

namespace Osm2ValveMaps.Tests;

public static class TestAppBuilder
{
	public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
		.UseSkia()
		.UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
		.WithInterFont();
}
