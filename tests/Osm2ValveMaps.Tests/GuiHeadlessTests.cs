using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Osm2ValveMaps.Core;
using Osm2ValveMaps.Core.Acquisition;
using Osm2ValveMaps.Gui.Controls;
using Osm2ValveMaps.Gui.Services;
using Osm2ValveMaps.Gui.ViewModels;
using Osm2ValveMaps.Gui.Views;

namespace Osm2ValveMaps.Tests;

[CollectionDefinition(Name)]
public sealed class HeadlessCollection : ICollectionFixture<HeadlessFixture>
{
	public const string Name = "Avalonia headless";
}

public sealed class HeadlessFixture : IDisposable
{
	public HeadlessUnitTestSession Session { get; } =
		HeadlessUnitTestSession.GetOrStartForAssembly(typeof(TestAppBuilder).Assembly);

	public void Dispose() => Session.Dispose();
}

[Collection(HeadlessCollection.Name)]
public class GuiHeadlessTests
{
	private readonly HeadlessFixture _fixture;

	public GuiHeadlessTests(HeadlessFixture fixture) => _fixture = fixture;

	[Fact]
	public async Task MainWindow_ConstructsAndRenders()
	{
		await _fixture.Session.Dispatch(() =>
		{
			var viewModel = new MainWindowViewModel(new ConversionService(), new FakeSettingsStore(), new FakeDialogService(), TimeSpan.Zero);
			var window = new MainWindow
			{
				DataContext = viewModel,
				Width = 1100,
				Height = 760
			};

			window.Show();
			Assert.NotNull(window.CaptureRenderedFrame());
			window.Close();
		}, CancellationToken.None);
	}

	[Fact]
	public async Task MapDataWindow_ConstructsAndRenders()
	{
		await _fixture.Session.Dispatch(() =>
		{
			var viewModel = new MapDataViewModel(new StubDataAcquisitionService(), new FakeDialogService(),
				Path.GetTempPath(), "map");
			viewModel.MinLatText = "47.49";
			viewModel.MaxLatText = "47.51";
			viewModel.MinLonText = "19.03";
			viewModel.MaxLonText = "19.06";
			var window = new MapDataWindow
			{
				DataContext = viewModel,
				Width = 760,
				Height = 820
			};

			window.Show();
			Assert.NotNull(window.CaptureRenderedFrame());
			Assert.Equal("map", viewModel.FileName);
			window.Close();
		}, CancellationToken.None);
	}

	private sealed class StubDataAcquisitionService : IDataAcquisitionService
	{
		public Task<IReadOnlyList<PlaceSearchResult>> SearchPlacesAsync(string query, CancellationToken ct = default) =>
			Task.FromResult<IReadOnlyList<PlaceSearchResult>>([]);

		public Task<DataDownloadResult> DownloadAsync(
			DataDownloadRequest request,
			IProgress<DataDownloadProgress>? progress = null,
			CancellationToken ct = default) =>
			throw new NotSupportedException();
	}

	[Fact]
	public async Task MapPreviewControl_RendersAndHandlesPanAndZoom()
	{
		using var temp = new TempDirectory();
		string input = temp.File("building.osm");
		File.WriteAllText(input, TestHelpers.SimpleOsm);
		var service = new ConversionService();
		LoadedMap map = service.Load(input);
		ConversionPreview preview = service.Analyze(map, new MapOptions()).Preview;

		await _fixture.Session.Dispatch(() =>
		{
			var control = new MapPreviewControl
			{
				Preview = preview,
				Width = 800,
				Height = 600
			};
			var window = new Window
			{
				Content = control,
				Width = 800,
				Height = 600
			};
			window.Show();

			Assert.NotNull(window.CaptureRenderedFrame());

			window.MouseWheel(new Point(400, 300), new Vector(0, 1));
			window.MouseDown(new Point(400, 300), MouseButton.Left);
			window.MouseMove(new Point(460, 340));
			window.MouseUp(new Point(460, 340), MouseButton.Left);
			control.ResetView();

			Assert.NotNull(window.CaptureRenderedFrame());
			window.Close();
		}, CancellationToken.None);
	}

	[Fact]
	public async Task Building3DPreviewControl_RendersLayersAndHandlesOrbit()
	{
		using var temp = new TempDirectory();
		string input = temp.File("layers.osm");
		File.WriteAllText(input, TestHelpers.LayeredOsm);
		var service = new ConversionService();
		LoadedMap map = service.Load(input);
		ConversionPreview preview = service.Analyze(map, new MapOptions()).Preview;

		await _fixture.Session.Dispatch(() =>
		{
			var control = new Building3DPreviewControl
			{
				Preview = preview,
				Width = 800,
				Height = 600
			};
			var window = new Window
			{
				Content = control,
				Width = 800,
				Height = 600
			};
			window.Show();

			Assert.NotNull(window.CaptureRenderedFrame());

			// Every imported layer reaches the 3D scene.
			Assert.True(control.GroundFaceCount > 0, "landuse/vegetation/water/indoor ground faces");
			Assert.True(control.GroundLineCount > 0, "road/waterway/railway ground lines");
			Assert.True(control.SolidFaceCount > 0, "building/barrier solid faces");
			Assert.True(control.ElevatedLineCount > 0, "power line/boundary/route/indoor passage lines");
			Assert.True(control.MarkerCount > 0, "tree/amenity/node/restriction/spawn/light markers");

			// Orbit yaw and pitch.
			window.MouseDown(new Point(400, 300), MouseButton.Left);
			window.MouseMove(new Point(520, 240));
			window.MouseUp(new Point(520, 240), MouseButton.Left);
			Assert.NotNull(window.CaptureRenderedFrame());

			// Pan with Shift + left drag, then zoom and reset.
			window.MouseDown(new Point(400, 300), MouseButton.Left, RawInputModifiers.Shift);
			window.MouseMove(new Point(340, 330));
			window.MouseUp(new Point(340, 330), MouseButton.Left);
			window.MouseWheel(new Point(400, 300), new Vector(0, 1));
			window.MouseWheel(new Point(400, 300), new Vector(0, -1));
			Assert.NotNull(window.CaptureRenderedFrame());

			control.ResetView();
			Assert.NotNull(window.CaptureRenderedFrame());
			window.Close();
		}, CancellationToken.None);
	}
}
