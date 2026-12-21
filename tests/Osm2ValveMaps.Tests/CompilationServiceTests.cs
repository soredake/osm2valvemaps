using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public sealed class CompilationServiceTests
{
	[Fact]
	public void Compile_AddsPlaneCountAndGuidanceWhenCsgReportsInternalPlaneLimit()
	{
		using var temp = new TempDirectory();
		string mapPath = CreateMap(temp);

		CompilationPlan plan = CreatePlan(temp, mapPath);
		var service = new CompilationService(new FailingProcessRunner(
			CompileStage.Csg,
			"Exceeded MAX_INTERNAL_MAP_PLANES"));

		CompilationResult result = service.Compile(plan);

		Assert.False(result.Succeeded);
		ConversionIssue issue = Assert.Single(result.Issues);
		Assert.Contains("Exceeded MAX_INTERNAL_MAP_PLANES", issue.Message);
		Assert.Contains("The MAP has 4 face plane definitions", issue.Message);
		Assert.Contains("Reduce the map area or simplify building footprints", issue.Message);
		Assert.Contains("changing scale alone is not a reliable fix", issue.Message);
	}

	[Fact]
	public void Compile_AddsSourceGeometryGuidanceWhenBspReportsVertexLimit()
	{
		using var temp = new TempDirectory();
		string mapPath = CreateMap(temp);

		CompilationPlan plan = CreatePlan(temp, mapPath);
		var service = new CompilationService(new FailingProcessRunner(
			CompileStage.Bsp,
			"Error: Exceeded MAX_MAP_VERTS"));

		CompilationResult result = service.Compile(plan);

		Assert.False(result.Succeeded);
		ConversionIssue issue = Assert.Single(result.Issues);
		Assert.Contains("generated vertex limit", issue.Message);
		Assert.Contains("4 source face plane definitions", issue.Message);
		Assert.Contains("Reduce the geographic area or simplify building footprints", issue.Message);
		Assert.Contains("scale may change BSP splits but does not remove source faces", issue.Message);
	}

	[Fact]
	public void Compile_AddsCollisionHullGuidanceWhenBspReportsClipnodeLimit()
	{
		using var temp = new TempDirectory();
		string mapPath = CreateMap(temp);
		CompilationPlan plan = CreatePlan(temp, mapPath);
		var service = new CompilationService(new FailingProcessRunner(
			CompileStage.Bsp,
			"Error: Exceeded MAX_MAP_CLIPNODES"));

		CompilationResult result = service.Compile(plan);

		Assert.False(result.Succeeded);
		ConversionIssue issue = Assert.Single(result.Issues);
		Assert.Contains("collision-hull clipnode limit", issue.Message);
		Assert.Contains("Reduce the geographic area or simplify building footprints", issue.Message);
	}

	private static string CreateMap(TempDirectory temp)
	{
		string mapPath = temp.File("city.map");
		File.WriteAllText(mapPath, """
			{
			"classname" "worldspawn"
			"wad" ""
			{
			(0 0 0) (0 1 0) (1 1 0) WALL [ 1 0 0 0 ] [ 0 0 -1 0 ] 0 1 1
			(0 0 0) (1 0 0) (1 1 0) WALL [ 1 0 0 0 ] [ 0 0 -1 0 ] 0 1 1
			(0 0 0) (1 0 0) (1 0 1) WALL [ 1 0 0 0 ] [ 0 0 -1 0 ] 0 1 1
			(0 0 0) (0 0 1) (1 0 1) WALL [ 1 0 0 0 ] [ 0 0 -1 0 ] 0 1 1
			}
			}
			""");
		return mapPath;
	}

	private static CompilationPlan CreatePlan(TempDirectory temp, string mapPath)
	{
		return new CompilationPlan(
			MapTarget.Sven,
			ExportFormat.Map,
			mapPath,
			temp.File("maps/city.bsp"),
			[
				new CompileTool(CompileStage.Csg, "CSG", "fake-csg.exe"),
				new CompileTool(CompileStage.Bsp, "BSP", "fake-bsp.exe")
			],
			[],
			[],
			null,
			"Sven Co-op SDK",
			RunVisibility: false,
			RunLighting: false);
	}

	private sealed class FailingProcessRunner(CompileStage failureStage, string output) : IProcessRunner
	{
		public ProcessRunResult Run(string executablePath, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct)
		{
			CompileStage currentStage = Path.GetFileNameWithoutExtension(executablePath) == "fake-csg"
				? CompileStage.Csg
				: CompileStage.Bsp;
			return currentStage == failureStage
				? new ProcessRunResult(1, output, Started: true)
				: new ProcessRunResult(0, "ok", Started: true);
		}
	}
}
