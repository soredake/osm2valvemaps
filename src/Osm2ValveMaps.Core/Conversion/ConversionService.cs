using System.Globalization;

namespace Osm2ValveMaps.Core;

/// <summary>
/// Shared load / analyze / convert pipeline used by both the command line interface and the GUI.
/// Expected validation failures are returned as <see cref="ConversionIssue"/> values; IO and
/// malformed-input failures are raised as exceptions.
/// </summary>
public sealed class ConversionService : IConversionService
{
	private const string OptionsInvalidCode = "options.invalid";
	private const string MaterialsInvalidCode = "materials.invalid";
	private const string WorldLimitCode = "world.limit";
	private const string OutputExistsCode = "output.exists";
	private const string OutputInvalidCode = "output.invalid";
	private const string MapWarningCode = "map.warning";
	/// <summary>Above this area the CLI/GUI recommends cropping or tiling before export.</summary>
	private const double LargeRegionAreaSquareKilometers = 1.0;
	/// <summary>Same default as the CLI's <c>--tile-max-faces</c>; one un-tiled map should stay below it.</summary>
	private const int GoldSrcSingleMapFaceBudget = 4000;

	public LoadedMap Load(string inputPath, CancellationToken ct = default, IProgress<ConversionProgress>? progress = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
		ct.ThrowIfCancellationRequested();
		progress?.Report(new ConversionProgress(ConversionPhase.Loading, $"Loading {Path.GetFileName(inputPath)}..."));
		OsmMap map = OsmReader.Load(inputPath);
		ct.ThrowIfCancellationRequested();
		return new LoadedMap(inputPath, map);
	}

	public ConversionAnalysis Analyze(
		LoadedMap map,
		MapOptions options,
		CancellationToken ct = default,
		IProgress<ConversionProgress>? progress = null)
	{
		ArgumentNullException.ThrowIfNull(map);
		ArgumentNullException.ThrowIfNull(options);
		ct.ThrowIfCancellationRequested();

		var issues = new List<ConversionIssue>();
		bool optionsValid = ValidateOptions(options, issues, addIssues: true);

		var previewOptions = options.Clone();
		previewOptions.Scale = double.IsFinite(options.Scale) && options.Scale > 0 ? options.Scale : 1.0;
		if (!optionsValid)
			return new ConversionAnalysis(options, ConversionPreview.Empty(options.TargetProfile, previewOptions.UnitsPerMeter), issues, map.Map.Warnings, 0, new MapLayout(Array.Empty<PlacedBuilding>(), Array.Empty<PlacedRoad>(), Array.Empty<PlacedVegetation>(), Array.Empty<string>(), 0, 0, 0));

		progress?.Report(new ConversionProgress(ConversionPhase.Partitioning, "Projecting and partitioning buildings..."));
		MapLayout layout = GetLayout(map, options, ct);
		ct.ThrowIfCancellationRequested();

		TargetProfile profile = options.TargetProfile;
		ShellGeometry shell = ComputePreviewShell(layout, options, profile, issues);
		var warnings = map.Map.Warnings.Concat(layout.Warnings).ToList();
		AddLargeRegionWarning(map.Map, options, warnings);
		int skippedBuildings = map.Map.SkippedBuildings + layout.SkippedBuildings;
		if (skippedBuildings > 0)
		{
			issues.Add(new ConversionIssue(
				IssueSeverity.Warning,
				MapWarningCode,
				$"{skippedBuildings} building(s) were skipped."));
		}
		foreach (string warning in warnings)
			issues.Add(new ConversionIssue(IssueSeverity.Warning, MapWarningCode, warning));

		progress?.Report(new ConversionProgress(ConversionPhase.Validating, "Checking limits and materials..."));
		ct.ThrowIfCancellationRequested();

		ConversionPreview preview = BuildPreview(layout, options, shell, profile);
		progress?.Report(new ConversionProgress(ConversionPhase.Completed, "Analysis complete.", 1, 1));
		return new ConversionAnalysis(options, preview, issues, warnings, skippedBuildings, layout);
	}

