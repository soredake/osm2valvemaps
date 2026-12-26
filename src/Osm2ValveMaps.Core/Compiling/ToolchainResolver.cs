using System.Runtime.Intrinsics.X86;
using System.Text.RegularExpressions;

namespace Osm2ValveMaps.Core;

/// <summary>Resolves compiler toolchains, WAD search paths and the output BSP location for a compile plan.</summary>
internal static class ToolchainResolver
{
	private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
		? StringComparer.OrdinalIgnoreCase
		: StringComparer.Ordinal;

	private static readonly bool Avx2Supported = Avx2.IsSupported;

	private static readonly Regex VdfPathRegex = new("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private sealed record StageSpec(CompileStage Stage, string DisplayName, string Expected, string[] NormalizedNames);

	private sealed record ToolchainSpec(string Name, StageSpec[] Stages);

	public static CompilePlanResult Resolve(MapOptions mapOptions, string sourcePath, CompileOptions options)
	{
		ArgumentNullException.ThrowIfNull(mapOptions);
		ArgumentNullException.ThrowIfNull(options);

		TargetProfile profile = mapOptions.TargetProfile;
		EngineFamily family = profile.Family;
		ExportFormat expectedFormat = family == EngineFamily.Source ? ExportFormat.Vmf : ExportFormat.Map;
		string expectedExtension = expectedFormat == ExportFormat.Vmf ? ".vmf" : ".map";
		List<ConversionIssue> issues = [];

		string? fullSource = null;
		string cleanedSource = Clean(sourcePath);
		if (cleanedSource.Length == 0)
		{
			AddError(issues, "compile.source-invalid", "A source map file is required for compiling.", "source");
		}
		else if (!TryGetFullPath(cleanedSource, out fullSource))
		{
			AddError(issues, "compile.source-invalid", $"The source map path '{cleanedSource}' is not valid.", "source");
		}
		else if (!string.Equals(Path.GetExtension(fullSource), expectedExtension, StringComparison.OrdinalIgnoreCase))
		{
			AddError(
				issues,
				"compile.source-format",
				$"Compiling for profile '{profile.Name}' requires a {expectedExtension} source file, not '{Path.GetFileName(fullSource)}'.",
				"source");
		}

		// Tools directory: explicit wins; otherwise search common locations.
		string? explicitTools = NullIfEmpty(Clean(options.ToolsDirectory));
		string? toolsRoot = null;
		bool toolsDirInvalid = false;
		if (explicitTools is not null)
		{
			if (!TryGetFullPath(explicitTools, out string fullTools) || !Directory.Exists(fullTools))
			{
				AddError(issues, "compile.tools-missing", $"Compiler tools directory not found: '{explicitTools}'.", "tools");
				toolsDirInvalid = true;
			}
			else
			{
				toolsRoot = fullTools;
			}
		}

		// Game directory: explicit, or auto-detected for Source (required) and GoldSrc (optional WAD lookup/deploy source).
		string? explicitGame = NullIfEmpty(Clean(options.GameDirectory));
		string? explicitGameFull = null;
		string? effectiveGameDir = null;
		if (explicitGame is not null)
		{
			if (!TryGetFullPath(explicitGame, out string fullGame) || !Directory.Exists(fullGame))
			{
				AddError(issues, "compile.game-dir", $"Game directory not found: '{explicitGame}'.", "gameDir");
			}
			else if (family == EngineFamily.Source && !File.Exists(Path.Combine(fullGame, "gameinfo.txt")))
			{
				AddError(
					issues,
					"compile.game-dir",
					$"Game directory '{fullGame}' does not contain gameinfo.txt. Point --game-dir at the game folder, for example '...\\Half-Life 2\\hl2'.",
					"gameDir");
			}
			else
			{
				explicitGameFull = fullGame;
				effectiveGameDir = fullGame;
			}
		}
		else
		{
			effectiveGameDir = AutoDetectGameDirectory(mapOptions.Target);
			if (family == EngineFamily.Source && effectiveGameDir is null)
			{
				AddError(
					issues,
					"compile.game-dir",
					"The hl2 compile requires a game directory containing gameinfo.txt. Pass --game-dir <dir> (for example '...\\Half-Life 2\\hl2').",
					"gameDir");
			}
		}

		// Optional maps directory override.
		string? mapsDirectory = null;
		string? explicitMaps = NullIfEmpty(Clean(options.MapsDirectory));
		if (explicitMaps is not null)
		{
			if (!TryGetFullPath(explicitMaps, out mapsDirectory))
			{
				AddError(issues, "compile.maps-dir", $"The maps directory '{explicitMaps}' is not valid.", "mapsDir");
				mapsDirectory = null;
			}
			else if (File.Exists(mapsDirectory))
			{
				AddError(issues, "compile.maps-dir", $"The maps directory '{mapsDirectory}' is a file.", "mapsDir");
				mapsDirectory = null;
			}
		}

		ToolchainSpec toolchain = ToolchainFor(mapOptions.Target);
		List<CompileTool> tools = [];
		List<string> missing = [];
		if (!toolsDirInvalid)
		{
			List<string> toolSearchDirs = BuildToolSearchDirectories(mapOptions.Target, explicitTools is null, toolsRoot, explicitGameFull, effectiveGameDir);
			Dictionary<string, Dictionary<string, string>> fileIndex = new(PathComparer);
			foreach (StageSpec stage in toolchain.Stages)
			{
				if (!IsStageEnabled(stage.Stage, options))
				{
					continue;
				}

				string? executable = FindTool(toolSearchDirs, stage, fileIndex);
				if (executable is null)
				{
					missing.Add(stage.Expected);
				}
				else
				{
					tools.Add(new CompileTool(stage.Stage, stage.DisplayName, executable));
				}
			}

			if (missing.Count > 0)
			{
				string message = explicitTools is not null
					? $"Compiler tools for {toolchain.Name} are missing from '{toolsRoot}'. Missing: {string.Join(", ", missing)}."
					: $"No {toolchain.Name} compilers were found automatically. Pass --tools <dir> containing the compiler executables. Missing: {string.Join(", ", missing)}.";
				AddError(issues, "compile.tools-missing", message, "tools");
			}
		}

		// WAD search directories and automatic WAD list (GoldSrc only).
		List<string> wadDirectories = [];
		List<string> autoWads = [];
		if (family == EngineFamily.GoldSrc)
		{
			if (explicitGame is not null)
			{
				if (explicitGameFull is not null)
				{
					AddDirectory(wadDirectories, explicitGameFull);
				}
			}
			else
			{
				foreach (string gameDirectory in AutoGameDirectoryCandidates(mapOptions.Target))
				{
					AddDirectory(wadDirectories, gameDirectory);
				}
			}

			if (fullSource is not null)
			{
				AddDirectory(wadDirectories, Path.GetDirectoryName(fullSource));
			}

			foreach (CompileTool tool in tools)
			{
				string? directory = Path.GetDirectoryName(tool.ExecutablePath);
				for (int depth = 0; depth < 3 && directory is not null; depth++)
				{
					AddDirectory(wadDirectories, directory);
					directory = Path.GetDirectoryName(directory);
				}
			}

			if (explicitTools is not null && toolsRoot is not null)
			{
				foreach (string directory in ExpandDirectories(toolsRoot))
				{
					AddDirectory(wadDirectories, directory);
				}
			}

			autoWads = FindAutoWads(mapOptions.Target, wadDirectories);
			if (autoWads.Count == 0 && string.IsNullOrWhiteSpace(mapOptions.Wad))
			{
				AddError(
					issues,
					"compile.wads-missing",
					$"No WAD files were found for profile '{profile.Name}'. Pass --wad <wad> (with -map) or --game-dir pointing at a game folder containing the WAD files.",
					"wad");
			}
		}

		string? outputBspPath = null;
		if (fullSource is not null)
		{
			string stem = Path.GetFileNameWithoutExtension(fullSource);
			string destinationDirectory;
			if (mapsDirectory is not null)
			{
				destinationDirectory = mapsDirectory;
			}
			else if (family == EngineFamily.Source && effectiveGameDir is not null)
			{
				destinationDirectory = Path.Combine(effectiveGameDir, "maps");
			}
			else if (effectiveGameDir is not null && family == EngineFamily.GoldSrc)
			{
				destinationDirectory = Path.Combine(effectiveGameDir, "maps");
			}
			else
			{
				destinationDirectory = Path.GetDirectoryName(fullSource) ?? Environment.CurrentDirectory;
			}

			outputBspPath = Path.Combine(destinationDirectory, stem + ".bsp");
		}

		if (issues.Any(issue => issue.Severity == IssueSeverity.Error) || outputBspPath is null || fullSource is null)
		{
			return new CompilePlanResult(null, issues);
		}

		return new CompilePlanResult(
			new CompilationPlan(
				mapOptions.Target,
				expectedFormat,
				fullSource,
				outputBspPath,
				tools,
				autoWads,
				wadDirectories,
				effectiveGameDir,
				toolchain.Name,
				options.RunVisibility,
				options.RunLighting,
				options.Threads,
				options.SuppressConsole,
				options.FastVis,
				options.FastRad,
				options.VisMaxDistance,
				options.LowMemoryRad,
				options.TexDataKb,
				options.LightDataKb,
				options.Verbose,
				options.OnlyEntities,
				options.IncrementalRad),
			issues);
	}

	private static bool IsStageEnabled(CompileStage stage, CompileOptions options)
	{
		return stage switch
		{
			CompileStage.Vis or CompileStage.Vvis => options.RunVisibility,
			CompileStage.Rad or CompileStage.Vrad => options.RunLighting,
			_ => true,
		};
	}

	private static ToolchainSpec ToolchainFor(MapTarget target)
	{
		return target switch
		{
			MapTarget.Sven => new ToolchainSpec("Sven Co-op SDK", [
				new StageSpec(CompileStage.Csg, "CSG", "SC-CSG_x64.exe or SC-CSG.exe", SvenToolNames("SC-CSG")),
				new StageSpec(CompileStage.Bsp, "BSP", "SC-BSP_x64.exe or SC-BSP.exe", SvenToolNames("SC-BSP")),
				new StageSpec(CompileStage.Vis, "VIS", "SC-VIS_x64.exe or SC-VIS.exe", SvenToolNames("SC-VIS")),
				new StageSpec(CompileStage.Rad, "RAD", "SC-RAD_x64.exe or SC-RAD.exe", SvenToolNames("SC-RAD")),
			]),
			MapTarget.Hl2 => new ToolchainSpec("Source SDK 2013", [
				new StageSpec(CompileStage.Vbsp, "VBSP", "vbsp.exe", ["VBSP"]),
				new StageSpec(CompileStage.Vvis, "VVIS", "vvis.exe", ["VVIS"]),
				new StageSpec(CompileStage.Vrad, "VRAD", "vrad.exe", ["VRAD"]),
			]),
			_ => new ToolchainSpec("SDHLT", [
				new StageSpec(CompileStage.Csg, "CSG", "sdHLCSG_x64.exe or sdHLCSG.exe", ["SDHLCSG-X64", "SDHLCSG", "HLCSG-X64", "HLCSG"]),
				new StageSpec(CompileStage.Bsp, "BSP", "sdHLBSP_x64.exe or sdHLBSP.exe", ["SDHLBSP-X64", "SDHLBSP", "HLBSP-X64", "HLBSP"]),
				new StageSpec(CompileStage.Vis, "VIS", "sdHLVIS_x64.exe or sdHLVIS.exe", ["SDHLVIS-X64", "SDHLVIS", "HLVIS-X64", "HLVIS"]),
				new StageSpec(CompileStage.Rad, "RAD", "sdHLRAD_x64.exe or sdHLRAD.exe", ["SDHLRAD-X64", "SDHLRAD", "HLRAD-X64", "HLRAD"]),
			]),
		};
	}

	private static string[] SvenToolNames(string prefix)
	{
		// Some Sven Co-op SDK AVX2 compiler builds (notably SC-VIS_x64_AVX2.exe) fail at
		// startup with "There was a problem compiling the map", while the regular 64-bit
		// builds work. Prefer the regular variants for reliability.
		return [$"{prefix}-X64", prefix];
	}

	private static List<string> BuildToolSearchDirectories(
		MapTarget target,
		bool autoDetect,
		string? explicitToolsRoot,
		string? explicitGameFull,
		string? effectiveGameDir)
	{
		List<string> directories = [];
		if (!autoDetect && explicitToolsRoot is not null)
		{
			foreach (string directory in ExpandDirectories(explicitToolsRoot))
			{
				AddDirectory(directories, directory);
			}

			return directories;
		}

		if (target == MapTarget.Hl2)
		{
			if (explicitGameFull is not null)
			{
				AddDirectory(directories, Path.Combine(Path.GetDirectoryName(explicitGameFull) ?? "", "bin"));
			}
			else
			{
				if (effectiveGameDir is not null)
				{
					AddDirectory(directories, Path.Combine(Path.GetDirectoryName(effectiveGameDir) ?? "", "bin"));
				}

				foreach (string common in SteamCommonDirectories())
				{
					AddDirectory(directories, Path.Combine(common, "Half-Life 2", "bin"));
					AddDirectory(directories, Path.Combine(common, "Source SDK Base 2013 Multiplayer", "bin"));
					AddDirectory(directories, Path.Combine(common, "Source SDK Base 2013 Singleplayer", "bin"));
				}
			}

			return directories;
		}

		if (target == MapTarget.Sven)
		{
			string? sdk = NullIfEmpty(Clean(Environment.GetEnvironmentVariable("SVEN_SDK_DIR")));
			if (sdk is not null)
			{
				foreach (string directory in ExpandDirectories(sdk))
				{
					AddDirectory(directories, directory);
				}
			}

			foreach (string common in SteamCommonDirectories())
			{
				AddDirectory(directories, Path.Combine(common, "Sven Co-op SDK", "mapping", "compilers"));
			}

			foreach (string directory in ExpandDirectories(Environment.CurrentDirectory))
			{
				AddDirectory(directories, directory);
			}

			return directories;
		}

		string? sdhlt = NullIfEmpty(Clean(Environment.GetEnvironmentVariable("SDHLT_DIR")));
		if (sdhlt is not null)
		{
			foreach (string directory in ExpandDirectories(sdhlt))
			{
				AddDirectory(directories, directory);
			}
		}

		string? pathVariable = Environment.GetEnvironmentVariable("PATH");
		if (!string.IsNullOrEmpty(pathVariable))
		{
			foreach (string entry in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
			{
				AddDirectory(directories, entry);
			}
		}

		foreach (string directory in ExpandDirectories(Environment.CurrentDirectory))
		{
			AddDirectory(directories, directory);
		}

		return directories;
	}

	private static IEnumerable<string> ExpandDirectories(string root)
	{
		List<string> result = [];
		if (string.IsNullOrWhiteSpace(root))
		{
			return result;
		}

		string[] subdirectories =
		[
			"",
			"bin",
			Path.Combine("bin", "x64"),
			"Win64",
			"Win32",
			"x64",
			"tools",
			Path.Combine("tools", "Win64"),
			Path.Combine("tools", "Win32"),
			"mapping",
			Path.Combine("mapping", "compilers"),
			"compilers",
		];
		foreach (string subdirectory in subdirectories)
		{
			string candidate;
			try
			{
				candidate = Path.GetFullPath(Path.Combine(root, subdirectory));
			}
			catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
			{
				continue;
			}

			if (Directory.Exists(candidate) && !result.Contains(candidate, PathComparer))
			{
				result.Add(candidate);
			}
		}

		return result;
	}

	private static string? FindTool(
		List<string> searchDirectories,
		StageSpec stage,
		Dictionary<string, Dictionary<string, string>> fileIndex)
	{
		foreach (string directory in searchDirectories)
		{
			if (!Directory.Exists(directory))
			{
				continue;
			}

			Dictionary<string, string> files = GetFileIndex(directory, fileIndex);
			foreach (string name in stage.NormalizedNames)
			{
				if (files.TryGetValue(name, out string? path))
				{
					return path;
				}
			}
		}

		return null;
	}

	private static Dictionary<string, string> GetFileIndex(string directory, Dictionary<string, Dictionary<string, string>> cache)
	{
		if (cache.TryGetValue(directory, out Dictionary<string, string>? existing))
		{
			return existing;
		}

		Dictionary<string, string> files = new(StringComparer.Ordinal);
		try
		{
			foreach (string file in Directory.EnumerateFiles(directory).OrderBy(item => item, StringComparer.Ordinal))
			{
				string normalized = NormalizeExecutableName(file);
				if (!files.ContainsKey(normalized))
				{
					files.Add(normalized, Path.GetFullPath(file));
				}
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// Unreadable directories simply contribute no tools.
		}

		cache[directory] = files;
		return files;
	}

	private static string NormalizeExecutableName(string path)
	{
		return Path.GetFileNameWithoutExtension(path).ToUpperInvariant().Replace('_', '-');
	}

	private static List<string> FindAutoWads(MapTarget target, List<string> wadDirectories)
	{
		string[] names = target switch
		{
			// liquids.wad carries the stock water textures (!WATER1 etc.); without it a map
			// that has any water body fails CSG with "texture +0WATER not found".
			MapTarget.Hl1 => ["halflife.wad", "liquids.wad", "sdhlt.wad", "zhlt.wad"],
			MapTarget.Cs16 => ["cstrike.wad", "halflife.wad", "liquids.wad", "sdhlt.wad", "zhlt.wad"],
			MapTarget.Sven => ["halflife.wad", "liquids.wad", "svencoop.wad", "svencoop1.wad", "zhlt.wad", "sdhlt.wad"],
			MapTarget.Xash => ["halflife.wad", "liquids.wad", "sdhlt.wad", "zhlt.wad"],
			_ => [],
		};

		Dictionary<string, Dictionary<string, string>> index = new(PathComparer);
		Dictionary<string, string> byLowerName = new(StringComparer.OrdinalIgnoreCase);
		foreach (string directory in wadDirectories)
		{
			Dictionary<string, string> files = GetFileIndex(directory, index);
			foreach (string path in files.Values)
			{
				string name = Path.GetFileName(path);
				if (!byLowerName.ContainsKey(name))
				{
					byLowerName.Add(name, path);
				}
			}
		}

		List<string> wads = [];
		foreach (string name in names)
		{
			if (byLowerName.TryGetValue(name, out string? path) && !wads.Contains(path, PathComparer))
			{
				wads.Add(path);
			}
		}

		return wads;
	}

	private static string? AutoDetectGameDirectory(MapTarget target)
	{
		if (target == MapTarget.Xash)
		{
			return null;
		}

		foreach (string candidate in AutoGameDirectoryCandidates(target))
		{
			if (Directory.Exists(candidate) && (target != MapTarget.Hl2 || File.Exists(Path.Combine(candidate, "gameinfo.txt"))))
			{
				return Path.GetFullPath(candidate);
			}
		}

		return null;
	}

	private static IEnumerable<string> AutoGameDirectoryCandidates(MapTarget target)
	{
		foreach (string common in SteamCommonDirectories())
		{
			switch (target)
			{
				case MapTarget.Hl1:
					yield return Path.Combine(common, "Half-Life", "valve");
					break;
				case MapTarget.Cs16:
					yield return Path.Combine(common, "Half-Life", "cstrike");
					yield return Path.Combine(common, "Counter-Strike", "cstrike");
					yield return Path.Combine(common, "Half-Life", "valve");
					break;
				case MapTarget.Sven:
					yield return Path.Combine(common, "Sven Co-op", "svencoop");
					break;
				case MapTarget.Hl2:
					yield return Path.Combine(common, "Half-Life 2", "hl2");
					break;
				case MapTarget.Xash:
					yield return Path.Combine(common, "Half-Life", "valve");
					break;
			}
		}
	}

	private static List<string> SteamCommonDirectories()
	{
		List<string> roots = [];
		if (OperatingSystem.IsWindows())
		{
			string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
			string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
			if (!string.IsNullOrWhiteSpace(programFilesX86))
			{
				AddDirectory(roots, Path.Combine(programFilesX86, "Steam"));
			}

			if (!string.IsNullOrWhiteSpace(programFiles))
			{
				AddDirectory(roots, Path.Combine(programFiles, "Steam"));
			}
		}
		else if (OperatingSystem.IsLinux())
		{
			string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
			if (!string.IsNullOrWhiteSpace(home))
			{
				AddDirectory(roots, Path.Combine(home, ".local", "share", "Steam"));
				AddDirectory(roots, Path.Combine(home, ".steam", "steam"));
			}
		}
		else if (OperatingSystem.IsMacOS())
		{
			string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
			if (!string.IsNullOrWhiteSpace(home))
			{
				AddDirectory(roots, Path.Combine(home, "Library", "Application Support", "Steam"));
			}
		}

		List<string> commonDirectories = [];
		foreach (string root in roots)
		{
			AddDirectory(commonDirectories, Path.Combine(root, "steamapps", "common"));
			string libraryFile = Path.Combine(root, "steamapps", "libraryfolders.vdf");
			try
			{
				if (!File.Exists(libraryFile))
				{
					continue;
				}

				string content = File.ReadAllText(libraryFile);
				foreach (Match match in VdfPathRegex.Matches(content))
				{
					string libraryPath = match.Groups[1].Value.Replace("\\\\", "\\");
					AddDirectory(commonDirectories, Path.Combine(libraryPath, "steamapps", "common"));
				}
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				// A missing or unreadable library file leaves the default locations only.
			}
		}

		return commonDirectories;
	}

	private static void AddDirectory(List<string> directories, string? directory)
	{
		if (string.IsNullOrWhiteSpace(directory))
		{
			return;
		}

		try
		{
			string full = Path.GetFullPath(directory);
			if (Directory.Exists(full) && !directories.Contains(full, PathComparer))
			{
				directories.Add(full);
			}
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
		{
			// Ignore malformed candidate directories.
		}
	}

	private static void AddError(List<ConversionIssue> issues, string code, string message, string field)
	{
		issues.Add(new ConversionIssue(IssueSeverity.Error, code, message, field));
	}

	private static string Clean(string? value)
	{
		return value?.Trim() ?? "";
	}

	private static string? NullIfEmpty(string value)
	{
		return value.Length == 0 ? null : value;
	}

	private static bool TryGetFullPath(string path, out string fullPath)
	{
		try
		{
			fullPath = Path.GetFullPath(path);
			return true;
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
		{
			fullPath = "";
			return false;
		}
	}
}
