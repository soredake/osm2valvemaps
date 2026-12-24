using System.Diagnostics;
using System.Text.RegularExpressions;
using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Gui.Services;

public sealed record GameLaunchPlan(
	MapTarget Target,
	string ExecutablePath,
	string WorkingDirectory,
	IReadOnlyList<string> Arguments,
	string MapName);

/// <summary>Finds and starts installed game executables with a compiled map.</summary>
public interface IGameLauncher
{
	void Launch(MapTarget target, string bspPath, string commonDirectory, string? executableOverride, string? gameDirectory = null);
}

public sealed class GameLaunchService : IGameLauncher
{
	private static readonly Regex SafeMapName = new("^[A-Za-z0-9_-]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static GameLaunchPlan Resolve(MapTarget target, string bspPath, string commonDirectory, string? executableOverride, string? gameDirectory = null)
	{
		if (string.IsNullOrWhiteSpace(bspPath) || !File.Exists(bspPath))
			throw new FileNotFoundException("The compiled BSP file was not found.", bspPath);
		if (!string.Equals(Path.GetExtension(bspPath), ".bsp", StringComparison.OrdinalIgnoreCase))
			throw new ArgumentException("The compiled map must be a .bsp file.", nameof(bspPath));
		if (target != MapTarget.Xash && (string.IsNullOrWhiteSpace(commonDirectory) || !Directory.Exists(commonDirectory)))
			throw new DirectoryNotFoundException($"Steam's common directory was not found: '{commonDirectory}'. Set the common-directory path in Launch settings.");

		string mapName = Path.GetFileNameWithoutExtension(bspPath);
		if (!SafeMapName.IsMatch(mapName))
			throw new InvalidOperationException($"The map name '{mapName}' contains characters that cannot be passed safely to the game's +map command.");

		string common = string.IsNullOrWhiteSpace(commonDirectory) ? string.Empty : Path.GetFullPath(commonDirectory);
		string? resolvedGameDirectory = null;
		string? workingDirectoryOverride = null;
		string? expectedMapsDirectory = null;
		string[] executableCandidates;
		string[] arguments;
		switch (target)
		{
			case MapTarget.Hl1:
			case MapTarget.Cs16:
				resolvedGameDirectory = Path.Combine(common, "Half-Life");
				executableCandidates = CandidatePaths(resolvedGameDirectory, OperatingSystem.IsWindows() ? ["hl.exe", "hl.sh", "hl"] : ["hl.sh", "hl", "hl.exe"]);
				arguments = target == MapTarget.Cs16
					? ["-steam", "-game", "cstrike", "-console", "+sv_cheats 1", "+map", mapName]
					: ["-steam", "-console", "+sv_cheats 1", "+map", mapName];
				break;
			case MapTarget.Sven:
				resolvedGameDirectory = Path.Combine(common, "Sven Co-op");
				executableCandidates = CandidatePaths(resolvedGameDirectory, OperatingSystem.IsWindows() ? ["svencoop.exe", "svencoop.sh", "svencoop"] : ["svencoop.sh", "svencoop", "svencoop.exe"]);
				arguments = ["-console", "+sv_cheats 1", "+map", mapName];
				break;
			case MapTarget.Hl2:
				resolvedGameDirectory = Path.Combine(common, "Half-Life 2");
				executableCandidates = CandidatePaths(resolvedGameDirectory, OperatingSystem.IsWindows() ? ["hl2.exe", Path.Combine("bin", "hl2.exe"), "hl2.sh", "hl2", Path.Combine("bin", "hl2.sh")] : ["hl2.sh", "hl2", Path.Combine("bin", "hl2.sh"), "hl2.exe", Path.Combine("bin", "hl2.exe")]);
				arguments = ["-steam", "-game", "hl2", "-console", "+sv_cheats 1", "+map", mapName];
				break;
			case MapTarget.Xash:
				if (string.IsNullOrWhiteSpace(gameDirectory) || !Directory.Exists(gameDirectory))
					throw new DirectoryNotFoundException("The Xash3D game directory was not found. Set Game directory to the folder containing the game's maps folder.");

				resolvedGameDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameDirectory));
				workingDirectoryOverride = Path.GetDirectoryName(resolvedGameDirectory);
				if (workingDirectoryOverride is null)
					throw new InvalidOperationException($"The Xash3D game directory is invalid: '{resolvedGameDirectory}'.");

				executableCandidates = CandidatePaths(workingDirectoryOverride, OperatingSystem.IsWindows() ? ["xash3d.exe", "xash3d.sh", "xash3d"] : ["xash3d.sh", "xash3d", "xash3d.exe"]);
				expectedMapsDirectory = Path.Combine(resolvedGameDirectory, "maps");
				arguments = ["-game", Path.GetFileName(resolvedGameDirectory), "-console", "+sv_cheats 1", "+map", mapName];
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(target), target, "Unknown game profile.");
		}

		string executable = ResolveExecutable(executableCandidates, executableOverride, target);
		string workingDirectory = workingDirectoryOverride ?? Path.GetDirectoryName(executable)!;
		expectedMapsDirectory ??= target switch
		{
			MapTarget.Hl1 => Path.Combine(common, "Half-Life", "valve", "maps"),
			MapTarget.Cs16 => Path.Combine(common, "Half-Life", "cstrike", "maps"),
			MapTarget.Sven => Path.Combine(common, "Sven Co-op", "svencoop", "maps"),
			MapTarget.Hl2 => Path.Combine(common, "Half-Life 2", "hl2", "maps"),
			_ => null
		};
		if (expectedMapsDirectory is not null
			&& !string.Equals(Path.GetFullPath(Path.GetDirectoryName(bspPath)!), Path.GetFullPath(expectedMapsDirectory), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
			throw new InvalidOperationException($"The compiled BSP must be in the selected game's maps folder: '{expectedMapsDirectory}'. Set the BSP output directory there and compile again.");

		return new GameLaunchPlan(target, executable, workingDirectory, arguments, mapName);
	}

	public void Launch(MapTarget target, string bspPath, string commonDirectory, string? executableOverride, string? gameDirectory = null)
	{
		GameLaunchPlan plan = Resolve(target, bspPath, commonDirectory, executableOverride, gameDirectory);
		var startInfo = new ProcessStartInfo
		{
			FileName = plan.ExecutablePath,
			WorkingDirectory = plan.WorkingDirectory,
			UseShellExecute = false
		};
		foreach (string argument in plan.Arguments)
			startInfo.ArgumentList.Add(argument);

		using Process process = Process.Start(startInfo)
			?? throw new InvalidOperationException($"The game did not start: '{plan.ExecutablePath}'.");
	}

	private static string[] CandidatePaths(string root, IReadOnlyList<string> relativePaths) =>
		relativePaths.Select(path => Path.Combine(root, path)).ToArray();

	private static string ResolveExecutable(IReadOnlyList<string> candidates, string? executableOverride, MapTarget target)
	{
		if (!string.IsNullOrWhiteSpace(executableOverride))
		{
			string fullOverride;
			try
			{
				fullOverride = Path.GetFullPath(executableOverride.Trim());
			}
			catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
			{
				throw new InvalidOperationException($"The game executable path is invalid: '{executableOverride}'.", exception);
			}

			if (File.Exists(fullOverride))
				return fullOverride;
			throw new FileNotFoundException($"The configured game executable was not found: '{fullOverride}'.", fullOverride);
		}

		string? found = candidates.FirstOrDefault(File.Exists);
		if (found is not null)
			return found;

		string expected = string.Join(" or ", candidates.Select(Path.GetFileName));
		string note = target == MapTarget.Xash ? " Xash3D is installed separately; set its executable path in Launch settings." : " Set the executable path in Launch settings if your installation uses another location.";
		throw new InvalidOperationException($"Could not find {expected} for profile '{target}'.{note}");
	}
}