	public ConversionResult Convert(
		LoadedMap map,
		ConversionRequest request,
		CancellationToken ct = default,
		IProgress<ConversionProgress>? progress = null)
	{
		ArgumentNullException.ThrowIfNull(map);
		ArgumentNullException.ThrowIfNull(request);
		ct.ThrowIfCancellationRequested();

		var issues = new List<ConversionIssue>();
		var files = new List<ConversionFileResult>();

		if (request.Jobs.Count == 0)
		{
			issues.Add(new ConversionIssue(IssueSeverity.Error, "jobs.empty", "Select at least one export format."));
			return new ConversionResult(files, issues);
		}

		progress?.Report(new ConversionProgress(ConversionPhase.Validating, "Validating export options..."));
		var layouts = new MapLayout[request.Jobs.Count];
		var fullPaths = new string[request.Jobs.Count];

		for (int i = 0; i < request.Jobs.Count; i++)
		{
			ConversionJob job = request.Jobs[i];
			if (job.Options is null)
			{
				issues.Add(new ConversionIssue(IssueSeverity.Error, OptionsInvalidCode, "Export options are missing."));
				continue;
			}

			bool optionsValid = ValidateOptions(job.Options, issues, addIssues: true);
			string? fullPath = TryGetFullPath(job.OutputPath, issues);
			if (fullPath is not null)
				fullPaths[i] = fullPath;

			if (!optionsValid)
				continue;

			if (job.Format is ExportFormat.Map or ExportFormat.Vmf)
			{
				progress?.Report(new ConversionProgress(ConversionPhase.Partitioning, "Projecting and partitioning buildings..."));
				MapLayout layout = GetLayout(map, job.Options, ct);
				layouts[i] = layout;
				TargetProfile profile = job.Options.TargetProfile;
				string label = job.Format == ExportFormat.Map
					? $".map ({profile.Name})"
					: $"VMF ({profile.Name})";
				ValidateProfile(layout, job.Options, profile, label, issues, addIssues: true);
				if (job.Format == ExportFormat.Map)
					AddGoldSrcBudgetWarnings(map.Map, layout, job.Options, issues);
			}
			else if (job.Format == ExportFormat.Obj)
			{
				progress?.Report(new ConversionProgress(ConversionPhase.Partitioning, "Projecting and partitioning buildings..."));
				layouts[i] = GetLayout(map, job.Options, ct);
			}

			if (!request.OverwriteExisting && fullPath is not null && TargetExists(job.Format, fullPath))
			{
				issues.Add(new ConversionIssue(
					IssueSeverity.Error,
					OutputExistsCode,
					$"Output file already exists: {job.OutputPath}",
					Field: "outputPath"));
			}
		}

		if (issues.Any(issue => issue.Severity == IssueSeverity.Error))
			return new ConversionResult(files, issues);

		for (int i = 0; i < request.Jobs.Count; i++)
		{
			ct.ThrowIfCancellationRequested();
			ConversionJob job = request.Jobs[i];
			MapLayout layout = layouts[i];
			string fullPath = fullPaths[i];
			progress?.Report(new ConversionProgress(
				ConversionPhase.Exporting,
				$"Exporting {DisplayName(job.Format)} ({i + 1}/{request.Jobs.Count})...",
				i,
				request.Jobs.Count));

			ConversionFileResult result = ExportJob(job, layout, fullPath, ct);
			files.Add(result);
			ct.ThrowIfCancellationRequested();
		}

		progress?.Report(new ConversionProgress(ConversionPhase.Completed, "Export complete.", request.Jobs.Count, request.Jobs.Count));
		return new ConversionResult(files, issues);
	}

