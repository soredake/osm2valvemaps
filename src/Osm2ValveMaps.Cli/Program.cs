using System.Globalization;
using System.Text.Json;

using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Cli;

public static class Program
{
	public static int Main(string[] args)
	{
		return Run(args, Console.Out, Console.Error);
	}

	/// <summary>Runs the command line interface. Kept separate from <see cref="Main"/> so it can be tested.</summary>
	public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
	{
		ArgumentNullException.ThrowIfNull(args);
		ArgumentNullException.ThrowIfNull(stdout);
		ArgumentNullException.ThrowIfNull(stderr);

		if (args.Length == 0)
		{
			Usage(stdout);
			return 0;
		}

		if (args.Any(a => a is "-h" or "--help"))
		{
			Usage(stdout);
			return 0;
		}

		if (args.Any(a => a == "--version"))
		{
			stdout.WriteLine(typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "unknown");
			return 0;
		}

		if (!TryParseArguments(args, out CliOptions? cli, out string? error))
		{
			stderr.WriteLine($"error: {error}");
			Usage(stderr);
			return 1;
		}

		CliOptions options = cli!;
		if (options.InputPath is null)
		{
			stderr.WriteLine("error: You must provide the input .osm or .osm.pbf file.");
			Usage(stderr);
			return 1;
		}

		if (!options.InputPath.EndsWith(".osm", StringComparison.OrdinalIgnoreCase)
			&& !options.InputPath.EndsWith(".osm.pbf", StringComparison.OrdinalIgnoreCase)
			&& !options.InputPath.EndsWith(".pbf", StringComparison.OrdinalIgnoreCase))
		{
			stderr.WriteLine("error: The input file must have an .osm or .pbf extension.");
			return 1;
		}

		if (!File.Exists(options.InputPath))
		{
			stderr.WriteLine($"error: Input file not found: {options.InputPath}");
			return 1;
		}

		if (!options.ExportVmf && !options.ExportObj && !options.ExportMap)
		{
			stderr.WriteLine("error: -novmf is only valid if -obj or -map is specified.");
			Usage(stderr);
			return 1;
		}

		try
		{
			options.Map.Validate();
		}
		catch (ArgumentException ex)
		{
			stderr.WriteLine($"error: {ex.Message}");
			return 1;
		}

		var service = new ConversionService();
		LoadedMap loaded;
		try
		{
			loaded = service.Load(options.InputPath);
		}
		catch (OsmFormatException ex)
		{
			stderr.WriteLine($"error: {ex.Message}");
			return 1;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			stderr.WriteLine($"error: Could not read '{options.InputPath}': {ex.Message}");
			return 1;
		}

		if (options.OverturePaths.Count > 0)
		{
			var overtureRecords = new List<OvertureBuildingRecord>();
			foreach (string overturePath in options.OverturePaths)
			{
				try
				{
					overtureRecords.AddRange(OvertureBuildingEnricher.ParseOvertureGeoJson(File.ReadAllText(overturePath)));
				}
				catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
				{
					stderr.WriteLine($"error: Could not read Overture file '{overturePath}': {ex.Message}");
					return 1;
				}
			}

			loaded = loaded.WithMap(OvertureBuildingEnricher.EnrichMap(loaded.Map, overtureRecords, options.AddOvertureBuildings));
		}

		OsmMap map = loaded.Map;
		string inputStem = Path.GetFileNameWithoutExtension(options.InputPath);
		string mapName = MapNaming.ToMapName(inputStem, map.Bounds);
		if (!string.Equals(mapName, inputStem, StringComparison.Ordinal))
		{
			options.Map.SourceDisplayName = inputStem;
			stderr.WriteLine($"note: map files are named '{mapName}'; '{inputStem}' cannot be passed to the game's +map command, so it was transliterated.");
		}

		// An explicit --profile applies to every exported format. Without one, .map uses the GoldSrc
		// default (hl1) and VMF uses the Source default (hl2), so the historical "-map" / VMF commands
		// keep producing sensible outputs for their respective engines.
		MapOptions mapOptions = options.Map.WithTarget(options.RequestedProfile ?? MapTarget.Hl1);
		MapOptions vmfOptions = options.Map.WithTarget(options.RequestedProfile ?? MapTarget.Hl2);

		CompileOptions compileOptions = new()
		{
			ToolsDirectory = options.ToolsDirectory,
			GameDirectory = options.GameDirectory,
			MapsDirectory = options.MapsDirectory,
			RunVisibility = !options.NoVis,
			RunLighting = !options.NoRad,
			Threads = options.Threads,
			SuppressConsole = options.SuppressConsole,
			FastVis = options.FastVis,
			FastRad = options.FastRad,
			VisMaxDistance = options.VisMaxDistance,
			LowMemoryRad = options.LowMemoryRad,
			TexDataKb = options.TexDataKb,
			LightDataKb = options.LightDataKb,
			Verbose = options.Verbose,
			OnlyEntities = options.OnlyEntities,
			IncrementalRad = options.IncrementalRad,
		};

		if (options.TileAuto)
		{
			MapTarget compileTarget = options.RequestedProfile ?? (options.ExportMap ? MapTarget.Hl1 : MapTarget.Hl2);
			return TiledRunner.Run(
				new TiledRunRequest(
					options.InputPath,
					loaded,
					mapOptions,
					vmfOptions,
					options.ExportMap,
					options.ExportVmf,
					options.ExportObj,
					options.LinkCampaign,
					options.TileMaxFaces,
					options.TileMaxClipnodes,
					options.Compile,
					compileTarget,
					compileOptions,
					options.Stats),
				service,
				new CompilationService(),
				stdout,
				stderr);
		}

		ConversionAnalysis analysis = service.Analyze(loaded, mapOptions);

		stdout.WriteLine($"version {map.Version}");
		stdout.WriteLine(string.Create(
			CultureInfo.InvariantCulture,
			$"Bounds: lat {map.Bounds.MinLat}..{map.Bounds.MaxLat}, lon {map.Bounds.MinLon}..{map.Bounds.MaxLon}"));
		stdout.WriteLine($"Nodes: {map.Nodes.Count}");
		stdout.WriteLine($"Buildings: {analysis.Preview.Buildings.Count}");
		if (map.SkippedBuildings + analysis.SkippedBuildings > 0)
			stdout.WriteLine($"Skipped buildings: {map.SkippedBuildings + analysis.SkippedBuildings}");

		int warningLimit = options.Verbose ? int.MaxValue : 20;
		foreach (string warning in analysis.Warnings.Take(warningLimit))
			stderr.WriteLine($"warning: {warning}");
		if (!options.Verbose && analysis.Warnings.Count > 20)
			stderr.WriteLine($"warning: {analysis.Warnings.Count - 20} more warning(s) omitted. Pass --verbose to show all warnings.");

		string inputDirectory = Path.GetDirectoryName(options.InputPath) ?? string.Empty;
		string objPath = Path.Combine(inputDirectory, mapName + ".obj");
		string mapPath = Path.Combine(inputDirectory, mapName + ".map");
		string vmfPath = Path.Combine(inputDirectory, mapName + ".vmf");

		CompilationService compilationService = new();
		CompilationPlan? compilePlan = null;
		if (options.Compile)
		{
			// Without an explicit --profile, compiling follows the primary exported format.
			MapTarget compileTarget = options.RequestedProfile ?? (options.ExportMap ? MapTarget.Hl1 : MapTarget.Hl2);
			TargetProfile compileProfile = TargetProfile.From(compileTarget);
			bool compileFromVmf = compileProfile.Family == EngineFamily.Source;
			string compileSourcePath = compileFromVmf ? vmfPath : mapPath;
			if (compileFromVmf && !options.ExportVmf)
			{
				stderr.WriteLine($"error: Compiling for profile '{compileProfile.Name}' requires VMF output. Do not pass -novmf with --compile.");
				return 1;
			}

			if (!compileFromVmf && !options.ExportMap)
			{
				stderr.WriteLine($"error: Compiling for profile '{compileProfile.Name}' requires MAP output. Pass -map with --compile.");
				return 1;
			}

			CompilePlanResult planResult = compilationService.Plan(options.Map.WithTarget(compileTarget), compileSourcePath, compileOptions);
			if (planResult.Plan is null)
			{
				foreach (ConversionIssue issue in planResult.Issues)
				{
					stderr.WriteLine($"error: {issue.Message}");
				}

				return 1;
			}

			compilePlan = planResult.Plan;
		}

		var jobs = new List<ConversionJob>();
		if (options.ExportObj)
			jobs.Add(new ConversionJob(ExportFormat.Obj, options.Map, objPath));
		if (options.ExportMap)
			jobs.Add(new ConversionJob(ExportFormat.Map, mapOptions, mapPath));
		if (options.ExportVmf)
			jobs.Add(new ConversionJob(ExportFormat.Vmf, vmfOptions, vmfPath));

		try
		{
			ConversionResult result = service.Convert(loaded, new ConversionRequest(jobs, OverwriteExisting: true));
			ConversionIssue? failure = result.Issues.FirstOrDefault(issue => issue.Severity == IssueSeverity.Error);
			if (failure is not null)
			{
				stderr.WriteLine($"error: {failure.Message}");
				return 1;
			}

			foreach (ConversionIssue issue in result.Issues)
			{
				if (issue.Severity == IssueSeverity.Warning)
					stderr.WriteLine($"warning: {issue.Message}");
			}

			foreach (ConversionFileResult file in result.Files)
			{
				string prefix = file.Format switch
				{
					ExportFormat.Obj => "obj",
					ExportFormat.Map => "map",
					ExportFormat.Vmf => "vmf",
					_ => file.Format.ToString().ToLowerInvariant()
				};
				stdout.WriteLine($"{prefix}: {file.Summary} -> {file.Path}");
				if (options.Stats)
					WriteStats(stdout, file);
			}

			if (compilePlan is not null)
			{
				stdout.WriteLine($"compile: {compilePlan.ToolchainName} ({compilePlan.Profile.Name}) -> {compilePlan.OutputBspPath}");
				if (compilePlan.Family == EngineFamily.GoldSrc && compilePlan.SourceFormat == ExportFormat.Map)
				{
					string? risk = MapGeometryProbe.DescribeClipnodeRisk(compilePlan.SourcePath);
					if (risk is not null)
						stderr.WriteLine($"warning: {risk}");
				}

				CompilationResult compileResult = compilationService.Compile(compilePlan, progress: new CompileProgressWriter(stdout));
				if (options.Verbose)
					WriteVerboseCompilation(stdout, compileResult);
				ConversionIssue? compileFailure = compileResult.Issues.FirstOrDefault(issue => issue.Severity == IssueSeverity.Error);
				if (compileFailure is not null)
				{
					stderr.WriteLine($"error: {compileFailure.Message}");
					return 1;
				}

				stdout.WriteLine($"bsp: {compileResult.OutputPath}");
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
		{
			stderr.WriteLine($"error: {ex.Message}");
			return 1;
		}

		return 0;
	}

	private static bool TryParseArguments(string[] args, out CliOptions? options, out string? error)
	{
		options = null;
		error = null;
		var cli = new CliOptions();

		for (int i = 0; i < args.Length; i++)
		{
			string argument = args[i];
			string name = argument;
			string? inlineValue = null;
			if (argument.StartsWith("--", StringComparison.Ordinal))
			{
				int equals = argument.IndexOf('=');
				if (equals > 2)
				{
					name = argument[..equals];
					inlineValue = argument[(equals + 1)..];
				}
			}

			string lowered = name.ToLowerInvariant();
			switch (lowered)
			{
				case "-obj":
				case "--obj":
					RejectInlineValue(lowered, inlineValue, ref error);
					if (error is not null) return false;
					cli.ExportObj = true;
					break;
				case "-map":
				case "--map":
					RejectInlineValue(lowered, inlineValue, ref error);
					if (error is not null) return false;
					cli.ExportMap = true;
					break;
				case "-novmf":
				case "--novmf":
					RejectInlineValue(lowered, inlineValue, ref error);
					if (error is not null) return false;
					cli.ExportVmf = false;
					break;
				case "--scale":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string scaleText, out error))
						return false;
					if (!double.TryParse(scaleText, NumberStyles.Float, CultureInfo.InvariantCulture, out double scale)
						|| !double.IsFinite(scale) || scale <= 0)
					{
						error = $"Invalid --scale value '{scaleText}'. Expected a finite number greater than zero.";
						return false;
					}
					cli.Map.Scale = scale;
					break;
				case "--rotation":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string rotationText, out error))
						return false;
					if (!double.TryParse(rotationText, NumberStyles.Float, CultureInfo.InvariantCulture, out double rotation)
						|| !double.IsFinite(rotation))
					{
						error = $"Invalid --rotation value '{rotationText}'. Expected a finite number of degrees.";
						return false;
					}
					cli.Map.RotationDegrees = rotation;
					break;
				case "--profile":
				case "--target":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string profileText, out error))
						return false;
					if (!TargetProfile.TryParse(profileText, out MapTarget profile))
					{
						error = $"Unknown --profile '{profileText}'. Expected hl1, cs16, sven, xash, or hl2.";
						return false;
					}
					cli.RequestedProfile = profile;
					break;
				case "--bounds":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string boundsText, out error))
						return false;
					if (!TryParseBounds(boundsText, out GeoBounds bounds))
					{
						error = $"Invalid --bounds value '{boundsText}'. Expected minLat,minLon,maxLat,maxLon (south,west,north,east).";
						return false;
					}
					cli.Map.Bounds = bounds;
					break;
				case "--import-roads":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string importRoadsText, out error))
						return false;
					if (!bool.TryParse(importRoadsText, out bool importRoads))
					{
						error = $"Invalid --import-roads value '{importRoadsText}'. Expected true or false.";
						return false;
					}
					cli.Map.ImportRoads = importRoads;
					break;
				case "--no-import-roads":
					RejectInlineValue(lowered, inlineValue, ref error);
					if (error is not null) return false;
					cli.Map.ImportRoads = false;
					break;
				case "--func-detail":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string funcDetailText, out error))
						return false;
					if (!bool.TryParse(funcDetailText, out bool funcDetail))
					{
						error = $"Invalid --func-detail value '{funcDetailText}'. Expected true or false.";
						return false;
					}
					cli.Map.FuncDetail = funcDetail;
					break;
				case "--no-func-detail":
					RejectInlineValue(lowered, inlineValue, ref error);
					if (error is not null) return false;
					cli.Map.FuncDetail = false;
					break;
				case "--import-vegetation":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string importVegetationText, out error))
						return false;
					if (!bool.TryParse(importVegetationText, out bool importVegetation))
					{
						error = $"Invalid --import-vegetation value '{importVegetationText}'. Expected true or false.";
						return false;
					}
					cli.Map.ImportVegetation = importVegetation;
					break;
				case "--no-import-vegetation":
					RejectInlineValue(lowered, inlineValue, ref error);
					if (error is not null) return false;
					cli.Map.ImportVegetation = false;
					break;
				case "--layers":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string layersText, out error))
						return false;
					if (!OsmLayers.TryParseSet(layersText, out OsmLayerSet layers))
					{
						error = $"Invalid --layers value '{layersText}'. Expected 'all', 'none', a comma-separated layer list, or '+'/'-' toggles of: {string.Join(", ", OsmLayers.AllInOrder.Select(OsmLayers.MachineName))}.";
						return false;
					}
					cli.Map.Layers = layers;
					break;
				case "--no-layers":
					RejectInlineValue(lowered, inlineValue, ref error);
					if (error is not null) return false;
					cli.Map.Layers = OsmLayerSet.None;
					break;
				case "--overture":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string overturePath, out error))
						return false;
					if (string.IsNullOrWhiteSpace(overturePath))
					{
						error = "Invalid --overture value ''. Expected a GeoJSON or GeoJSONSeq file path.";
						return false;
					}
					cli.OverturePaths.Add(overturePath);
					break;
				case "--overture-buildings":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string overtureBuildingsText, out error))
						return false;
					if (!bool.TryParse(overtureBuildingsText, out bool addOvertureBuildings))
					{
						error = $"Invalid --overture-buildings value '{overtureBuildingsText}'. Expected true or false.";
						return false;
					}
					cli.AddOvertureBuildings = addOvertureBuildings;
					cli.OvertureBuildingsSpecified = true;
					break;
				case "--no-overture-buildings":
					RejectInlineValue(lowered, inlineValue, ref error);
					if (error is not null) return false;
					cli.AddOvertureBuildings = false;
					cli.OvertureBuildingsSpecified = true;
					break;
				case "--tile":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string tileText, out error))
						return false;
					if (!string.Equals(tileText, "auto", StringComparison.OrdinalIgnoreCase))
					{
						error = $"Unsupported --tile mode '{tileText}'. Expected auto.";
						return false;
					}
					cli.TileAuto = true;
					break;
				case "--tile-max-faces":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string tileFacesText, out error))
						return false;
					if (!int.TryParse(tileFacesText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int tileFaces) || tileFaces <= MapTilePlan.ShellFaceDefinitions)
					{
						error = $"Invalid --tile-max-faces value '{tileFacesText}'. Expected an integer greater than {MapTilePlan.ShellFaceDefinitions}.";
						return false;
					}
					cli.TileMaxFaces = tileFaces;
					cli.TileMaxFacesSpecified = true;
					break;
				case "--tile-max-clipnodes":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string tileClipText, out error))
						return false;
					if (!int.TryParse(tileClipText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int tileClips) || tileClips < 512)
					{
						error = $"Invalid --tile-max-clipnodes value '{tileClipText}'. Expected an integer of at least 512.";
						return false;
					}
					cli.TileMaxClipnodes = tileClips;
					cli.TileMaxClipnodesSpecified = true;
					break;
				case "--link":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string linkText, out error))
						return false;
					if (!string.Equals(linkText, "campaign", StringComparison.OrdinalIgnoreCase))
					{
						error = $"Unsupported --link mode '{linkText}'. Expected campaign.";
						return false;
					}
					cli.LinkCampaign = true;
					break;
				case "--wad":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string wadText, out error))
						return false;
					cli.Map.Wad = wadText;
					break;
				case "--compile":
					RejectInlineValue(lowered, inlineValue, ref error);
					if (error is not null) return false;
					cli.Compile = true;
					break;
				case "--tools":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string toolsText, out error))
						return false;
					cli.ToolsDirectory = toolsText;
					break;
				case "--game-dir":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string gameDirText, out error))
						return false;
					cli.GameDirectory = gameDirText;
					break;
				case "--maps-dir":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string mapsDirText, out error))
						return false;
					cli.MapsDirectory = mapsDirText;
					break;
				case "--no-vis":
					RejectInlineValue(lowered, inlineValue, ref error);
					if (error is not null) return false;
					cli.NoVis = true;
					break;
				case "--no-rad":
					RejectInlineValue(lowered, inlineValue, ref error);
					if (error is not null) return false;
					cli.NoRad = true;
					break;
				case "-threads":
				case "--threads":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string threadsText, out error))
						return false;
					if (!int.TryParse(threadsText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int threads) || threads <= 0)
					{
						error = $"Invalid --threads value '{threadsText}'. Expected an integer greater than zero.";
						return false;
					}
					cli.Threads = threads;
					cli.ThreadsSpecified = true;
					break;
				case "--console":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string consoleText, out error))
						return false;
					if (!bool.TryParse(consoleText, out bool console))
					{
						error = $"Invalid --console value '{consoleText}'. Expected true or false.";
						return false;
					}
					cli.SuppressConsole = !console; // true = suppress, false = show
					break;
				case "--fast-vis":
					RejectInlineValue(lowered, inlineValue, ref error);
					if (error is not null) return false;
					cli.FastVis = true;
					break;
				case "--fast-rad":
					RejectInlineValue(lowered, inlineValue, ref error);
					if (error is not null) return false;
					cli.FastRad = true;
					break;
				case "--vis-maxdistance":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string visMaxDistText, out error))
						return false;
					if (!int.TryParse(visMaxDistText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int visMaxDist) || visMaxDist <= 0)
					{
						error = $"Invalid --vis-maxdistance value '{visMaxDistText}'. Expected an integer greater than zero.";
						return false;
					}
					cli.VisMaxDistance = visMaxDist;
					break;
				case "--low-memory-rad":
					RejectInlineValue(lowered, inlineValue, ref error);
					if (error is not null) return false;
					cli.LowMemoryRad = true;
					break;
				case "--texdata":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string texDataText, out error))
						return false;
					if (!int.TryParse(texDataText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int texData) || texData <= 0)
					{
						error = $"Invalid --texdata value '{texDataText}'. Expected an integer greater than zero (KB).";
						return false;
					}
					cli.TexDataKb = texData;
					break;
				case "--lightdata":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string lightDataText, out error))
						return false;
					if (!int.TryParse(lightDataText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int lightData) || lightData <= 0)
					{
						error = $"Invalid --lightdata value '{lightDataText}'. Expected an integer greater than zero (KB).";
						return false;
					}
					cli.LightDataKb = lightData;
					break;
				case "--only-ents":
					RejectInlineValue(lowered, inlineValue, ref error);
					if (error is not null) return false;
					cli.OnlyEntities = true;
					break;
				case "--incremental-rad":
					RejectInlineValue(lowered, inlineValue, ref error);
					if (error is not null) return false;
					cli.IncrementalRad = true;
					break;
				case "--stats":
					RejectInlineValue(lowered, inlineValue, ref error);
					if (error is not null) return false;
					cli.Stats = true;
					break;
				case "--verbose":
				case "-verbose":
					RejectInlineValue(lowered, inlineValue, ref error);
					if (error is not null) return false;
					cli.Verbose = true;
					break;
				case "--wall":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string wallText, out error))
						return false;
					cli.Map.Materials.Wall = wallText;
					break;
				case "--roof":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string roofText, out error))
						return false;
					cli.Map.Materials.Roof = roofText;
					break;
				case "--ceiling":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string ceilingText, out error))
						return false;
					cli.Map.Materials.Ceiling = ceilingText;
					break;
				case "--ground":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string groundText, out error))
						return false;
					cli.Map.Materials.Ground = groundText;
					break;
				case "--sky":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string skyText, out error))
						return false;
					cli.Map.Materials.Sky = skyText;
					break;
				case "--road":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string roadText, out error))
						return false;
					cli.Map.Materials.Road = roadText;
					break;
				case "--water":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string waterText, out error))
						return false;
					cli.Map.Materials.Water = waterText;
					break;
				case "--grass":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string grassText, out error))
						return false;
					cli.Map.Materials.Grass = grassText;
					break;
				case "--rail-bed":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string railBedText, out error))
						return false;
					cli.Map.Materials.RailBed = railBedText;
					break;
				case "--rail-steel":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string railSteelText, out error))
						return false;
					cli.Map.Materials.RailSteel = railSteelText;
					break;
				case "--fence":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string fenceText, out error))
						return false;
					cli.Map.Materials.Fence = fenceText;
					break;
				case "--route":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string routeText, out error))
						return false;
					cli.Map.Materials.Route = routeText;
					break;
				default:
					if (argument.StartsWith("-", StringComparison.Ordinal) && argument.Length > 1)
					{
						error = $"Unknown option: {argument}";
						return false;
					}
					if (cli.InputPath is not null)
					{
						error = $"Unexpected argument: {argument}";
						return false;
					}
					cli.InputPath = argument;
					break;
			}
		}

		if (!cli.Compile && (cli.NoVis || cli.NoRad || cli.ThreadsSpecified || cli.ToolsDirectory is not null || cli.GameDirectory is not null || cli.MapsDirectory is not null || cli.OnlyEntities || cli.IncrementalRad))
		{
			error = "Compiler options (--tools, --game-dir, --maps-dir, --no-vis, --no-rad, --threads, --only-ents, --incremental-rad) require --compile.";
			return false;
		}

		if (cli.TileMaxFacesSpecified && !cli.TileAuto)
		{
			error = "--tile-max-faces requires --tile auto.";
			return false;
		}

		if (cli.TileMaxClipnodesSpecified && !cli.TileAuto)
		{
			error = "--tile-max-clipnodes requires --tile auto.";
			return false;
		}

		if (cli.OvertureBuildingsSpecified && cli.OverturePaths.Count == 0)
		{
			error = "--overture-buildings requires --overture <path>.";
			return false;
		}

		if (cli.LinkCampaign)
		{
			if (!cli.TileAuto)
			{
				error = "--link campaign requires --tile auto.";
				return false;
			}

			if (!cli.ExportMap)
			{
				error = "--link campaign requires -map output.";
				return false;
			}

			MapTarget campaignTarget = cli.RequestedProfile ?? MapTarget.Hl1;
			if (campaignTarget is not (MapTarget.Hl1 or MapTarget.Cs16 or MapTarget.Sven or MapTarget.Xash))
			{
				error = "--link campaign supports GoldSrc profiles only (hl1, cs16, sven, xash).";
				return false;
			}

			if (Math.Abs(cli.Map.RotationDegrees) > 1e-9)
			{
				error = "--link campaign requires --rotation 0.";
				return false;
			}
		}

		options = cli;
		return true;
	}

	private static bool TryParseBounds(string text, out GeoBounds bounds)
	{
		bounds = default;
		string[] parts = text.Split(',', StringSplitOptions.TrimEntries);
		if (parts.Length != 4)
			return false;

		if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double minLat)
			|| !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double minLon)
			|| !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double maxLat)
			|| !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double maxLon))
		{
			return false;
		}

		bounds = new GeoBounds(minLat, maxLat, minLon, maxLon);
		return bounds.IsValid;
	}

	private static void RejectInlineValue(string name, string? inlineValue, ref string? error)
	{
		if (inlineValue is not null)
			error = $"Option {name} does not take a value.";
	}

	private static bool TryTakeValue(string option, string? inlineValue, string[] args, ref int index, out string value, out string? error)
	{
		error = null;
		if (inlineValue is not null)
		{
			value = inlineValue;
			return true;
		}

		if (index + 1 >= args.Length)
		{
			value = string.Empty;
			error = $"Option {option} requires a value.";
			return false;
		}

		value = args[++index];
		return true;
	}

	private static void Usage(TextWriter writer)
	{
		writer.WriteLine("OpenStreetMap to Valve map converter: VMF (Source), Valve 220 .map, and OBJ.");
		writer.WriteLine();
		writer.WriteLine("Usage: osm2valvemaps <input.osm|input.osm.pbf> [options]");
		writer.WriteLine();
		writer.WriteLine("Formats (default: VMF only):");
		writer.WriteLine("  -obj                 export Wavefront OBJ and MTL");
		writer.WriteLine("  -map                 export Valve 220 .map");
		writer.WriteLine("  -novmf               do not export VMF (use with -obj or -map)");
		writer.WriteLine();
		writer.WriteLine("Options:");
		writer.WriteLine("  --profile <name>     target profile: hl1, cs16, sven, xash, hl2");
		writer.WriteLine("                       (default: hl1 for .map, hl2 for VMF; explicit profile applies to all)");
		writer.WriteLine("  --scale <factor>     extra scale multiplier applied after the profile HU/m (default 1.0)");
		writer.WriteLine("                       Source: 52.49 HU/m; GoldSrc: 39.37 HU/m");
		writer.WriteLine("  --rotation <deg>     rotate the map counter-clockwise, east toward north (default 0)");
		writer.WriteLine("  --wad <value>        worldspawn wad key value for .map (for example a halflife.wad path)");
		writer.WriteLine("  --wall <name>        wall texture/material override");
		writer.WriteLine("  --roof <name>        roof texture/material override");
		writer.WriteLine("  --ceiling <name>     building underside texture/material override");
		writer.WriteLine("  --ground <name>      ground slab texture/material override");
		writer.WriteLine("  --sky <name>         sky/skybox texture or material override");
		writer.WriteLine("  --road <name>        road surface texture/material override");
		writer.WriteLine("  --water <name>       water surface texture/material override");
		writer.WriteLine("  --grass <name>       grass/meadow texture/material override");
		writer.WriteLine("  --rail-bed <name>    railway ballast texture/material override");
		writer.WriteLine("  --rail-steel <name>  railway rail texture/material override");
		writer.WriteLine("  --fence <name>       fence/wall barrier texture/material override");
		writer.WriteLine("  --route <name>       route ribbon texture/material override");
		writer.WriteLine("  --bounds <box>       crop to minLat,minLon,maxLat,maxLon before projecting (default: OSM bounds)");
		writer.WriteLine("  --import-roads <bool>      import road/highway features (default true)");
		writer.WriteLine("  --no-import-roads          omit road/highway features");
		writer.WriteLine("  --import-vegetation <bool> import trees and vegetation areas (default true)");
		writer.WriteLine("  --no-import-vegetation     omit trees and vegetation areas");
		writer.WriteLine("  --func-detail <bool>       Source only: write buildings as func_detail (default true)");
		writer.WriteLine("  --no-func-detail           write buildings as world brushes even for Source");
		writer.WriteLine("  --layers <list>          import layers to build: all, none, or a comma-separated list");
		writer.WriteLine("                       (roads, water-bodies, landuse, trees, vegetation, amenities,");
		writer.WriteLine("                        power-lines, boundaries, addresses, indoor-mapping, relations,");
		writer.WriteLine("                        nodes, grass); '+name' enables and '-name' disables a layer");
		writer.WriteLine("  --no-layers              disable every import layer (buildings are always imported)");
		writer.WriteLine("  --overture <path>        Overture Maps buildings GeoJSON/GeoJSONSeq file; repeatable");
		writer.WriteLine("                       enriches OSM buildings with missing heights/levels and can add");
		writer.WriteLine("                       missing footprints (arnis:height_source=overture_maps)");
		writer.WriteLine("  --overture-buildings <bool> add Overture footprints missing from OSM (default true)");
		writer.WriteLine("  --no-overture-buildings  only enrich existing OSM buildings, never add footprints");
		writer.WriteLine("  --tile auto          split the region into maps that fit --tile-max-faces and --tile-max-clipnodes");
		writer.WriteLine("  --tile-max-faces N   per-tile estimated face budget including the shell (default 4000)");
		writer.WriteLine($"  --tile-max-clipnodes N  per-tile GoldSrc collision-hull clipnode budget (default {(int)(ClipnodeEstimate.GoldSrcLimit * ClipnodeEstimate.SafeFraction)})");
		writer.WriteLine("  --link campaign      connect adjacent tiles with trigger_changelevel and info_landmark");
		writer.WriteLine("                       (requires --tile auto, -map, a GoldSrc profile, and --rotation 0)");
		writer.WriteLine("  --compile            compile the exported map into a BSP with the target compiler");
		writer.WriteLine("  --tools <dir>        compiler directory (SDHLT, Sven Co-op SDK compilers, or Source bin)");
		writer.WriteLine("  --game-dir <dir>     game/mod directory (required for hl2; used for WADs/maps for GoldSrc)");
		writer.WriteLine("  --maps-dir <dir>     directory for the compiled BSP (default: game maps folder or source directory)");
		writer.WriteLine("  --no-vis             skip the VIS/VVIS stage");
		writer.WriteLine("  --no-rad             skip the RAD/VRAD stage");
		writer.WriteLine("  --threads <n>        threads passed to every compiler stage (default: all logical processors)");
		writer.WriteLine("  --console <bool>     show compiler console windows (default false = suppress)");
		writer.WriteLine("  --fast-vis           fast/low-quality VIS (GoldSrc: -fast)");
		writer.WriteLine("  --fast-rad           fast/low-quality RAD (GoldSrc: -fast)");
		writer.WriteLine("  --vis-maxdistance <n>  max visibility distance for VIS (GoldSrc: -maxdistance)");
		writer.WriteLine("  --low-memory-rad     use sparse VIS matrix for RAD (GoldSrc: -vismatrix sparse)");
		writer.WriteLine("  --texdata <kb>       texture memory limit in KB (GoldSrc: -texdata)");
		writer.WriteLine("  --lightdata <kb>     lighting memory limit in KB (GoldSrc RAD: -lightdata)");
		writer.WriteLine("  --stats              print brushes, planes and entities per layer and per texture for every .map written");
		writer.WriteLine("  --verbose            print verbose diagnostics and pass -verbose to GoldSrc compiler stages");
		writer.WriteLine("  --only-ents          entity-only CSG pass (-onlyents) to update entities without rebuilding geometry");
		writer.WriteLine("  --incremental-rad    incremental RAD (-incremental) to reuse lighting between compiles");
		writer.WriteLine("  -h, --help           show this help");
		writer.WriteLine("  --version            print the program version");
		writer.WriteLine();
		writer.WriteLine("Compiling uses the exported .map for GoldSrc profiles and the exported .vmf for hl2.");
		writer.WriteLine("--tools and --game-dir are auto-detected from Steam libraries when omitted.");
		writer.WriteLine();
		writer.WriteLine("Tiling writes <input>_tile_NNN.map/.vmf/.obj plus <input>.tiles.json.");
		writer.WriteLine("Campaign linking also adds paired trigger_changelevel and info_landmark entities.");
		writer.WriteLine();
		writer.WriteLine("Profiles:");
		writer.WriteLine("  hl1   Half-Life          world ±4096    spawn info_player_start");
		writer.WriteLine("  cs16  Counter-Strike     world ±4096    spawn info_player_deathmatch");
		writer.WriteLine("  sven  Sven Co-op         world ±131072  spawn info_player_start (needs largemap_aware)");
		writer.WriteLine("  xash  Xash3D FWGS        world ±16384   spawn info_player_start (Big World support)");
		writer.WriteLine("  hl2   Half-Life 2        world ±16384   spawn info_player_start (Source)");
		writer.WriteLine();
		writer.WriteLine("GoldSrc profiles use stock halflife.wad texture names (15 characters max):");
		writer.WriteLine("wall OUT_WALL1A, roof OUT_ROOF4, ceiling C1A0_LABFLRB, ground OUT_GRAVEL, sky SKY.");
		writer.WriteLine("The hl2 profile uses Source material paths (VMF defaults) and Source spawn height.");
	}

	internal static void WriteStats(TextWriter writer, ConversionFileResult file)
	{
		if (file.Stats is null)
			return;
		foreach (string line in file.Stats.Format(file.Path))
			writer.WriteLine(line);
	}

	internal static void WriteVerboseCompilation(TextWriter stdout, CompilationResult compileResult)
	{
		foreach (CompileStageResult stage in compileResult.Stages)
		{
			if (stage.Skipped)
				continue;

			string arguments = stage.Arguments is null ? "" : " " + string.Join(" ", stage.Arguments);
			stdout.WriteLine($"compile: {stage.DisplayName} command: \"{stage.ExecutablePath}\"{arguments}");
			if (!string.IsNullOrWhiteSpace(stage.Output))
				stdout.WriteLine(stage.Output.TrimEnd());
		}
	}

	private sealed class CompileProgressWriter(TextWriter stdout) : IProgress<ConversionProgress>
	{
		public void Report(ConversionProgress value)
		{
			if (value.Phase != ConversionPhase.Completed)
				stdout.WriteLine($"compile: {value.Message}");
		}
	}

	private sealed class CliOptions
	{
		public string? InputPath { get; set; }
		public bool ExportVmf { get; set; } = true;
		public bool ExportObj { get; set; }
		public bool ExportMap { get; set; }
		public bool Compile { get; set; }
		public bool NoVis { get; set; }
		public bool NoRad { get; set; }
		public int Threads { get; set; }
		public bool ThreadsSpecified { get; set; }
		public string? ToolsDirectory { get; set; }
		public string? GameDirectory { get; set; }
		public string? MapsDirectory { get; set; }
		public MapTarget? RequestedProfile { get; set; }
		public bool TileAuto { get; set; }
		public int TileMaxFaces { get; set; } = 4000;
		public bool TileMaxFacesSpecified { get; set; }
		public int TileMaxClipnodes { get; set; } = (int)(ClipnodeEstimate.GoldSrcLimit * ClipnodeEstimate.SafeFraction);
		public bool TileMaxClipnodesSpecified { get; set; }
		public bool LinkCampaign { get; set; }
		public List<string> OverturePaths { get; } = new();
		public bool AddOvertureBuildings { get; set; } = true;
		public bool OvertureBuildingsSpecified { get; set; }
		public MapOptions Map { get; } = new();

		// Compiler options
		public bool SuppressConsole { get; set; } = true;
		public bool FastVis { get; set; }
		public bool FastRad { get; set; }
		public int VisMaxDistance { get; set; }
		public bool LowMemoryRad { get; set; }
		public int TexDataKb { get; set; }
		public int LightDataKb { get; set; }
		public bool Stats { get; set; }
		public bool Verbose { get; set; }
		public bool OnlyEntities { get; set; }
		public bool IncrementalRad { get; set; }
	}
}
