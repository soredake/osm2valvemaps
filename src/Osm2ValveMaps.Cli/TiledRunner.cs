using System.Globalization;
using System.Text;
using System.Text.Json;

using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Cli;

internal sealed record TiledRunRequest(
	string InputPath,
	LoadedMap Loaded,
	MapOptions MapOptions,
	MapOptions VmfOptions,
	bool ExportMap,
	bool ExportVmf,
	bool ExportObj,
	bool LinkCampaign,
	int FaceBudget,
	bool Compile,
	MapTarget CompileTarget,
	CompileOptions CompileOptions);

/// <summary>Exports one budget-aware tile set and optional campaign links from the CLI.</summary>
internal static class TiledRunner
{
	public static int Run(
		TiledRunRequest request,
		ConversionService conversionService,
		CompilationService compilationService,
		TextWriter stdout,
		TextWriter stderr)
	{
		OsmMap map = request.Loaded.Map;
		string inputDirectory = Path.GetDirectoryName(request.InputPath) ?? string.Empty;
		string stem = Path.GetFileNameWithoutExtension(request.InputPath);

		MapTilePlan tilePlan;
		IReadOnlyDictionary<string, IReadOnlyList<CampaignGate>>? campaign = null;
		try
		{
			tilePlan = TilePlanner.Plan(map, request.MapOptions, request.FaceBudget);
			if (request.LinkCampaign)
				campaign = CampaignPlanner.Plan(map, tilePlan, request.MapOptions, stem);
		}
		catch (Exception ex) when (ex is MapLimitException or ArgumentException)
		{
			stderr.WriteLine($"error: {ex.Message}");
			return 1;
		}

		stdout.WriteLine($"Tiles: {tilePlan.Tiles.Count} (face budget {tilePlan.FaceBudget})");
		foreach (MapTile tile in tilePlan.Tiles)
		{
			stdout.WriteLine(string.Create(
				CultureInfo.InvariantCulture,
				$"tile {tile.Name}: {tile.BuildingCount} buildings, estimated {tile.EstimatedFaceDefinitions}/{tilePlan.FaceBudget} faces"));
			if (tile.ExceedsBudget)
			{
				stderr.WriteLine(string.Create(
					CultureInfo.InvariantCulture,
					$"warning: tile {tile.Name} is estimated at {tile.EstimatedFaceDefinitions} faces, above the {tilePlan.FaceBudget} face budget; no smaller spatial split was possible."));
			}
		}

		string? compileError = ValidateCompile(request);
		if (compileError is not null)
		{
			stderr.WriteLine($"error: {compileError}");
			return 1;
		}

		var plans = new List<TilePaths>(tilePlan.Tiles.Count);
		var compilePlans = new Dictionary<string, CompilationPlan>();
		foreach (MapTile tile in tilePlan.Tiles)
		{
			string suffix = $"{stem}_{tile.Name}";
			var paths = new TilePaths(
				tile,
				Path.Combine(inputDirectory, suffix + ".obj"),
				Path.Combine(inputDirectory, suffix + ".map"),
				Path.Combine(inputDirectory, suffix + ".vmf"));
			plans.Add(paths);

			if (request.Compile)
			{
				MapTarget compileTarget = request.CompileTarget;
				bool compileFromVmf = TargetProfile.From(compileTarget).Family == EngineFamily.Source;
				string sourcePath = compileFromVmf ? paths.VmfPath : paths.MapPath;
				CompilePlanResult planResult = compilationService.Plan(
					request.MapOptions.WithBounds(tile.Bounds).WithTarget(compileTarget),
					sourcePath,
					request.CompileOptions);
				if (planResult.Plan is null)
				{
					foreach (ConversionIssue issue in planResult.Issues)
						stderr.WriteLine($"error: {issue.Message}");
					return 1;
				}

				compilePlans[tile.Name] = planResult.Plan;
			}
		}

		try
		{
			foreach (TilePaths paths in plans)
			{
				MapTile tile = paths.Tile;
				MapOptions tileMapOptions = request.MapOptions.WithBounds(tile.Bounds);
				MapOptions tileVmfOptions = request.VmfOptions.WithBounds(tile.Bounds);
				MapOptions tileObjOptions = request.MapOptions.WithBounds(tile.Bounds);
				if (campaign is not null && campaign.TryGetValue(tile.Name, out IReadOnlyList<CampaignGate>? gates))
					tileMapOptions.CampaignGates = gates;

				var jobs = new List<ConversionJob>();
				if (request.ExportObj)
					jobs.Add(new ConversionJob(ExportFormat.Obj, tileObjOptions, paths.ObjPath));
				if (request.ExportMap)
					jobs.Add(new ConversionJob(ExportFormat.Map, tileMapOptions, paths.MapPath));
				if (request.ExportVmf)
					jobs.Add(new ConversionJob(ExportFormat.Vmf, tileVmfOptions, paths.VmfPath));

				ConversionResult result = conversionService.Convert(
					request.Loaded,
					new ConversionRequest(jobs, OverwriteExisting: true));
				ConversionIssue? failure = result.Issues.FirstOrDefault(issue => issue.Severity == IssueSeverity.Error);
				if (failure is not null)
				{
					stderr.WriteLine($"error: {tile.Name}: {failure.Message}");
					return 1;
				}

				foreach (ConversionFileResult file in result.Files)
					stdout.WriteLine($"{FormatPrefix(file.Format)}: {file.Summary} -> {file.Path}");

				if (compilePlans.TryGetValue(tile.Name, out CompilationPlan? compilePlan))
				{
					stdout.WriteLine($"compile: {compilePlan.ToolchainName} ({compilePlan.Profile.Name}) -> {compilePlan.OutputBspPath}");
					CompilationResult compileResult = compilationService.Compile(compilePlan, progress: new CompileProgressWriter(stdout));
					ConversionIssue? compileFailure = compileResult.Issues.FirstOrDefault(issue => issue.Severity == IssueSeverity.Error);
					if (compileFailure is not null)
					{
						stderr.WriteLine($"error: {tile.Name}: {compileFailure.Message}");
						return 1;
					}

					stdout.WriteLine($"bsp: {compileResult.OutputPath}");
				}
			}

			string manifestPath = Path.Combine(inputDirectory, $"{stem}.tiles.json");
			WriteManifest(manifestPath, stem, tilePlan, campaign);
			stdout.WriteLine($"tiles: {tilePlan.Tiles.Count} tile(s) -> {manifestPath}");
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
		{
			stderr.WriteLine($"error: {ex.Message}");
			return 1;
		}

		return 0;
	}

	private static string? ValidateCompile(TiledRunRequest request)
	{
		if (!request.Compile)
			return null;

		MapTarget compileTarget = request.CompileTarget;
		TargetProfile profile = TargetProfile.From(compileTarget);
		bool compileFromVmf = profile.Family == EngineFamily.Source;
		if (compileFromVmf && !request.ExportVmf)
			return $"Compiling for profile '{profile.Name}' requires VMF output. Do not pass -novmf with --compile.";
		if (!compileFromVmf && !request.ExportMap)
			return $"Compiling for profile '{profile.Name}' requires MAP output. Pass -map with --compile.";
		return null;
	}

	private static void WriteManifest(
		string path,
		string stem,
		MapTilePlan plan,
		IReadOnlyDictionary<string, IReadOnlyList<CampaignGate>>? campaign)
	{
		using var stream = File.Create(path);
		using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
		{
			writer.WriteStartObject();
			writer.WriteString("source", stem + ".osm");
			writer.WriteBoolean("linked", campaign is not null);
			writer.WriteNumber("faceBudget", plan.FaceBudget);
			writer.WritePropertyName("region");
			WriteBounds(writer, plan.Region);
			writer.WriteStartArray("tiles");
			foreach (MapTile tile in plan.Tiles)
			{
				writer.WriteStartObject();
				writer.WriteString("name", tile.Name);
				writer.WriteString("map", $"{stem}_{tile.Name}");
				writer.WritePropertyName("bounds");
				WriteBounds(writer, tile.Bounds);
				writer.WriteNumber("buildings", tile.BuildingCount);
				writer.WriteNumber("estimatedFaces", tile.EstimatedFaceDefinitions);
				writer.WriteBoolean("exceedsBudget", tile.ExceedsBudget);
				writer.WriteStartArray("links");
				if (campaign is not null && campaign.TryGetValue(tile.Name, out IReadOnlyList<CampaignGate>? gates))
				{
					foreach (CampaignGate gate in gates)
					{
						writer.WriteStartObject();
						writer.WriteString("map", gate.TargetMap);
						writer.WriteString("landmark", gate.LandmarkName);
						writer.WriteEndObject();
					}
				}

				writer.WriteEndArray();
				writer.WriteEndObject();
			}

			writer.WriteEndArray();
			writer.WriteEndObject();
		}

		stream.WriteByte((byte)'\n');
	}

	private static void WriteBounds(Utf8JsonWriter writer, GeoBounds bounds)
	{
		writer.WriteStartObject();
		writer.WriteNumber("minLat", bounds.MinLat);
		writer.WriteNumber("maxLat", bounds.MaxLat);
		writer.WriteNumber("minLon", bounds.MinLon);
		writer.WriteNumber("maxLon", bounds.MaxLon);
		writer.WriteEndObject();
	}

	private static string FormatPrefix(ExportFormat format) => format switch
	{
		ExportFormat.Obj => "obj",
		ExportFormat.Map => "map",
		ExportFormat.Vmf => "vmf",
		_ => format.ToString().ToLowerInvariant()
	};

	private sealed record TilePaths(MapTile Tile, string ObjPath, string MapPath, string VmfPath);

	private sealed class CompileProgressWriter(TextWriter stdout) : IProgress<ConversionProgress>
	{
		public void Report(ConversionProgress value)
		{
			if (value.Phase != ConversionPhase.Completed)
				stdout.WriteLine($"compile: {value.Message}");
		}
	}
}