	private static ConversionFileResult ExportJob(ConversionJob job, MapLayout layout, string fullPath, CancellationToken ct)
	{
		string? directory = Path.GetDirectoryName(fullPath);
		if (!string.IsNullOrEmpty(directory))
			Directory.CreateDirectory(directory);

		string? extension = Path.GetExtension(fullPath);
		string tempPath = Path.Combine(
			directory ?? string.Empty,
			$".{Path.GetFileNameWithoutExtension(fullPath)}.{Guid.NewGuid():N}.tmp{extension}");

		string resultPath = job.OutputPath;
		try
		{
			switch (job.Format)
			{
				case ExportFormat.Obj:
				{
					ObjExporter.ObjExportResult result = ObjExporter.Export(tempPath, layout, job.Options, ct, Path.GetFileNameWithoutExtension(job.OutputPath));
					string tempMtl = Path.ChangeExtension(tempPath, ".mtl");
					string finalMtl = Path.ChangeExtension(fullPath, ".mtl");
					try
					{
						File.Move(tempPath, fullPath, overwrite: true);
						File.Move(tempMtl, finalMtl, overwrite: true);
					}
					catch
					{
						TryDelete(fullPath);
						TryDelete(tempPath);
						TryDelete(tempMtl);
						throw;
					}

					return new ConversionFileResult(
						ExportFormat.Obj,
						resultPath,
						$"{result.Vertices} vertices, {result.Faces} faces");
				}
				case ExportFormat.Map:
				{
					MapExporter.MapExportResult result = MapExporter.Export(tempPath, layout, job.Options, ct);
					File.Move(tempPath, fullPath, overwrite: true);
					string discarded = result.DiscardedDegenerateParts == 0
						? string.Empty
						: $", omitted {result.DiscardedDegenerateParts} degenerate part(s)";
					string hidden = result.HiddenBrushesRemoved == 0
						? string.Empty
						: $", dropped {result.HiddenBrushesRemoved} hidden brush(es)";
					return new ConversionFileResult(
						ExportFormat.Map,
						resultPath,
						$"{result.Brushes} brushes, {result.PlaneDefinitions} plane definitions, {result.Entities} entities ({job.Options.TargetProfile.Name}){discarded}{hidden}",
						result.Stats);
				}
				case ExportFormat.Vmf:
				{
					VmfExporter.VmfExportResult result = VmfExporter.Export(tempPath, layout, job.Options, ct);
					File.Move(tempPath, fullPath, overwrite: true);
					return new ConversionFileResult(
						ExportFormat.Vmf,
						resultPath,
						$"{result.Solids} solids, {result.Entities} entities ({job.Options.TargetProfile.Name})");
				}
				default:
					throw new ArgumentOutOfRangeException(nameof(job), job.Format, "Unknown export format.");
			}
		}
		finally
		{
			TryDelete(tempPath);
			if (job.Format == ExportFormat.Obj)
				TryDelete(Path.ChangeExtension(tempPath, ".mtl"));
		}
	}

	private static MapLayout GetLayout(LoadedMap map, MapOptions options, CancellationToken ct)
	{
		// The OSM <bounds> is both the projection origin and the export region unless the
		// caller supplies an explicit crop, so ways that extend past the extract are clipped.
		GeoBounds origin = options.Bounds ?? map.Map.Bounds;
		GeoBounds? regionBounds = options.Bounds ?? (map.Map.Bounds.IsValid ? map.Map.Bounds : null);
		var key = new LayoutKey(options.RotationDegrees, regionBounds, options.Layers.Mask, options.ImportRoads, options.ImportVegetation);
		lock (map.LayoutLock)
		{
			if (map.Layouts.TryGetValue(key, out MapLayout? cached))
				return cached;
		}

		ct.ThrowIfCancellationRequested();
		var projection = new MapProjection(origin.CenterLat, origin.CenterLon, options.RotationDegrees);
		MapLayout layout = MapLayout.Build(map.Map, projection, regionBounds, options.ImportRoads, options.ImportVegetation, options.Layers);
		lock (map.LayoutLock)
		{
			map.Layouts[key] = layout;
		}
		return layout;
	}

	private static void AddLargeRegionWarning(OsmMap map, MapOptions options, List<string> warnings)
	{
		GeoBounds region = options.Bounds ?? map.Bounds;
		if (!region.IsValid)
			return;

		double area = RegionAreaSquareKilometers(region);
		if (area <= LargeRegionAreaSquareKilometers)
			return;

		warnings.Add(string.Create(
			CultureInfo.InvariantCulture,
			$"Selected region is {area:0.0} km², above the recommended {LargeRegionAreaSquareKilometers:0.#} km². Use --bounds to crop a smaller area or --tile auto to split the map into compile-sized tiles."));
	}

	private static double RegionAreaSquareKilometers(GeoBounds bounds)
	{
		double latSpan = (bounds.MaxLat - bounds.MinLat) * Math.PI / 180.0;
		double lonSpan = (bounds.MaxLon - bounds.MinLon) * Math.PI / 180.0;
		double height = latSpan * MapProjection.EarthRadiusMeters;
		double width = lonSpan * MapProjection.EarthRadiusMeters * Math.Cos(bounds.CenterLat * Math.PI / 180.0);
		return width * height / 1_000_000.0;
	}

