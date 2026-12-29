using Osm2ValveMaps.Core;
using Osm2ValveMaps.Gui.Services;
using Osm2ValveMaps.Gui.ViewModels;

namespace Osm2ValveMaps.Tests;

internal sealed class FakeSettingsStore : ISettingsStore
{
	private AppSettings _settings;

	public FakeSettingsStore(AppSettings? initial = null)
	{
		_settings = (initial ?? new AppSettings()).Clone();
	}

	public int SaveCount { get; private set; }
	public AppSettings Current => _settings;

	public AppSettings Load() => _settings.Clone();

	public void Save(AppSettings settings)
	{
		_settings = settings.Clone();
		SaveCount++;
	}
}

internal sealed class FakeDialogService : IDialogService
{
	public string? NextOpenPath { get; set; }
	public string? NextOverturePath { get; set; }
	public string? NextDirectory { get; set; }
	public Action<MapDataViewModel>? OnShowGetMapData { get; set; }
	public int GetMapDataCalls { get; private set; }
	public string? LastOvertureStartDirectory { get; private set; }
	public Queue<OverwriteDecision> OverwriteDecisions { get; } = new();
	public List<string> OverwriteMessages { get; } = [];
	public int ConfirmCalls { get; private set; }
	public int PickOpenCalls { get; private set; }
	public int PickDirectoryCalls { get; private set; }

	public Task<string?> PickOpenFileAsync()
	{
		PickOpenCalls++;
		return Task.FromResult(NextOpenPath);
	}

	public Task<string?> PickOvertureFileAsync(string startDirectory)
	{
		LastOvertureStartDirectory = startDirectory;
		return Task.FromResult(NextOverturePath);
	}

	public Task ShowGetMapDataAsync(MapDataViewModel viewModel)
	{
		GetMapDataCalls++;
		OnShowGetMapData?.Invoke(viewModel);
		return Task.CompletedTask;
	}

	public Task<string?> PickDirectoryAsync(string startDirectory)
	{
		PickDirectoryCalls++;
		return Task.FromResult(NextDirectory);
	}

	public Task<OverwriteDecision> ConfirmOverwriteAsync(string message)
	{
		ConfirmCalls++;
		OverwriteMessages.Add(message);
		OverwriteDecision decision = OverwriteDecisions.Count > 0
			? OverwriteDecisions.Dequeue()
			: new OverwriteDecision(false, false);
		return Task.FromResult(decision);
	}
}

/// <summary>Wraps the real conversion service and can block analysis or export until cancelled.</summary>
internal sealed class ControlledConversionService : IConversionService
{
	private readonly ConversionService _inner = new();

	public bool BlockLoad { get; set; }
	public bool BlockAnalysis { get; set; }
	public bool BlockExport { get; set; }
	public TaskCompletionSource LoadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
	public TaskCompletionSource AnalysisStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
	public TaskCompletionSource ExportStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public LoadedMap Load(string inputPath, CancellationToken ct = default, IProgress<ConversionProgress>? progress = null)
	{
		if (!BlockLoad)
			return _inner.Load(inputPath, ct, progress);

		LoadStarted.TrySetResult();
		Task.Delay(Timeout.Infinite, ct).GetAwaiter().GetResult();
		return _inner.Load(inputPath, ct, progress);
	}

	public ConversionAnalysis Analyze(
		LoadedMap map,
		MapOptions options,
		CancellationToken ct = default,
		IProgress<ConversionProgress>? progress = null)
	{
		if (!BlockAnalysis)
			return _inner.Analyze(map, options, ct, progress);

		AnalysisStarted.TrySetResult();
		Task.Delay(Timeout.Infinite, ct).GetAwaiter().GetResult();
		return _inner.Analyze(map, options, ct, progress);
	}

	public ConversionResult Convert(
		LoadedMap map,
		ConversionRequest request,
		CancellationToken ct = default,
		IProgress<ConversionProgress>? progress = null)
	{
		if (!BlockExport)
			return _inner.Convert(map, request, ct, progress);

		ExportStarted.TrySetResult();
		Task.Delay(Timeout.Infinite, ct).GetAwaiter().GetResult();
		return _inner.Convert(map, request, ct, progress);
	}
}

internal sealed class ActionProgress<T> : IProgress<T>
{
	private readonly Action<T> _handler;

	public ActionProgress(Action<T> handler) => _handler = handler;

	public void Report(T value) => _handler(value);
}
