using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class ConversionServiceTests
{
	private static (ConversionService Service, LoadedMap Map, string Input) LoadSimple(TempDirectory temp)
	{
		string input = temp.File("building.osm");
		File.WriteAllText(input, TestHelpers.SimpleOsm);
		var service = new ConversionService();
		return (service, service.Load(input), input);
	}

	private static string[] FilesExceptInput(TempDirectory temp, string input) =>
		Directory.GetFiles(temp.Path).Where(path => !string.Equals(path, input, StringComparison.OrdinalIgnoreCase)).ToArray();

	[Fact]
	public void UnitsPerMeter_UsesSourceScaleAndGoldSrcFactor()
	{
		var source = new MapOptions { Target = MapTarget.Hl2 };
		var goldSrc = new MapOptions { Target = MapTarget.Hl1 };
		var goldSrcWithMultiplier = new MapOptions { Target = MapTarget.Cs16, Scale = 2 };

		Assert.Equal(52.49, source.UnitsPerMeter, 2);
		Assert.Equal(MapOptions.GoldSrcUnitsPerMeter, goldSrc.UnitsPerMeter, 4);
		Assert.Equal(MapOptions.GoldSrcUnitsPerMeter * 2, goldSrcWithMultiplier.UnitsPerMeter, 3);
	}

	[Fact]
	public void WithTarget_RecalculatesUnitsPerMeterWithoutChangingUserScale()
	{
		var source = new MapOptions { Target = MapTarget.Hl2, Scale = 1.5 };

		MapOptions goldSrc = source.WithTarget(MapTarget.Sven);
		MapOptions backToSource = goldSrc.WithTarget(MapTarget.Hl2);

		Assert.Equal(1.5, goldSrc.Scale);
		Assert.Equal(MapOptions.GoldSrcUnitsPerMeter * 1.5, goldSrc.UnitsPerMeter, 4);
		Assert.Equal(52.49 * 1.5, backToSource.UnitsPerMeter, 4);
	}

	[Fact]
	public void Analyze_InvalidGoldSrcScale_EmptyPreviewKeepsProfileScale()
	{
		using var temp = new TempDirectory();
		(ConversionService service, LoadedMap map, _) = LoadSimple(temp);

		ConversionAnalysis analysis = service.Analyze(map, new MapOptions { Target = MapTarget.Hl1, Scale = 0 });

		Assert.True(analysis.HasErrors);
		Assert.Equal(MapOptions.GoldSrcUnitsPerMeter, analysis.Preview.UnitsPerMeter, 4);
	}

	[Fact]
	public void Load_ParsesInputAndBuildsLayoutOnce()
	{
		using var temp = new TempDirectory();
		(ConversionService service, LoadedMap map, _) = LoadSimple(temp);

		ConversionAnalysis first = service.Analyze(map, new MapOptions());
		ConversionAnalysis second = service.Analyze(map, new MapOptions { Scale = 2 });

		Assert.False(first.HasErrors);
		PreviewBuilding building = Assert.Single(first.Preview.Buildings);
		Assert.Single(building.Parts);
		Assert.Equal(4, building.Parts[0].Count);
		Assert.Equal(4 * MapOptions.BaseUnitsPerMeter, building.BottomUnits, 6);
		Assert.Equal(10 * MapOptions.BaseUnitsPerMeter, building.TopUnits, 6);
		Assert.Equal(MapOptions.BaseUnitsPerMeter, first.Preview.UnitsPerMeter);
		Assert.Equal(16384, first.Preview.WorldLimit);

		double maxX = building.Parts[0].Max(point => point.X);
		double maxY = building.Parts[0].Max(point => point.Y);
		Assert.Equal(2 * MapOptions.BaseUnitsPerMeter, second.Preview.UnitsPerMeter);
		Assert.Equal(20 * MapOptions.BaseUnitsPerMeter, second.Preview.Buildings[0].TopUnits, 6);
		Assert.Equal(maxX * 2, second.Preview.Buildings[0].Parts[0].Max(point => point.X), 6);
		Assert.Equal(maxY * 2, second.Preview.Buildings[0].Parts[0].Max(point => point.Y), 6);
	}

	[Fact]
	public void Analyze_BuildsShellSpawnAndLightPlacement()
	{
		using var temp = new TempDirectory();
		(ConversionService service, LoadedMap map, _) = LoadSimple(temp);

		ConversionAnalysis analysis = service.Analyze(map, new MapOptions());

		PreviewShell shell = analysis.Preview.Shell;
		PreviewBuilding building = Assert.Single(analysis.Preview.Buildings);
		double buildingMinX = building.Parts[0].Min(point => point.X);
		double buildingMaxX = building.Parts[0].Max(point => point.X);
		double buildingMinY = building.Parts[0].Min(point => point.Y);
		double buildingMaxY = building.Parts[0].Max(point => point.Y);

		Assert.True(shell.HasBuildings);
		Assert.Equal(buildingMinX - 128, shell.InnerMinX, 6);
		Assert.Equal(buildingMaxX + 128, shell.InnerMaxX, 6);
		Assert.Equal(buildingMinY - 128, shell.InnerMinY, 6);
		Assert.Equal(buildingMaxY + 128, shell.InnerMaxY, 6);
		Assert.Equal(shell.InnerMinX - 64, shell.OuterMinX, 6);
		Assert.Equal(shell.InnerMaxX + 64, shell.OuterMaxX, 6);
		Assert.Equal(shell.InnerMinY - 64, shell.OuterMinY, 6);
		Assert.Equal(shell.InnerMaxY + 64, shell.OuterMaxY, 6);
		// The spawn and light are the centre of the clear interior, so both
		// equal the shell inner centre (which is the map centre).
		double innerXCenter = (buildingMinX - 128 + buildingMaxX + 128) * 0.5;
		double innerYCenter = (buildingMinY - 128 + buildingMaxY + 128) * 0.5;
		Assert.Equal(innerXCenter, shell.SpawnX, 6);
		Assert.Equal(innerYCenter, shell.SpawnY, 6);
		Assert.Equal((shell.InnerMinX + shell.InnerMaxX) * 0.5, shell.LightX, 6);
		Assert.Equal((shell.InnerMinY + shell.InnerMaxY) * 0.5, shell.LightY, 6);
		Assert.Empty(analysis.Issues);
	}

	[Fact]
	public void Analyze_WorldLimit_ReportsOneStructuredIssueWithSuggestion()
	{
		using var temp = new TempDirectory();
		(ConversionService service, LoadedMap map, _) = LoadSimple(temp);
		var options = new MapOptions { Target = MapTarget.Hl1, Scale = 50 };

		ConversionAnalysis analysis = service.Analyze(map, options);

		ConversionIssue issue = Assert.Single(analysis.Issues);
		Assert.Equal(IssueSeverity.Error, issue.Severity);
		Assert.Equal("world.limit", issue.Code);
		Assert.Equal("scale", issue.Field);
		Assert.Equal(9.916, issue.SuggestedScale!.Value, 6);
		Assert.True(analysis.HasErrors);
		// The preview still shows the unconstrained shell so the UI can draw the map while the limit is unresolved.
		Assert.NotNull(analysis.Preview);
		Assert.True(analysis.Preview.Shell.OuterMaxX > 4096 || analysis.Preview.Shell.OuterMaxY > 4096);

		ConversionAnalysis fixedAnalysis = service.Analyze(map, new MapOptions { Target = MapTarget.Hl1, Scale = issue.SuggestedScale.Value });
		Assert.False(fixedAnalysis.HasErrors);
		Assert.DoesNotContain(fixedAnalysis.Issues, item => item.Severity == IssueSeverity.Error);
	}

	[Fact]
	public void Analyze_PreviewUsesUnlimitedShellWhileLimitErrorRemains()
	{
		using var temp = new TempDirectory();
		(ConversionService service, LoadedMap map, _) = LoadSimple(temp);

		ConversionAnalysis analysis = service.Analyze(map, new MapOptions { Target = MapTarget.Hl2, Scale = 2000 });

		ConversionIssue issue = Assert.Single(analysis.Issues);
		Assert.Equal("world.limit", issue.Code);
		Assert.Equal(30.847, issue.SuggestedScale!.Value, 6);
		Assert.Equal(16384, analysis.Preview.WorldLimit);
		Assert.True(analysis.Preview.Shell.HasBuildings);
		Assert.True(analysis.Preview.Shell.OuterMaxX > 16384);
	}

	[Theory]
	[InlineData(0.0, "scale")]
	[InlineData(-1.0, "scale")]
	[InlineData(double.NaN, "scale")]
	public void Analyze_InvalidScale_ReturnsOptionsIssue(double scale, string expectedField)
	{
		using var temp = new TempDirectory();
		(ConversionService service, LoadedMap map, _) = LoadSimple(temp);

		ConversionAnalysis analysis = service.Analyze(map, new MapOptions { Scale = scale });

		ConversionIssue issue = Assert.Single(analysis.Issues);
		Assert.Equal(IssueSeverity.Error, issue.Severity);
		Assert.Equal("options.invalid", issue.Code);
		Assert.Equal(expectedField, issue.Field);
		Assert.True(analysis.HasErrors);
		Assert.Empty(analysis.Preview.Buildings);
	}

	[Fact]
	public void Analyze_InvalidRotation_ReturnsOptionsIssue()
	{
		using var temp = new TempDirectory();
		(ConversionService service, LoadedMap map, _) = LoadSimple(temp);

		ConversionAnalysis analysis = service.Analyze(map, new MapOptions { RotationDegrees = double.NaN });

		ConversionIssue issue = Assert.Single(analysis.Issues);
		Assert.Equal("options.invalid", issue.Code);
		Assert.Equal("rotation", issue.Field);
	}

	[Fact]
	public void Analyze_GoldSrcMaterialOverrideTooLong_ReturnsSingleMaterialsIssue()
	{
		using var temp = new TempDirectory();
		(ConversionService service, LoadedMap map, _) = LoadSimple(temp);
		var options = new MapOptions
		{
			Target = MapTarget.Hl1,
			Materials = new MaterialOverrides { Wall = "C1A0_LABW7_EXTRA" }
		};

		ConversionAnalysis analysis = service.Analyze(map, options);

		ConversionIssue issue = Assert.Single(analysis.Issues);
		Assert.Equal(IssueSeverity.Error, issue.Severity);
		Assert.Equal("materials.invalid", issue.Code);
		Assert.Equal("materials", issue.Field);
		Assert.NotNull(analysis.Preview);

		// The same name is a valid Source material path when the profile is hl2.
		ConversionAnalysis sourceAnalysis = service.Analyze(map, new MapOptions
		{
			Target = MapTarget.Hl2,
			Materials = new MaterialOverrides { Wall = "C1A0_LABW7_EXTRA" }
		});
		Assert.False(sourceAnalysis.HasErrors);
	}

	[Fact]
	public void Analyze_WarningsIncludeSkippedBuildings()
	{
		using var temp = new TempDirectory();
		string input = temp.File("with-skip.osm");
		File.WriteAllText(input, """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
			  <bounds minlat="0" minlon="0" maxlat="0.0001" maxlon="0.0001"/>
			  <node id="1" lat="0" lon="0"/>
			  <node id="2" lat="0" lon="0.0001"/>
			  <node id="3" lat="0.0001" lon="0.0001"/>
			  <node id="4" lat="0.0001" lon="0"/>
			  <way id="10">
			    <nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="1"/>
			    <tag k="building" v="yes"/><tag k="height" v="10"/>
			  </way>
			  <way id="11">
			    <nd ref="1"/><nd ref="999"/>
			    <tag k="building" v="yes"/>
			  </way>
			</osm>
			""");
		var service = new ConversionService();
		LoadedMap map = service.Load(input);

		ConversionAnalysis analysis = service.Analyze(map, new MapOptions());

		Assert.Single(analysis.Preview.Buildings);
		Assert.True(analysis.SkippedBuildings >= 1);
		Assert.Contains(analysis.Issues, issue => issue.Message.Contains("building(s) were skipped", StringComparison.OrdinalIgnoreCase));
		Assert.All(analysis.Issues, issue => Assert.Equal(IssueSeverity.Warning, issue.Severity));
		Assert.All(analysis.Issues, issue => Assert.Equal("map.warning", issue.Code));
		Assert.False(analysis.HasErrors);
	}

	[Fact]
	public void Analyze_LargeRegion_RecommendsBoundsOrTiling()
	{
		using var temp = new TempDirectory();
		string input = temp.File("large.osm");
		File.WriteAllText(input, TestHelpers.OsmWithBuildings([(0.01, 0.01, 0.01, 10)]));
		var service = new ConversionService();
		LoadedMap map = service.Load(input);

		ConversionAnalysis analysis = service.Analyze(map, new MapOptions { Target = MapTarget.Sven });

		ConversionIssue warning = Assert.Single(analysis.Issues, issue =>
			issue.Severity == IssueSeverity.Warning && issue.Message.Contains("km²", StringComparison.Ordinal));
		Assert.Contains("--bounds", warning.Message, StringComparison.Ordinal);
		Assert.Contains("--tile auto", warning.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Analyze_CancelledToken_Throws()
	{
		using var temp = new TempDirectory();
		(ConversionService service, LoadedMap map, _) = LoadSimple(temp);
		using var cts = new CancellationTokenSource();
		cts.Cancel();

		Assert.ThrowsAny<OperationCanceledException>(() => service.Analyze(map, new MapOptions(), cts.Token));
	}

	[Fact]
	public void Convert_ValidVmfJob_WritesFileAndReturnsSummary()
	{
		using var temp = new TempDirectory();
		(ConversionService service, LoadedMap map, string input) = LoadSimple(temp);
		string output = temp.File("building.vmf");

		ConversionResult result = service.Convert(map, new ConversionRequest(
			[new ConversionJob(ExportFormat.Vmf, new MapOptions(), output)]));

		Assert.True(result.Succeeded);
		ConversionFileResult file = Assert.Single(result.Files);
		Assert.Equal(ExportFormat.Vmf, file.Format);
		Assert.Equal(output, file.Path);
		Assert.Contains("(hl2)", file.Summary);
		Assert.Contains("versioninfo", File.ReadAllText(output));
		Assert.Equal([output], FilesExceptInput(temp, input));
	}

	[Fact]
	public void Convert_ValidObjJob_UsesFinalNameInMaterialLibrary()
	{
		using var temp = new TempDirectory();
		(ConversionService service, LoadedMap map, string input) = LoadSimple(temp);
		string output = temp.File("BUILDING.obj");

		ConversionResult result = service.Convert(map, new ConversionRequest(
			[new ConversionJob(ExportFormat.Obj, new MapOptions { Target = MapTarget.Hl2, Scale = 2000 }, output)]));

		Assert.True(result.Succeeded);
		string objText = File.ReadAllText(output);
		Assert.Contains("mtllib BUILDING.mtl\n", objText);
		Assert.Contains("o BUILDING\n", objText);
		Assert.True(File.Exists(temp.File("BUILDING.mtl")));
		Assert.Equal(2, FilesExceptInput(temp, input).Length);
	}

	[Fact]
	public void Convert_OverwriteRefused_LeavesExistingFileAndReportsIssue()
	{
		using var temp = new TempDirectory();
		(ConversionService service, LoadedMap map, _) = LoadSimple(temp);
		string output = temp.File("building.vmf");
		File.WriteAllText(output, "sentinel");

		ConversionResult result = service.Convert(map, new ConversionRequest(
			[new ConversionJob(ExportFormat.Vmf, new MapOptions(), output)],
			OverwriteExisting: false));

		Assert.False(result.Succeeded);
		Assert.Empty(result.Files);
		ConversionIssue issue = Assert.Single(result.Issues);
		Assert.Equal("output.exists", issue.Code);
		Assert.Equal("outputPath", issue.Field);
		Assert.Equal("sentinel", File.ReadAllText(output));
	}

	[Fact]
	public void Convert_OverwriteAllowed_ReplacesExistingFile()
	{
		using var temp = new TempDirectory();
		(ConversionService service, LoadedMap map, _) = LoadSimple(temp);
		string output = temp.File("building.vmf");
		File.WriteAllText(output, "sentinel");

		ConversionResult result = service.Convert(map, new ConversionRequest(
			[new ConversionJob(ExportFormat.Vmf, new MapOptions(), output)],
			OverwriteExisting: true));

		Assert.True(result.Succeeded);
		Assert.DoesNotContain("sentinel", File.ReadAllText(output));
	}

	[Fact]
	public void Convert_ValidationFailure_WritesNoFilesAtAll()
	{
		using var temp = new TempDirectory();
		(ConversionService service, LoadedMap map, string input) = LoadSimple(temp);
		var options = new MapOptions { Target = MapTarget.Hl1, Scale = 50 };
		var request = new ConversionRequest(
		[
			new ConversionJob(ExportFormat.Map, options, temp.File("building.map")),
			new ConversionJob(ExportFormat.Vmf, options, temp.File("building.vmf")),
			new ConversionJob(ExportFormat.Obj, options, temp.File("building.obj"))
		]);

		ConversionResult result = service.Convert(map, request);

		Assert.False(result.Succeeded);
		Assert.Empty(result.Files);
		Assert.Contains(result.Issues, issue => issue.Code == "world.limit" && issue.Field == "scale");
		Assert.DoesNotContain(result.Issues, issue => issue.Code == "materials.invalid");
		Assert.Empty(FilesExceptInput(temp, input));
	}

	[Fact]
	public void Convert_UsesPerJobOptionsAndCreatesNestedDirectories()
	{
		using var temp = new TempDirectory();
		(ConversionService service, LoadedMap map, _) = LoadSimple(temp);
		string mapPath = temp.File(Path.Combine("maps", "building.map"));
		string vmfPath = temp.File(Path.Combine("vmf", "building.vmf"));

		ConversionResult result = service.Convert(map, new ConversionRequest(
		[
			new ConversionJob(ExportFormat.Map, new MapOptions { Target = MapTarget.Hl1 }, mapPath),
			new ConversionJob(ExportFormat.Vmf, new MapOptions { Target = MapTarget.Hl2 }, vmfPath)
		]));

		Assert.True(result.Succeeded);
		Assert.Equal(2, result.Files.Count);
		Assert.Contains("(hl1)", result.Files[0].Summary);
		Assert.Contains("(hl2)", result.Files[1].Summary);
		Assert.Contains("info_player_start", File.ReadAllText(mapPath));
		Assert.Contains("info_player_start", File.ReadAllText(vmfPath));
	}

	[Fact]
	public void Convert_EmptyJobs_ReturnsJobsIssue()
	{
		using var temp = new TempDirectory();
		(ConversionService service, LoadedMap map, _) = LoadSimple(temp);

		ConversionResult result = service.Convert(map, new ConversionRequest([]));

		ConversionIssue issue = Assert.Single(result.Issues);
		Assert.Equal("jobs.empty", issue.Code);
		Assert.False(result.Succeeded);
	}

	[Fact]
	public void Convert_CancelledAfterFirstFile_LeavesFirstFileAndNoTemps()
	{
		using var temp = new TempDirectory();
		(ConversionService service, LoadedMap map, string input) = LoadSimple(temp);
		string vmfPath = temp.File("building.vmf");
		string mapPath = temp.File("building.map");
		using var cts = new CancellationTokenSource();
		var progress = new ActionProgress<ConversionProgress>(item =>
		{
			if (item.Phase == ConversionPhase.Exporting && item.Message.Contains("MAP", StringComparison.Ordinal))
				cts.Cancel();
		});
		var request = new ConversionRequest(
		[
			new ConversionJob(ExportFormat.Vmf, new MapOptions(), vmfPath),
			new ConversionJob(ExportFormat.Map, new MapOptions { Target = MapTarget.Hl1 }, mapPath)
		]);

		Assert.ThrowsAny<OperationCanceledException>(() => service.Convert(map, request, cts.Token, progress));

		Assert.Equal([vmfPath], FilesExceptInput(temp, input));
		Assert.False(File.Exists(mapPath));
		Assert.DoesNotContain(Directory.GetFiles(temp.Path), path => path.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(path).StartsWith('.'));
	}

	[Fact]
	public void Convert_ProgressReportsCompletedAndExportingPhases()
	{
		using var temp = new TempDirectory();
		(ConversionService service, LoadedMap map, _) = LoadSimple(temp);
		var messages = new List<ConversionProgress>();
		var progress = new ActionProgress<ConversionProgress>(messages.Add);

		service.Convert(
			map,
			new ConversionRequest([new ConversionJob(ExportFormat.Vmf, new MapOptions(), temp.File("building.vmf"))]),
			progress: progress);

		Assert.Contains(messages, item => item.Phase == ConversionPhase.Validating);
		Assert.Contains(messages, item => item.Phase == ConversionPhase.Exporting && item.Message == "Exporting VMF (1/1)...");
		Assert.Contains(messages, item => item.Phase == ConversionPhase.Completed);
	}

	[Fact]
	public void Load_InvalidFile_ThrowsOsmFormatException()
	{
		using var temp = new TempDirectory();
		string input = temp.File("broken.osm");
		File.WriteAllText(input, "not xml");

		var service = new ConversionService();
		Assert.Throws<OsmFormatException>(() => service.Load(input));
	}
}