	private static void AddGoldSrcBudgetWarnings(OsmMap map, MapLayout layout, MapOptions options, List<ConversionIssue> issues)
	{
		GeoBounds region = options.Bounds ?? map.Bounds;
		if (!region.IsValid)
			return;

		var projection = new MapProjection(region.CenterLat, region.CenterLon, options.RotationDegrees);
		TileCostEstimator.Cost cost = TileCostEstimator.Estimate(layout, region, projection);
		if (cost.Planes > GoldSrcSingleMapFaceBudget)
		{
			issues.Add(new ConversionIssue(
				IssueSeverity.Warning,
				MapWarningCode,
				string.Create(
					CultureInfo.InvariantCulture,
					$"Estimated {cost.Planes} face-plane definitions for one map, above the {GoldSrcSingleMapFaceBudget} budget. Re-export with '--tile auto' to split the region into compile-sized tiles.")));
		}

		int clipnodeBudget = (int)(ClipnodeEstimate.GoldSrcLimit * ClipnodeEstimate.SafeFraction);
		if (cost.Clipnodes > clipnodeBudget)
		{
			issues.Add(new ConversionIssue(
				IssueSeverity.Warning,
				MapWarningCode,
				string.Create(
					CultureInfo.InvariantCulture,
					$"Estimated {cost.Clipnodes} collision clipnodes, above the safe GoldSrc budget of {clipnodeBudget} (MAX_MAP_CLIPNODES is {ClipnodeEstimate.GoldSrcLimit}). Re-export with '--tile auto'.")));
		}
	}

	private static bool ValidateOptions(MapOptions options, List<ConversionIssue> issues, bool addIssues)
	{
		try
		{
			options.Validate();
			return true;
		}
		catch (ArgumentException ex)
		{
			if (!addIssues)
				return false;

			string? field = ex.ParamName?.ToLowerInvariant() switch
			{
				"scale" => "scale",
				"rotationdegrees" => "rotation",
				_ => null
			};
			string message = ex.Message;
			int newline = message.IndexOfAny(new[] { '\r', '\n' });
			if (newline >= 0)
				message = message[..newline];
			issues.Add(new ConversionIssue(IssueSeverity.Error, OptionsInvalidCode, message, Field: field));
			return false;
		}
	}

	private static void ValidateProfile(
		MapLayout layout,
		MapOptions options,
		TargetProfile profile,
		string formatLabel,
		List<ConversionIssue> issues,
		bool addIssues)
	{
		try
		{
			MaterialPalette.ForProfile(profile, options.Materials);
		}
		catch (ArgumentException ex)
		{
			if (addIssues)
			{
				issues.Add(new ConversionIssue(
					IssueSeverity.Error,
					MaterialsInvalidCode,
					ex.Message,
					Field: "materials"));
			}
			return;
		}

		try
		{
			ShellGeometry.Compute(layout, options, profile, formatLabel);
		}
		catch (MapLimitException ex)
		{
			if (addIssues)
			{
				issues.Add(new ConversionIssue(
					IssueSeverity.Error,
					WorldLimitCode,
					ex.Message,
					Field: "scale",
					SuggestedScale: ex.SuggestedScale));
			}
		}
	}

	private static ShellGeometry ComputePreviewShell(
		MapLayout layout,
		MapOptions options,
		TargetProfile profile,
		List<ConversionIssue> issues)
	{
		try
		{
			MaterialPalette.ForProfile(profile, options.Materials);
		}
		catch (ArgumentException ex)
		{
			issues.Add(new ConversionIssue(IssueSeverity.Error, MaterialsInvalidCode, ex.Message, Field: "materials"));
		}

		try
		{
			return ShellGeometry.Compute(layout, options, profile, "Export");
		}
		catch (MapLimitException ex)
		{
			issues.Add(new ConversionIssue(
				IssueSeverity.Error,
				WorldLimitCode,
				ex.Message,
				Field: "scale",
				SuggestedScale: ex.SuggestedScale));

			// Show the user what the map and an unconstrained shell would look like while the limit error is unresolved.
			TargetProfile unlimited = profile with { WorldLimit = double.MaxValue };
			return ShellGeometry.Compute(layout, options, unlimited, "Export");
		}
	}

