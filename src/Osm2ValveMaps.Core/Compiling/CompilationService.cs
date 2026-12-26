using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Osm2ValveMaps.Core;

/// <summary>Runs a resolved compiler toolchain against an exported .map or .vmf and deploys the resulting BSP.</summary>
public sealed class CompilationService : ICompilationService
{
	private const string CompilationDirectoryName = "compile";

	private static readonly Regex WadKeyRegex = new("\\\"wad\\\"\\s+\\\"([^\\\"]*)\\\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);
	private static readonly Regex MissingTextureRegex = new("texture\\s+([^\\s]+)\\s+not found", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private readonly IProcessRunner _processRunner;

	public CompilationService(IProcessRunner? processRunner = null)
	{
		_processRunner = processRunner ?? new SystemProcessRunner();
	}

	public CompilePlanResult Plan(MapOptions mapOptions, string sourcePath, CompileOptions options)
	{
		return ToolchainResolver.Resolve(mapOptions, sourcePath, options);
	}

	public CompilationResult Compile(CompilationPlan plan, CancellationToken ct = default, IProgress<ConversionProgress>? progress = null)
	{
		ArgumentNullException.ThrowIfNull(plan);
		ct.ThrowIfCancellationRequested();

		List<ConversionIssue> issues = [];
		List<CompileStageResult> stages = [];
		if (!File.Exists(plan.SourcePath))
		{
			issues.Add(new ConversionIssue(
				IssueSeverity.Error,
				"compile.source-missing",
				$"The source map file was not found: '{plan.SourcePath}'.",
				"source"));
			return new CompilationResult(false, null, stages, issues);
		}

		string stagingDirectory = Path.Combine(
			Path.GetTempPath(),
			"osm2valvemaps",
			CompilationDirectoryName,
			Guid.NewGuid().ToString("N"));
		string? temporaryDestination = null;
		try
		{
			Directory.CreateDirectory(stagingDirectory);

			bool sourceFamily = plan.Family == EngineFamily.Source;
			string sourceFileName = Path.GetFileName(plan.SourcePath);
			string stem = Path.GetFileNameWithoutExtension(plan.SourcePath);
			string stagedSource = Path.Combine(stagingDirectory, sourceFileName);
			if (sourceFamily)
			{
				File.Copy(plan.SourcePath, stagedSource, overwrite: true);
			}
			else
			{
				PrepareGoldSrcSource(plan.SourcePath, stagedSource, plan);
			}

			int mapPlaneDefinitions = sourceFamily ? 0 : CountMapPlaneDefinitions(stagedSource);
			string? stageCountHint = null;
			if (!sourceFamily)
			{
				try
				{
					int brushes = MapGeometryProbe.CountBrushes(stagedSource);
					stageCountHint = $"This map has {brushes} solid brushes, and the plane count is dominated by roads and the imported layers; passing '--no-import-roads' or --no-layers reduces it fastest.";
				}
				catch (IOException)
				{
					stageCountHint = null;
				}
			}

			issues.AddRange(FindMissingGoldSrcTextures(plan.SourcePath, plan));
			string stagedBsp = Path.Combine(stagingDirectory, stem + ".bsp");
			
			// For incremental/entity-only modes, copy existing destination BSP to staging directory
			if ((plan.OnlyEntities || plan.IncrementalRad) && File.Exists(plan.OutputBspPath))
			{
				File.Copy(plan.OutputBspPath, stagedBsp, overwrite: true);
			}

			Dictionary<CompileStage, string> toolPaths = plan.Tools.ToDictionary(tool => tool.Stage, tool => tool.ExecutablePath);
			List<PlannedStage> plannedStages = BuildStageList(plan);
			int enabledCount = plannedStages.Count(stage => !stage.Skipped);
			int stageIndex = 0;

			foreach (PlannedStage stage in plannedStages)
			{
				ct.ThrowIfCancellationRequested();
				if (stage.Skipped)
				{
					stages.Add(new CompileStageResult(stage.Stage, stage.DisplayName, "", 0, Skipped: true, ""));
					continue;
				}

				stageIndex++;
				if (!toolPaths.TryGetValue(stage.Stage, out string? executable))
				{
					issues.Add(new ConversionIssue(
						IssueSeverity.Error,
						"compile.tools-missing",
						$"No compiler executable was resolved for the {stage.DisplayName} stage.",
						"tools"));
					return new CompilationResult(false, null, stages, issues);
				}

				progress?.Report(new ConversionProgress(
					ConversionPhase.Compiling,
					$"{plan.ToolchainName}: {stage.DisplayName} ({stageIndex}/{enabledCount})",
					stageIndex - 1,
					enabledCount));

				IReadOnlyList<string> arguments = BuildArguments(
					plan,
					stage.Stage,
					executable,
					sourceFileName,
					stem + ".map",
					stem + ".vmf",
					stem + ".bsp",
					stem);
				ProcessRunResult run = _processRunner.Run(executable, arguments, stagingDirectory, ct);
				if (stage.Stage == CompileStage.Vis)
				{
					// SC-VIS can report "There was a problem compiling the map" and exit 1 when it
					// starts immediately after BSP, even though the .prt file is valid and a rerun
					// succeeds (observed with the Sven Co-op SDK compilers). Give the filesystem a
					// moment and retry before failing the whole tile.
					for (int attempt = 0; run.Started && run.ExitCode != 0 && attempt < 2; attempt++)
					{
						Thread.Sleep(500);
						run = _processRunner.Run(executable, arguments, stagingDirectory, ct);
					}
				}
				stages.Add(new CompileStageResult(stage.Stage, stage.DisplayName, executable, run.ExitCode, Skipped: false, run.Output, arguments));

				if (!run.Started)
				{
					string detail = string.IsNullOrWhiteSpace(run.Output) ? "" : $": {run.Output.Trim()}";
					issues.Add(new ConversionIssue(
						IssueSeverity.Error,
						"compile.start-failed",
						$"Could not start {stage.DisplayName} ({executable}){detail}",
						"tools"));
					return new CompilationResult(false, null, stages, issues);
				}

				if (run.ExitCode != 0)
				{
					string tail = BuildOutputTail(run.Output);
					string message = tail.Length == 0
						? $"{stage.DisplayName} failed with exit code {run.ExitCode}."
						: $"{stage.DisplayName} failed with exit code {run.ExitCode}:\n{tail}";
					string? missingTexture = ParseMissingGoldSrcTexture(run.Output);
					if (missingTexture is not null)
					{
						string wadNames = plan.AutoWads.Count == 0 ? "(none)" : string.Join(", ", plan.AutoWads.Select(Path.GetFileName));
						message += $"\nThe worldspawn 'wad' list and the auto-detected WADs ({wadNames}) do not contain texture '{missingTexture}'. Pass --wad <file.wad> or --game-dir <game folder>, or override the material with --road/--grass/--wall/--ground <name> so the texture exists in the WADs.";
					}
					if (stage.Stage == CompileStage.Csg && run.Output.Contains("MAX_INTERNAL_MAP_PLANES", StringComparison.OrdinalIgnoreCase))
					{
						message += $"\nThe MAP has {mapPlaneDefinitions} face plane definitions. Reduce the map area or simplify building footprints; changing scale alone is not a reliable fix for this geometry limit.";
					}
					else if (run.Output.Contains("MAX_MAP_CLIPNODES", StringComparison.OrdinalIgnoreCase))
					{
						message += $"\nThe BSP compiler reached its collision-hull clipnode limit while processing a MAP with {mapPlaneDefinitions} source face plane definitions; a single GoldSrc map safely supports about {ClipnodeEstimate.MaximumPlaneDefinitions(ClipnodeEstimate.SafeBudget())} planes at the worst measured cost. Changing scale alone does not help because the plane count does not change.";
						if (stageCountHint is not null)
							message += $" {stageCountHint}";
						message += " Re-export with '--tile auto' to split the region into maps that each fit the budget.";
					}
					else if (run.Output.Contains("MAX_WVERTS", StringComparison.OrdinalIgnoreCase)
						|| run.Output.Contains("MAX_MAP_VERTS", StringComparison.OrdinalIgnoreCase))
					{
						message += $"\nThe compiler reached its generated vertex limit while processing a MAP with {mapPlaneDefinitions} source face plane definitions. Reduce the geographic area or simplify building footprints; scale may change BSP splits but does not remove source faces.";
					}

					issues.Add(new ConversionIssue(IssueSeverity.Error, "compile.failed", message, "compile"));
					return new CompilationResult(false, null, stages, issues);
				}
			}

			if (!File.Exists(stagedBsp))
			{
				issues.Add(new ConversionIssue(
					IssueSeverity.Error,
					"compile.output-missing",
					$"The compiler finished without producing a BSP file ('{stem}.bsp').",
					"compile"));
				return new CompilationResult(false, null, stages, issues);
			}

			string destinationDirectory = Path.GetDirectoryName(plan.OutputBspPath) ?? Environment.CurrentDirectory;
			Directory.CreateDirectory(destinationDirectory);
			temporaryDestination = Path.Combine(destinationDirectory, $".{stem}.{Guid.NewGuid():N}.tmp.bsp");
			File.Copy(stagedBsp, temporaryDestination, overwrite: true);
			File.Move(temporaryDestination, plan.OutputBspPath, overwrite: true);
			temporaryDestination = null;

			progress?.Report(new ConversionProgress(ConversionPhase.Completed, "Compilation complete.", enabledCount, enabledCount));
			return new CompilationResult(true, plan.OutputBspPath, stages, issues);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		finally
		{
			if (temporaryDestination is not null)
			{
				TryDeleteFile(temporaryDestination);
			}

			TryDeleteDirectory(stagingDirectory);
		}
	}

	private sealed record PlannedStage(CompileStage Stage, string DisplayName, bool Skipped);

	private static List<PlannedStage> BuildStageList(CompilationPlan plan)
	{
		if (plan.Family == EngineFamily.Source)
		{
			return
			[
				new PlannedStage(CompileStage.Vbsp, "VBSP", false),
				new PlannedStage(CompileStage.Vvis, "VVIS", !plan.RunVisibility),
				new PlannedStage(CompileStage.Vrad, "VRAD", !plan.RunLighting),
			];
		}

		// GoldSrc: CSG → BSP → VIS → RAD
		// If OnlyEntities is true, only run CSG with -onlyents (updates entities in existing BSP)
		if (plan.OnlyEntities)
		{
			return
			[
				new PlannedStage(CompileStage.Csg, "CSG", false),
				new PlannedStage(CompileStage.Bsp, "BSP", true),
				new PlannedStage(CompileStage.Vis, "VIS", true),
				new PlannedStage(CompileStage.Rad, "RAD", true),
			];
		}

		return
		[
			new PlannedStage(CompileStage.Csg, "CSG", false),
			new PlannedStage(CompileStage.Bsp, "BSP", false),
			new PlannedStage(CompileStage.Vis, "VIS", !plan.RunVisibility),
			new PlannedStage(CompileStage.Rad, "RAD", !plan.RunLighting),
		];
	}

	private static IReadOnlyList<string> BuildArguments(
		CompilationPlan plan,
		CompileStage stage,
		string executable,
		string mapFileName,
		string stagedMapFileName,
		string stagedVmfFileName,
		string bspFileName,
		string mapBase)
	{
		List<string> arguments = ["-threads", plan.EffectiveThreads.ToString(CultureInfo.InvariantCulture)];

		// Always suppress console pop-ups for GoldSrc compilers
		if (plan.Family == EngineFamily.GoldSrc && plan.SuppressConsole)
		{
			arguments.Add("-console");
			arguments.Add("0");
		}
		if (plan.Family == EngineFamily.GoldSrc && plan.Verbose)
		{
			arguments.Add("-verbose");
		}

		// Check if destination BSP already exists for incremental/entity-only modes
		bool destinationBspExists = File.Exists(plan.OutputBspPath);

		switch (stage)
		{
			case CompileStage.Csg:
				arguments.Add("-nowadtextures");
				if (plan.OnlyEntities && destinationBspExists)
				{
					arguments.Add("-onlyents");
				}
				if (plan.Target == MapTarget.Xash && IsSdhltExecutable(executable))
				{
					arguments.Add("-worldextent");
					arguments.Add("65536");
				}
				if (plan.TexDataKb > 0)
				{
					arguments.Add("-texdata");
					arguments.Add(plan.TexDataKb.ToString(CultureInfo.InvariantCulture));
				}

				arguments.Add(stagedMapFileName);
				break;
			case CompileStage.Bsp:
				if (plan.TexDataKb > 0)
				{
					arguments.Add("-texdata");
					arguments.Add(plan.TexDataKb.ToString(CultureInfo.InvariantCulture));
				}
				arguments.Add(mapBase);
				break;
			case CompileStage.Vis:
			case CompileStage.Vvis:
				if (plan.Family == EngineFamily.Source)
				{
					arguments.Add("-game");
					arguments.Add(plan.GameDirectory ?? "");
				}
				if (plan.FastVis)
				{
					arguments.Add("-fast");
				}
				if (plan.VisMaxDistance > 0)
				{
					arguments.Add("-maxdistance");
					arguments.Add(plan.VisMaxDistance.ToString(CultureInfo.InvariantCulture));
				}
				arguments.Add(mapBase);
				break;
			case CompileStage.Rad:
			case CompileStage.Vrad:
				if (plan.Family == EngineFamily.Source)
				{
					arguments.Add("-game");
					arguments.Add(plan.GameDirectory ?? "");
				}
				if (plan.FastRad)
				{
					arguments.Add("-fast");
				}
				if (plan.LowMemoryRad)
				{
					arguments.Add("-vismatrix");
					arguments.Add("sparse");
				}
				if (plan.IncrementalRad && destinationBspExists)
				{
					arguments.Add("-incremental");
				}
				if (plan.TexDataKb > 0)
				{
					arguments.Add("-texdata");
					arguments.Add(plan.TexDataKb.ToString(CultureInfo.InvariantCulture));
				}
				if (plan.LightDataKb > 0)
				{
					arguments.Add("-lightdata");
					arguments.Add(plan.LightDataKb.ToString(CultureInfo.InvariantCulture));
				}
				arguments.Add(mapBase);
				break;
			case CompileStage.Vbsp:
				if (plan.TexDataKb > 0)
				{
					arguments.Add("-texdata");
					arguments.Add(plan.TexDataKb.ToString(CultureInfo.InvariantCulture));
				}
				if (plan.LightDataKb > 0)
				{
					arguments.Add("-lightdata");
					arguments.Add(plan.LightDataKb.ToString(CultureInfo.InvariantCulture));
				}
				arguments.Add("-game");
				arguments.Add(plan.GameDirectory ?? "");
				arguments.Add(stagedVmfFileName);
				break;
		}

		_ = mapFileName;
		return arguments;
	}

	private static bool IsSdhltExecutable(string executablePath)
	{
		return Path.GetFileNameWithoutExtension(executablePath).ToUpperInvariant().StartsWith("SDHL", StringComparison.Ordinal);
	}

	private static void PrepareGoldSrcSource(string sourcePath, string stagedPath, CompilationPlan plan)
	{
		string text = File.ReadAllText(sourcePath);
		Match match = WadKeyRegex.Match(text);
		List<string> wads = [];
		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

		if (match.Success)
		{
			foreach (string entry in match.Groups[1].Value.Split(';'))
			{
				string resolved = ResolveWadEntry(entry, plan.WadSearchDirectories);
				if (resolved.Length > 0 && seen.Add(resolved))
				{
					wads.Add(resolved);
				}
			}
		}

		foreach (string autoWad in plan.AutoWads)
		{
			string full = Path.GetFullPath(autoWad);
			if (seen.Add(full))
			{
				wads.Add(full);
			}
		}

		if (match.Success)
		{
			string replacement = $"\"wad\" \"{string.Join(";", wads)}\"";
			text = text[..match.Index] + replacement + text[(match.Index + match.Length)..];
		}

		File.WriteAllText(stagedPath, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
	}

	private static string ResolveWadEntry(string entry, IReadOnlyList<string> searchDirectories)
	{
		string trimmed = entry.Trim();
		if (trimmed.Length == 0)
		{
			return "";
		}

		string normalized = trimmed.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
		try
		{
			if (Path.IsPathRooted(normalized))
			{
				return Path.GetFullPath(normalized);
			}

			foreach (string directory in searchDirectories)
			{
				string candidate = Path.GetFullPath(Path.Combine(directory, normalized));
				if (File.Exists(candidate))
				{
					return candidate;
				}
			}

			string fileName = Path.GetFileName(normalized);
			foreach (string directory in searchDirectories)
			{
				string? found = FindFileIgnoringCase(directory, fileName);
				if (found is not null)
				{
					return found;
				}
			}
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
		{
			// Leave malformed entries untouched for the compiler to report.
		}

		return trimmed;
	}

	private static string? FindFileIgnoringCase(string directory, string fileName)
	{
		try
		{
			if (!Directory.Exists(directory))
			{
				return null;
			}

			string direct = Path.Combine(directory, fileName);
			if (File.Exists(direct))
			{
				return Path.GetFullPath(direct);
			}

			foreach (string file in Directory.EnumerateFiles(directory))
			{
				if (string.Equals(Path.GetFileName(file), fileName, StringComparison.OrdinalIgnoreCase))
				{
					return Path.GetFullPath(file);
				}
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// Unreadable directories are skipped.
		}

		return null;
	}

	private static IReadOnlyList<ConversionIssue> FindMissingGoldSrcTextures(string mapPath, CompilationPlan plan)
	{
		if (plan.Family != EngineFamily.GoldSrc || plan.AutoWads.Count == 0)
		{
			return [];
		}

		HashSet<string> availableTextures = new(StringComparer.OrdinalIgnoreCase);
		foreach (string wadPath in plan.AutoWads)
		{
			try
			{
				using FileStream stream = File.OpenRead(wadPath);
				using BinaryReader reader = new(stream, Encoding.ASCII, leaveOpen: true);
				if (stream.Length < 12)
				{
					continue;
				}
				string signature = Encoding.ASCII.GetString(reader.ReadBytes(4));
				if (signature is not ("WAD2" or "WAD3"))
				{
					continue;
				}
				int count = reader.ReadInt32();
				int directoryOffset = reader.ReadInt32();
				if (count < 0 || count > (stream.Length - 12) / 32 || directoryOffset < 12 || directoryOffset > stream.Length - 32L * count)
				{
					continue;
				}
				stream.Position = directoryOffset;
				for (int i = 0; i < count; i++)
				{
					reader.ReadInt32();
					reader.ReadInt32();
					reader.ReadInt32();
					int type = reader.ReadByte();
					reader.ReadBytes(3);
					byte[] name = reader.ReadBytes(16);
					// In the WAD directory, type 0x43 marks a miptex in WAD3 (all stock
					// Half-Life WADs use it) and 0x44 marks a miptex in WAD2 (Quake).
					if ((signature == "WAD3" && type == 0x43) || (signature == "WAD2" && type == 0x44))
					{
						int terminator = Array.IndexOf(name, (byte)0);
						availableTextures.Add(Encoding.ASCII.GetString(name, 0, terminator < 0 ? name.Length : terminator));
					}
				}
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or EndOfStreamException or ArgumentException)
			{
				// Invalid or inaccessible WADs remain compiler diagnostics; do not infer their contents.
			}
		}

		HashSet<string> usedTextures = new(StringComparer.OrdinalIgnoreCase);
		foreach (string line in File.ReadLines(mapPath))
		{
			string trimmed = line.Trim();
			if (!trimmed.StartsWith('('))
			{
				continue;
			}
			string[] tokens = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
			int textureIndex = Array.FindIndex(tokens, token => token.StartsWith("[", StringComparison.Ordinal));
			if (textureIndex > 0)
			{
				usedTextures.Add(tokens[textureIndex - 1]);
			}
		}

		string[] missing = usedTextures.Where(texture => !availableTextures.Contains(texture)).Order(StringComparer.OrdinalIgnoreCase).ToArray();
		if (missing.Length == 0)
		{
			return [];
		}

		string wadNames = string.Join(", ", plan.AutoWads.Select(Path.GetFileName));
		return [new ConversionIssue(
			IssueSeverity.Warning,
			"compile.texture-missing",
			$"The map references {missing.Length} texture(s) not found in the readable WADs ({wadNames}): {string.Join(", ", missing.Take(12))}{(missing.Length > 12 ? ", …" : "")}. Check the WAD list and texture names; missing textures may compile with placeholder appearance.",
			"wad")];
	}

	private static int CountMapPlaneDefinitions(string path)
	{
		int count = 0;
		foreach (string line in File.ReadLines(path))
		{
			if (line.TrimStart().StartsWith('('))
				count++;
		}

		return count;
	}

	private static string BuildOutputTail(string output)
	{
		string[] lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		if (lines.Length == 0)
		{
			return "";
		}

		int start = Math.Max(0, lines.Length - 12);
		return string.Join("\n", lines[start..]);
	}

	private static string? ParseMissingGoldSrcTexture(string output)
	{
		// hlcsg reports the fatal case as "::LoadLump() texture X not found!" and the
		// non-fatal case as "::FindTexture() texture X not found!".
		Match match = MissingTextureRegex.Match(output);
		return match.Success ? match.Groups[1].Value : null;
	}

	private static void TryDeleteFile(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// Best-effort cleanup.
		}
	}

	private static void TryDeleteDirectory(string path)
	{
		try
		{
			if (Directory.Exists(path))
			{
				Directory.Delete(path, recursive: true);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// Best-effort cleanup.
		}
	}
}
