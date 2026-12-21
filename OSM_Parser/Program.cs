using System.Globalization;

namespace OSM_Parser;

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
			stderr.WriteLine("error: You must provide the input .osm file.");
			Usage(stderr);
			return 1;
		}

		if (!options.InputPath.EndsWith(".osm", StringComparison.OrdinalIgnoreCase))
		{
			stderr.WriteLine("error: The input file must have an .osm extension.");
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

		OsmMap map;
		try
		{
			map = OsmReader.Load(options.InputPath);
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

		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, options.Map.RotationDegrees);
		MapLayout layout = MapLayout.Build(map, projection);

		stdout.WriteLine($"version {map.Version}");
		stdout.WriteLine(string.Create(
			CultureInfo.InvariantCulture,
			$"Bounds: lat {map.Bounds.MinLat}..{map.Bounds.MaxLat}, lon {map.Bounds.MinLon}..{map.Bounds.MaxLon}"));
		stdout.WriteLine($"Nodes: {map.Nodes.Count}");
		stdout.WriteLine($"Buildings: {layout.Buildings.Count}");
		if (map.SkippedBuildings + layout.SkippedBuildings > 0)
			stdout.WriteLine($"Skipped buildings: {map.SkippedBuildings + layout.SkippedBuildings}");

		var warnings = map.Warnings.Concat(layout.Warnings).ToList();
		foreach (string warning in warnings.Take(20))
			stderr.WriteLine($"warning: {warning}");
		if (warnings.Count > 20)
			stderr.WriteLine($"warning: {warnings.Count - 20} more warning(s) omitted.");

		string objPath = Path.ChangeExtension(options.InputPath, ".obj");
		string mapPath = Path.ChangeExtension(options.InputPath, ".map");
		string vmfPath = Path.ChangeExtension(options.InputPath, ".vmf");

		// An explicit --profile applies to every exported format. Without one, .map uses the GoldSrc
		// default (hl1) and VMF uses the Source default (hl2), so the historical "-map" / VMF commands
		// keep producing sensible outputs for their respective engines.
		MapOptions mapOptions = options.Map.WithTarget(options.RequestedProfile ?? MapTarget.Hl1);
		MapOptions vmfOptions = options.Map.WithTarget(options.RequestedProfile ?? MapTarget.Hl2);

		// Validate limits and material names before writing any output so a rejected map does not leave partial files.
		try
		{
			if (options.ExportMap)
			{
				TargetProfile mapProfile = mapOptions.TargetProfile;
				MaterialPalette.ForProfile(mapProfile, mapOptions.Materials);
				ShellGeometry.Compute(layout, mapOptions, mapProfile, $".map ({mapProfile.Name})");
			}

			if (options.ExportVmf)
			{
				TargetProfile vmfProfile = vmfOptions.TargetProfile;
				MaterialPalette.ForProfile(vmfProfile, vmfOptions.Materials);
				ShellGeometry.Compute(layout, vmfOptions, vmfProfile, $"VMF ({vmfProfile.Name})");
			}
		}
		catch (Exception ex) when (ex is MapLimitException or ArgumentException)
		{
			stderr.WriteLine($"error: {ex.Message}");
			return 1;
		}

		try
		{
			if (options.ExportObj)
			{
				ObjExporter.ObjExportResult result = ObjExporter.Export(objPath, layout, options.Map);
				stdout.WriteLine($"obj: {result.Vertices} vertices, {result.Faces} faces -> {objPath}");
			}

			if (options.ExportMap)
			{
				MapExporter.MapExportResult result = MapExporter.Export(mapPath, layout, mapOptions);
				stdout.WriteLine($"map: {result.Brushes} brushes, {result.Entities} entities ({mapOptions.TargetProfile.Name}) -> {mapPath}");
			}

			if (options.ExportVmf)
			{
				VmfExporter.VmfExportResult result = VmfExporter.Export(vmfPath, layout, vmfOptions);
				stdout.WriteLine($"vmf: {result.Solids} solids, {result.Entities} entities ({vmfOptions.TargetProfile.Name}) -> {vmfPath}");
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
				case "--wad":
					if (!TryTakeValue(lowered, inlineValue, args, ref i, out string wadText, out error))
						return false;
					cli.Map.Wad = wadText;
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

		options = cli;
		return true;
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
		writer.WriteLine("Usage: osm2valvemaps <input.osm> [options]");
		writer.WriteLine();
		writer.WriteLine("Formats (default: VMF only):");
		writer.WriteLine("  -obj                 export Wavefront OBJ and MTL");
		writer.WriteLine("  -map                 export Valve 220 .map");
		writer.WriteLine("  -novmf               do not export VMF (use with -obj or -map)");
		writer.WriteLine();
		writer.WriteLine("Options:");
		writer.WriteLine("  --profile <name>     target profile: hl1, cs16, sven, xash, hl2");
		writer.WriteLine("                       (default: hl1 for .map, hl2 for VMF; explicit profile applies to all)");
		writer.WriteLine("  --scale <factor>     scale multiplier; 1.0 = 30 units per metre (default 1.0)");
		writer.WriteLine("  --rotation <deg>     rotate the map counter-clockwise, east toward north (default 0)");
		writer.WriteLine("  --wad <value>        worldspawn wad key value for .map (for example a halflife.wad path)");
		writer.WriteLine("  --wall <name>        wall texture/material override");
		writer.WriteLine("  --roof <name>        roof texture/material override");
		writer.WriteLine("  --ceiling <name>     building underside texture/material override");
		writer.WriteLine("  --ground <name>      ground slab texture/material override");
		writer.WriteLine("  --sky <name>         sky/skybox texture or material override");
		writer.WriteLine("  -h, --help           show this help");
		writer.WriteLine("  --version            print the program version");
		writer.WriteLine();
		writer.WriteLine("Profiles:");
		writer.WriteLine("  hl1   Half-Life          world ±4096    spawn info_player_start");
		writer.WriteLine("  cs16  Counter-Strike     world ±4096    spawn info_player_deathmatch");
		writer.WriteLine("  sven  Sven Co-op         world ±131072  spawn info_player_start (needs largemap_aware)");
		writer.WriteLine("  xash  Xash3D FWGS        world ±16384   spawn info_player_start (Big World support)");
		writer.WriteLine("  hl2   Half-Life 2        world ±16384   spawn info_player_start (Source)");
		writer.WriteLine();
		writer.WriteLine("GoldSrc profiles use stock halflife.wad texture names (15 characters max):");
		writer.WriteLine("wall C1A0_LABW7, roof C1A0_LABW7B, ceiling C1A0_LABFLRB, ground C1A0_LABFLR, sky SKY.");
		writer.WriteLine("The hl2 profile uses Source material paths (VMF defaults) and Source spawn height.");
	}

	private sealed class CliOptions
	{
		public string? InputPath { get; set; }
		public bool ExportVmf { get; set; } = true;
		public bool ExportObj { get; set; }
		public bool ExportMap { get; set; }
		public MapTarget? RequestedProfile { get; set; }
		public MapOptions Map { get; } = new();
	}
}