	private static ConversionPreview BuildPreview(MapLayout layout, MapOptions options, ShellGeometry shell, TargetProfile profile)
	{
		double unitsPerMeter = options.UnitsPerMeter;
		var buildings = new List<PreviewBuilding>(layout.Buildings.Count);
		foreach (PlacedBuilding building in layout.Buildings)
		{
			BuildingVerticalExtent extent = BuildingVerticalExtent.Resolve(building.Height, building.MinHeight);
			double bottomUnits = extent.BottomMeters * unitsPerMeter;
			double topUnits = extent.TopMeters * unitsPerMeter;
			var parts = new List<IReadOnlyList<PreviewPoint>>(building.Parts.Count);
			foreach (Polygon part in building.Parts)
			{
				var points = new List<PreviewPoint>(part.Count);
				foreach (Vec3 vertex in part.Vertices)
					points.Add(new PreviewPoint(vertex.X * unitsPerMeter, vertex.Z * unitsPerMeter));
				parts.Add(points);
			}

			buildings.Add(new PreviewBuilding(parts, bottomUnits, topUnits));
		}

		var roads = new List<PreviewRoad>(layout.Roads.Count);
		foreach (PlacedRoad road in layout.Roads)
		{
			var centerline = new List<PreviewPoint>(road.Centerline.Length);
			foreach (Vec3 vertex in road.Centerline)
				centerline.Add(new PreviewPoint(vertex.X * unitsPerMeter, vertex.Z * unitsPerMeter));
			roads.Add(new PreviewRoad(centerline, road.Width * unitsPerMeter));
		}

		var vegetation = new List<PreviewVegetation>(layout.Vegetation.Count);
		foreach (PlacedVegetation veg in layout.Vegetation)
		{
			Vec3 pos = veg.Position;
			var previewPos = new PreviewPoint(pos.X * unitsPerMeter, pos.Z * unitsPerMeter);
			IReadOnlyList<PreviewPoint>? footprint = null;
			if (veg.Footprint is Polygon poly)
				footprint = ToPreviewPoints(poly, unitsPerMeter);
			vegetation.Add(new PreviewVegetation(previewPos, footprint, veg.Type));
		}

		var waterBodies = new List<PreviewWaterBody>(layout.WaterBodies.Count);
		foreach (PlacedWaterBody water in layout.WaterBodies)
		{
			IReadOnlyList<PreviewPoint>? footprint = water.Footprint is not null ? ToPreviewPoints(water.Footprint, unitsPerMeter) : null;
			IReadOnlyList<PreviewPoint>? centerline = water.Centerline is not null ? ToPreviewPoints(water.Centerline, unitsPerMeter) : null;
			waterBodies.Add(new PreviewWaterBody(footprint, centerline, water.Width * unitsPerMeter, water.Source.IsLinear));
		}

		var landuse = new List<PreviewLanduse>(layout.Landuse.Count);
		foreach (PlacedLanduse area in layout.Landuse)
			landuse.Add(new PreviewLanduse(ToPreviewPoints(area.Footprint, unitsPerMeter), area.Source.Landuse));

		var railways = new List<PreviewRailway>(layout.Railways.Count);
		foreach (PlacedRailway railway in layout.Railways)
			railways.Add(new PreviewRailway(ToPreviewPoints(railway.Centerline, unitsPerMeter), railway.GaugeMeters * unitsPerMeter));

		var barriers = new List<PreviewBarrier>(layout.Barriers.Count);
		foreach (PlacedBarrier barrier in layout.Barriers)
			barriers.Add(new PreviewBarrier(ToPreviewPoints(barrier.Centerline, unitsPerMeter), barrier.HeightMeters * unitsPerMeter));

		var pointFeatures = new List<PreviewPointFeature>(layout.Points.Count);
		foreach (PlacedPoint point in layout.Points)
			pointFeatures.Add(new PreviewPointFeature(ToPreviewPoint(point.Position, unitsPerMeter), point.Source.Kind, point.Source.Layer));

		var powerLines = new List<PreviewPowerLine>(layout.PowerLines.Count);
		foreach (PlacedPowerLine line in layout.PowerLines)
			powerLines.Add(new PreviewPowerLine(ToPreviewPoints(line.Centerline, unitsPerMeter), line.HeightMeters * unitsPerMeter));

		var boundaries = new List<PreviewBoundary>(layout.Boundaries.Count);
		foreach (PlacedBoundary boundary in layout.Boundaries)
			boundaries.Add(new PreviewBoundary(ToPreviewPoints(boundary.Centerline, unitsPerMeter)));

		var routes = new List<PreviewRoute>(layout.Routes.Count);
		foreach (PlacedRoute route in layout.Routes)
		{
			var segments = new List<IReadOnlyList<PreviewPoint>>(route.Segments.Count);
			foreach (Vec3[] segment in route.Segments)
				segments.Add(ToPreviewPoints(segment, unitsPerMeter));
			routes.Add(new PreviewRoute(segments, route.Source.RouteType));
		}

		var restrictions = new List<PreviewRestriction>(layout.Restrictions.Count);
		foreach (PlacedRestriction restriction in layout.Restrictions)
			restrictions.Add(new PreviewRestriction(ToPreviewPoint(restriction.Position, unitsPerMeter)));

		var indoorPassages = new List<PreviewIndoorPassage>(layout.IndoorPassages.Count);
		foreach (PlacedIndoorPassage passage in layout.IndoorPassages)
			indoorPassages.Add(new PreviewIndoorPassage(ToPreviewPoints(passage.Centerline, unitsPerMeter), passage.WidthMeters * unitsPerMeter));

		var indoorAreas = new List<PreviewIndoorArea>(layout.IndoorAreas.Count);
		foreach (PlacedIndoorArea area in layout.IndoorAreas)
			indoorAreas.Add(new PreviewIndoorArea(ToPreviewPoints(area.Footprint, unitsPerMeter), area.LevelMeters * unitsPerMeter));

		Vec3 spawn = shell.SpawnPlanPosition;
		Vec3 light = shell.LightOrigin;
		var previewShell = new PreviewShell(
			shell.HasBuildings,
			shell.OuterMin.X,
			shell.OuterMax.X,
			shell.OuterMin.Y,
			shell.OuterMax.Y,
			shell.InnerMin.X,
			shell.InnerMax.X,
			shell.InnerMin.Y,
			shell.InnerMax.Y,
			spawn.X,
			spawn.Y,
			light.X,
			light.Y);

		return new ConversionPreview(
			buildings,
			roads,
			vegetation,
			previewShell,
			profile.WorldLimit,
			unitsPerMeter,
			waterBodies,
			landuse,
			railways,
			barriers,
			pointFeatures,
			powerLines,
			boundaries,
			routes,
			restrictions,
			indoorPassages,
			indoorAreas);
	}

	private static PreviewPoint ToPreviewPoint(Vec3 vertex, double unitsPerMeter) =>
		new(vertex.X * unitsPerMeter, vertex.Z * unitsPerMeter);

	private static IReadOnlyList<PreviewPoint> ToPreviewPoints(Polygon polygon, double unitsPerMeter)
	{
		var points = new List<PreviewPoint>(polygon.Count);
		foreach (Vec3 vertex in polygon.Vertices)
			points.Add(ToPreviewPoint(vertex, unitsPerMeter));
		return points;
	}

	private static IReadOnlyList<PreviewPoint> ToPreviewPoints(Vec3[] vertices, double unitsPerMeter)
	{
		var points = new List<PreviewPoint>(vertices.Length);
		foreach (Vec3 vertex in vertices)
			points.Add(ToPreviewPoint(vertex, unitsPerMeter));
		return points;
	}

	private static string? TryGetFullPath(string? path, List<ConversionIssue> issues)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			issues.Add(new ConversionIssue(IssueSeverity.Error, OutputInvalidCode, "An output path is required.", Field: "outputPath"));
			return null;
		}

		try
		{
			return Path.GetFullPath(path);
		}
		catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
		{
			issues.Add(new ConversionIssue(IssueSeverity.Error, OutputInvalidCode, $"Invalid output path '{path}': {ex.Message}", Field: "outputPath"));
			return null;
		}
	}

	private static bool TargetExists(ExportFormat format, string fullPath)
	{
		if (File.Exists(fullPath))
			return true;
		return format == ExportFormat.Obj && File.Exists(Path.ChangeExtension(fullPath, ".mtl"));
	}

	private static string DisplayName(ExportFormat format) => format switch
	{
		ExportFormat.Vmf => "VMF",
		ExportFormat.Map => "MAP",
		ExportFormat.Obj => "OBJ",
		_ => format.ToString()
	};

	private static void TryDelete(string path)
	{
		try
		{
			if (File.Exists(path))
				File.Delete(path);
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}
}
