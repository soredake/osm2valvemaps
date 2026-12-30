using System.Globalization;
using System.Text;
using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

/// <summary>
/// Tests for the expanded OSM import: leisure/amenity areas, street prop classification,
/// region clipping of crossing polygons, tram routes over railways and material mapping.
/// </summary>
public class FeatureImportTests
{
	[Fact]
	public void Areas_ClassifyLanduseLeisureAmenityAndMultipolygons()
	{
		var doc = new OsmDoc();
		doc.Square(0.000, 0.000, 0.0002, Tag("landuse", "residential"));
		doc.Square(0.001, 0.000, 0.0002, Tag("leisure", "park"));
		doc.Square(0.002, 0.000, 0.0002, Tag("leisure", "pitch"));
		doc.Square(0.003, 0.000, 0.0002, Tag("amenity", "parking"));
		doc.Square(0.004, 0.000, 0.0002, Tag("amenity", "school"));
		doc.Square(0.005, 0.000, 0.0002, Tag("landuse", "retail") + Tag("amenity", "marketplace"));
		doc.Square(0.006, 0.000, 0.0002, Tag("amenity", "marketplace"));
		doc.Square(0.007, 0.000, 0.0002, Tag("leisure", "playground"));
		doc.Square(0.008, 0.000, 0.0002, Tag("building", "yes") + Tag("landuse", "residential"));
		long parkOuter = doc.Square(0.010, 0.000, 0.001, Tag("leisure", "park"));
		long parkInner = doc.Square(0.0102, 0.0002, 0.0004, "");
		long parkingOuter = doc.Square(0.012, 0.000, 0.0002, Tag("amenity", "parking"));
		long parkBuilding = doc.Square(0.013, 0.000, 0.0002, Tag("landuse", "park"));
		doc.Relation(201, Tag("type", "multipolygon") + Tag("leisure", "park"), (parkOuter, "outer"), (parkInner, "inner"));
		doc.Relation(202, Tag("type", "multipolygon") + Tag("amenity", "parking"), (parkingOuter, "outer"));
		doc.Relation(203, Tag("type", "multipolygon") + Tag("building", "yes"), (parkBuilding, "outer"));
		long pedOuter = doc.Square(0.014, 0.000, 0.001, "");
		long pedInner = doc.Square(0.0142, 0.0002, 0.0004, "");
		doc.Relation(204, Tag("type", "multipolygon") + Tag("highway", "pedestrian"), (pedOuter, "outer"), (pedInner, "inner"));

		OsmMap map = OsmReader.LoadXml(doc.Build(0, 0.02, 0, 0.02));
		OsmLandusePolygon Get(long id) => map.LandusePolygons.Single(p => p.Id == id);

		Assert.Equal("residential", Get(101).Landuse);
		Assert.False(Get(101).IsGrassSurface);
		Assert.False(Get(101).IsPavedSurface);

		Assert.Equal("park", Get(102).Landuse);
		Assert.True(Get(102).IsGrassSurface);
		Assert.Equal("pitch", Get(103).Landuse);
		Assert.True(Get(103).IsGrassSurface);

		Assert.Equal("parking", Get(104).Landuse);
		Assert.True(Get(104).IsPavedSurface);
		Assert.False(Get(104).IsGrassSurface);

		Assert.Equal("school", Get(105).Landuse);
		Assert.False(Get(105).IsGrassSurface);
		Assert.False(Get(105).IsPavedSurface);

		// The landuse tag wins over the amenity fallback; marketplace alone is an area too.
		Assert.Equal("retail", Get(106).Landuse);
		Assert.Equal("marketplace", Get(107).Landuse);
		Assert.Equal("playground", Get(108).Landuse);
		Assert.True(Get(108).IsGrassSurface);

		// A building way never also stays a landuse patch.
		Assert.DoesNotContain(map.LandusePolygons, p => p.Id == 109);
		Assert.Contains(map.Buildings, b => b.Id == 109);

		// Multipolygon leisure/amenity areas keep their inner rings as holes.
		OsmLandusePolygon parkRelation = Get(201);
		Assert.Equal("park", parkRelation.Landuse);
		Assert.Single(parkRelation.InnerNodeIds);
		Assert.Equal(4, parkRelation.InnerNodeIds[0].Length);

		OsmLandusePolygon parkingRelation = Get(202);
		Assert.Equal("parking", parkingRelation.Landuse);
		Assert.True(parkingRelation.IsPavedSurface);

		// A pedestrian multipolygon becomes a paved ground patch with its holes.
		OsmLandusePolygon pedestrianRelation = Get(204);
		Assert.Equal("pedestrian", pedestrianRelation.Landuse);
		Assert.True(pedestrianRelation.IsPavedSurface);
		Assert.False(pedestrianRelation.IsGrassSurface);
		Assert.Single(pedestrianRelation.InnerNodeIds);

		// A park way that becomes a multipolygon building is filtered out of landuse.
		Assert.DoesNotContain(map.LandusePolygons, p => p.Id == parkBuilding);
		Assert.Contains(map.Buildings, b => b.Id == parkBuilding);
	}

	[Fact]
	public void Points_ClassifyStreetPropsAndLayers()
	{
		var doc = new OsmDoc();
		var expected = new (long NodeId, OsmPointKind Kind, OsmLayer Layer)[]
		{
			(doc.Node(0.0001, 0.0001, Tag("amenity", "bench")), OsmPointKind.Bench, OsmLayer.Amenities),
			(doc.Node(0.0001, 0.0002, Tag("amenity", "cafe")), OsmPointKind.Cafe, OsmLayer.Amenities),
			(doc.Node(0.0001, 0.0003, Tag("amenity", "bar")), OsmPointKind.Cafe, OsmLayer.Amenities),
			(doc.Node(0.0001, 0.0004, Tag("amenity", "toilets")), OsmPointKind.Toilets, OsmLayer.Amenities),
			(doc.Node(0.0001, 0.0005, Tag("amenity", "waste_basket")), OsmPointKind.WasteBin, OsmLayer.Amenities),
			(doc.Node(0.0001, 0.0006, Tag("amenity", "pharmacy")), OsmPointKind.ShopSign, OsmLayer.Amenities),
			(doc.Node(0.0001, 0.0007, Tag("shop", "books")), OsmPointKind.ShopSign, OsmLayer.Amenities),
			(doc.Node(0.0001, 0.0008, Tag("office", "company")), OsmPointKind.ShopSign, OsmLayer.Amenities),
			(doc.Node(0.0002, 0.0001, Tag("amenity", "atm")), OsmPointKind.Atm, OsmLayer.Amenities),
			(doc.Node(0.0002, 0.0002, Tag("historic", "memorial")), OsmPointKind.Memorial, OsmLayer.Amenities),
			(doc.Node(0.0002, 0.0003, Tag("historic", "monument")), OsmPointKind.Memorial, OsmLayer.Amenities),
			(doc.Node(0.0002, 0.0004, Tag("tourism", "artwork")), OsmPointKind.Artwork, OsmLayer.Amenities),
			(doc.Node(0.0002, 0.0005, Tag("leisure", "park")), OsmPointKind.ParkSign, OsmLayer.Amenities),
			(doc.Node(0.0002, 0.0006, Tag("public_transport", "stop_position")), OsmPointKind.StopPosition, OsmLayer.Amenities),
			(doc.Node(0.0002, 0.0007, Tag("public_transport", "stop_position") + Tag("railway", "tram_stop")), OsmPointKind.TramStop, OsmLayer.Amenities),
			(doc.Node(0.0002, 0.0008, Tag("barrier", "bollard")), OsmPointKind.Bollard, OsmLayer.Boundaries),
			(doc.Node(0.0003, 0.0001, Tag("barrier", "block")), OsmPointKind.Block, OsmLayer.Boundaries),
			(doc.Node(0.0003, 0.0002, Tag("barrier", "kerb")), OsmPointKind.Kerb, OsmLayer.Boundaries),
			(doc.Node(0.0003, 0.0003, Tag("tourism", "viewpoint")), OsmPointKind.AmenityMarker, OsmLayer.Amenities),
			// Arnis "Everything else" point families.
			(doc.Node(0.0004, 0.0001, Tag("amenity", "drinking_water")), OsmPointKind.DrinkingWater, OsmLayer.Amenities),
			(doc.Node(0.0004, 0.0002, Tag("amenity", "vending_machine") + Tag("vending", "drinks")), OsmPointKind.VendingMachine, OsmLayer.Amenities),
			(doc.Node(0.0004, 0.0003, Tag("amenity", "recycling") + Tag("recycling_type", "container")), OsmPointKind.RecyclingContainer, OsmLayer.Amenities),
			(doc.Node(0.0004, 0.0004, Tag("amenity", "bicycle_parking") + Tag("bicycle_parking", "stands")), OsmPointKind.BicycleParking, OsmLayer.Amenities),
			(doc.Node(0.0004, 0.0005, Tag("amenity", "fountain")), OsmPointKind.Fountain, OsmLayer.Amenities),
			(doc.Node(0.0004, 0.0006, Tag("amenity", "shelter") + Tag("shelter_type", "picnic_shelter")), OsmPointKind.Shelter, OsmLayer.Amenities),
			(doc.Node(0.0004, 0.0007, Tag("leisure", "picnic_table")), OsmPointKind.PicnicTable, OsmLayer.Amenities),
			(doc.Node(0.0004, 0.0008, Tag("man_made", "mast") + Tag("tower:type", "communication")), OsmPointKind.Mast, OsmLayer.Amenities),
			(doc.Node(0.0005, 0.0001, Tag("man_made", "chimney")), OsmPointKind.Chimney, OsmLayer.Amenities),
			(doc.Node(0.0005, 0.0002, Tag("man_made", "water_tower")), OsmPointKind.WaterTower, OsmLayer.Amenities),
			(doc.Node(0.0005, 0.0003, Tag("man_made", "silo")), OsmPointKind.Silo, OsmLayer.Amenities),
			(doc.Node(0.0005, 0.0004, Tag("man_made", "storage_tank")), OsmPointKind.StorageTank, OsmLayer.Amenities),
			(doc.Node(0.0005, 0.0005, Tag("man_made", "water_well")), OsmPointKind.WaterWell, OsmLayer.Amenities),
			(doc.Node(0.0005, 0.0006, Tag("man_made", "lighthouse")), OsmPointKind.Lighthouse, OsmLayer.Amenities),
			(doc.Node(0.0005, 0.0007, Tag("man_made", "crane")), OsmPointKind.Crane, OsmLayer.Amenities),
			(doc.Node(0.0005, 0.0008, Tag("historic", "wayside_cross")), OsmPointKind.WaysideCross, OsmLayer.Amenities),
			(doc.Node(0.0006, 0.0001, Tag("historic", "wayside_shrine")), OsmPointKind.WaysideShrine, OsmLayer.Amenities),
			(doc.Node(0.0006, 0.0002, Tag("historic", "pyramid")), OsmPointKind.Pyramid, OsmLayer.Amenities),
			(doc.Node(0.0006, 0.0003, Tag("man_made", "summit_cross")), OsmPointKind.SummitCross, OsmLayer.Amenities),
			(doc.Node(0.0006, 0.0004, Tag("emergency", "fire_hydrant")), OsmPointKind.FireHydrant, OsmLayer.Amenities),
			(doc.Node(0.0006, 0.0005, Tag("advertising", "billboard")), OsmPointKind.Billboard, OsmLayer.Amenities),
			(doc.Node(0.0006, 0.0006, Tag("advertising", "column")), OsmPointKind.AdvertisingColumn, OsmLayer.Amenities),
			(doc.Node(0.0006, 0.0007, Tag("advertising", "poster_box")), OsmPointKind.PosterBox, OsmLayer.Amenities),
			(doc.Node(0.0006, 0.0008, Tag("man_made", "flagpole")), OsmPointKind.Flagpole, OsmLayer.Amenities),
			(doc.Node(0.0007, 0.0001, Tag("tourism", "information") + Tag("information", "board")), OsmPointKind.InformationBoard, OsmLayer.Amenities),
			(doc.Node(0.0007, 0.0002, Tag("door", "yes")), OsmPointKind.Entrance, OsmLayer.IndoorMapping),
			(doc.Node(0.0007, 0.0003, Tag("entrance", "main")), OsmPointKind.Entrance, OsmLayer.IndoorMapping),
			(doc.Node(0.0007, 0.0004, Tag("power", "tower")), OsmPointKind.PowerTower, OsmLayer.PowerLines),
			(doc.Node(0.0007, 0.0005, Tag("power", "generator") + Tag("generator:source", "wind")), OsmPointKind.WindTurbine, OsmLayer.PowerLines),
			(doc.Node(0.0007, 0.0006, Tag("power", "generator") + Tag("generator:source", "solar")), OsmPointKind.SolarPanel, OsmLayer.PowerLines),
			(doc.Node(0.0007, 0.0007, Tag("highway", "street_lamp")), OsmPointKind.StreetLamp, OsmLayer.Nodes),
		};
		long plain = doc.Node(0.0003, 0.0004, "");

		OsmMap map = OsmReader.LoadXml(doc.Build(0, 0.001, 0, 0.001));

		Assert.Equal(expected.Length, map.PointFeatures.Count);
		foreach ((long nodeId, OsmPointKind kind, OsmLayer layer) in expected)
		{
			OsmPointFeature point = map.PointFeatures.Single(p => p.NodeId == nodeId);
			Assert.Equal(kind, point.Kind);
			Assert.Equal(layer, point.Layer);
		}
		Assert.DoesNotContain(map.PointFeatures, p => p.NodeId == plain);
	}

	[Fact]
	public void Region_ClipsCrossingPolygonsAndDropsOutsideSilently()
	{
		var doc = new OsmDoc();
		long crossingBuilding = doc.Square(0.0000, 0.0000, 0.0004, Tag("building", "yes"));
		long outsideBuilding = doc.Square(0.0020, 0.0020, 0.0004, Tag("building", "yes"));
		long insideBuilding = doc.Square(0.0004, 0.0004, 0.0002, Tag("building", "yes"));
		long park = doc.Square(0.0000, 0.0000, 0.0004, Tag("leisure", "park"));
		long wood = doc.Rect(0.0000, 0.0000, 0.0003, 0.0009, Tag("landuse", "forest"));
		string xml = doc.Build(0, 0.003, 0, 0.003);

		var region = new GeoBounds(0.0002, 0.0008, 0.0002, 0.0008);
		var (map, clipped) = Build(xml, region);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout full = MapLayout.Build(map, projection);

		// Clipping is not a data problem: no warnings for the skipped/clipped pieces.
		Assert.Empty(clipped.Warnings);

		Assert.Equal(2, clipped.Buildings.Count);
		Assert.Contains(clipped.Buildings, b => b.Source.Id == crossingBuilding);
		Assert.Contains(clipped.Buildings, b => b.Source.Id == insideBuilding);
		Assert.DoesNotContain(clipped.Buildings, b => b.Source.Id == outsideBuilding);

		// The crossing building keeps the quarter that lies inside the region.
		double fullBuildingArea = full.Buildings.Single(b => b.Source.Id == crossingBuilding).Footprint.SignedArea();
		double clippedBuildingArea = clipped.Buildings.Single(b => b.Source.Id == crossingBuilding).Footprint.SignedArea();
		Assert.Equal(0.25, clippedBuildingArea / fullBuildingArea, precision: 2);

		double fullParkArea = full.Landuse.Single(l => l.Source.Id == park).Footprint.SignedArea();
		double clippedParkArea = clipped.Landuse.Single(l => l.Source.Id == park).Footprint.SignedArea();
		Assert.Equal(0.25, clippedParkArea / fullParkArea, precision: 2);

		// The wood polygon's centroid lies outside the region, but the part crossing the
		// region is still exported (with scattered trees inside it).
		PlacedVegetation fullWood = full.Vegetation.Single(v => v.Source.Id == wood && v.Footprint is not null);
		PlacedVegetation clippedWood = clipped.Vegetation.Single(v => v.Source.Id == wood && v.Footprint is not null);
		Assert.Equal(VegetationType.Forest, clippedWood.Type);
		Assert.NotNull(fullWood.Footprint);
		Assert.NotNull(clippedWood.Footprint);
		Assert.InRange(
			clippedWood.Footprint!.SignedArea() / fullWood.Footprint!.SignedArea(),
			0.15,
			0.3);
		Assert.Contains(clipped.Vegetation, v => v.Source.Id == wood && v.Footprint is null && v.Type == VegetationType.Tree);
	}

	[Fact]
	public void ClipRingToBounds_CutsCrossingRingAndDropsOutsideRing()
	{
		var bounds = new GeoBounds(0.0, 0.5, 0.0, 0.5);
		var crossing = new List<(double Lat, double Lon)>
		{
			(-0.25, -0.25), (-0.25, 0.25), (0.25, 0.25), (0.25, -0.25)
		};
		List<(double Lat, double Lon)> clipped = RegionGeometry.ClipRingToBounds(crossing, bounds);
		Assert.Equal(4, clipped.Count);
		Assert.All(clipped, point =>
		{
			Assert.InRange(point.Lat, 0.0, 0.25);
			Assert.InRange(point.Lon, 0.0, 0.25);
		});

		var outside = new List<(double Lat, double Lon)>
		{
			(1.0, 1.0), (1.0, 1.5), (1.5, 1.5), (1.5, 1.0)
		};
		Assert.Empty(RegionGeometry.ClipRingToBounds(outside, bounds));
	}

	[Fact]
	public void TramRoute_ResolvesOverRailwayMember()
	{
		var doc = new OsmDoc();
		long a = doc.Node(0.0001, 0.0001, "");
		long b = doc.Node(0.0001, 0.0005, "");
		doc.Way(10, [a, b], Tag("railway", "tram"));
		doc.Relation(1, Tag("type", "route") + Tag("route", "tram") + Tag("ref", "3"), (10, ""));
		OsmMap map = OsmReader.LoadXml(doc.Build(0, 0.001, 0, 0.001));
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection);

		Assert.Empty(layout.Roads);
		Assert.Single(layout.Railways);
		PlacedRoute route = Assert.Single(layout.Routes);
		Assert.Equal("tram", route.Source.RouteType);
		Assert.Equal("3", route.Source.Ref);
		Assert.Single(route.Segments);

		using var temp = new TempDirectory();
		var options = new MapOptions { Target = MapTarget.Sven };
		MapExporter.MapExportResult result = MapExporter.Export(temp.File("tram.map"), layout, options);
		MapStats stats = (MapStats)result.Stats!;
		Assert.True(stats.Layers.Single(l => l.Layer == "routes").Brushes > 0);
	}

	[Fact]
	public void RemovedRouteRelation_IsSkipped()
	{
		var doc = new OsmDoc();
		long a = doc.Node(0.0001, 0.0001, "");
		long b = doc.Node(0.0001, 0.0005, "");
		doc.Way(10, [a, b], Tag("railway", "tram"));
		doc.Relation(1, Tag("type", "route") + Tag("removed:route", "tram"), (10, ""));
		doc.Relation(2, Tag("type", "route") + Tag("route", "tram") + Tag("ref", "7"), (10, ""));
		OsmMap map = OsmReader.LoadXml(doc.Build(0, 0.001, 0, 0.001));
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection);

		Assert.DoesNotContain(map.Routes, r => r.Id == 1);
		PlacedRoute route = Assert.Single(layout.Routes);
		Assert.Equal(2, route.Source.Id);
		Assert.Equal("7", route.Source.Ref);
	}

	[Fact]
	public void LanduseMaterials_AreExportedToMapVmfAndObj()
	{
		var doc = new OsmDoc();
		doc.Square(0.0002, 0.0002, 0.0004, Tag("leisure", "park"));
		doc.Square(0.0010, 0.0010, 0.0004, Tag("leisure", "pitch"));
		doc.Square(0.0020, 0.0020, 0.0004, Tag("amenity", "parking"));
		doc.Square(0.0030, 0.0030, 0.0004, Tag("amenity", "school"));
		OsmMap map = OsmReader.LoadXml(doc.Build(0, 0.004, 0, 0.004));
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection);
		Assert.Equal(4, layout.Landuse.Count);

		using var temp = new TempDirectory();
		var options = new MapOptions { Target = MapTarget.Sven };

		string mapPath = temp.File("areas.map");
		MapExporter.Export(mapPath, layout, options);
		string mapText = File.ReadAllText(mapPath);
		Assert.Contains(MaterialPalette.DefaultHlGrass, mapText);
		Assert.Contains(MaterialPalette.DefaultHlRoad, mapText);
		Assert.Contains(MaterialPalette.DefaultHlGround, mapText);

		string vmfPath = temp.File("areas.vmf");
		VmfExporter.Export(vmfPath, layout, options.WithTarget(MapTarget.Hl2));
		string vmfText = File.ReadAllText(vmfPath);
		Assert.Contains(MaterialPalette.DefaultVmfGrass, vmfText);
		Assert.Contains(MaterialPalette.DefaultVmfRoad, vmfText);

		string objPath = temp.File("areas.obj");
		ObjExporter.Export(objPath, layout, options);
		string objText = File.ReadAllText(objPath);
		Assert.Contains("usemtl grass_mat", objText);
		Assert.Contains("usemtl road_mat", objText);
		Assert.Contains("usemtl ground_mat", objText);
	}

	[Fact]
	public void PointProps_AreExportedToMapVmfAndObj()
	{
		var doc = new OsmDoc();
		doc.Node(0.0001, 0.0001, Tag("amenity", "bench"));
		doc.Node(0.0001, 0.0002, Tag("amenity", "cafe"));
		doc.Node(0.0001, 0.0003, Tag("historic", "memorial"));
		doc.Node(0.0001, 0.0004, Tag("tourism", "artwork"));
		doc.Node(0.0001, 0.0005, Tag("amenity", "toilets"));
		doc.Node(0.0001, 0.0006, Tag("amenity", "pharmacy"));
		doc.Node(0.0001, 0.0007, Tag("leisure", "park"));
		doc.Node(0.0001, 0.0008, Tag("public_transport", "stop_position"));
		doc.Node(0.0001, 0.0009, Tag("barrier", "bollard"));
		doc.Node(0.0002, 0.0001, Tag("barrier", "block"));
		doc.Node(0.0002, 0.0002, Tag("barrier", "kerb"));
		OsmMap map = OsmReader.LoadXml(doc.Build(0, 0.001, 0, 0.001));
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection);
		Assert.Equal(11, layout.Points.Count);

		using var temp = new TempDirectory();
		var options = new MapOptions { Target = MapTarget.Sven };

		string mapPath = temp.File("props.map");
		MapExporter.MapExportResult result = MapExporter.Export(mapPath, layout, options);
		MapStats stats = (MapStats)result.Stats!;
		// bench 4, cafe 10 (table, parasol, two chairs), memorial 2, artwork 2, toilets 2,
		// shop sign 4 (base, pole, arm, plate), park sign 3, stop position 2,
		// bollard 1, block 1, kerb 1.
		Assert.Equal(32, stats.Layers.Single(l => l.Layer == "points").Brushes);

		string vmfPath = temp.File("props.vmf");
		VmfExporter.Export(vmfPath, layout, options.WithTarget(MapTarget.Hl2));
		string vmfText = File.ReadAllText(vmfPath);
		Assert.Contains(MaterialPalette.DefaultVmfWall, vmfText);
		Assert.Contains(MaterialPalette.DefaultVmfRoof, vmfText);

		string objPath = temp.File("props.obj");
		ObjExporter.Export(objPath, layout, options);
		string objText = File.ReadAllText(objPath);
		Assert.Contains("usemtl wall_mat", objText);
		Assert.Contains("usemtl roof_mat", objText);
	}

	[Fact]
	public void PointPipeline_OrderAndMetadata_MirrorArnisFamilies()
	{
		string[] names = OsmPointPipeline.OrderedProcessors.Select(p => p.Name).ToArray();
		Assert.Equal(new[]
		{
			"highways", "railways", "barriers", "power", "doors", "historic", "tourisms",
			"leisure", "amenities", "street_furniture", "man_made", "emergency",
			"advertising", "fallback"
		}, names);

		var doc = new OsmDoc();
		long memorial = doc.Node(0.0001, 0.0001, Tag("historic", "memorial") + Tag("memorial", "statue") + Tag("height", "3.5"));
		long info = doc.Node(0.0001, 0.0002, Tag("tourism", "information") + Tag("information", "map"));
		long mast = doc.Node(0.0001, 0.0003, Tag("man_made", "mast") + Tag("tower:type", "communication"));
		long lamp = doc.Node(0.0001, 0.0004, Tag("highway", "street_lamp") + Tag("amenity", "bench"));
		long badHeight = doc.Node(0.0001, 0.0005, Tag("man_made", "chimney") + Tag("height", "abc"));
		long kerb = doc.Node(0.0001, 0.0006, Tag("barrier", "kerb") + Tag("kerb", "lowered"));

		OsmMap map = OsmReader.LoadXml(doc.Build(0, 0.001, 0, 0.001));
		OsmPointFeature M(long id) => map.PointFeatures.Single(p => p.NodeId == id);

		Assert.Equal("statue", M(memorial).Variant);
		Assert.Equal(3.5, M(memorial).HeightMeters);
		Assert.Equal("map", M(info).Variant);
		Assert.Equal("communication", M(mast).Variant);
		Assert.Null(M(mast).HeightMeters);
		Assert.Equal(OsmPointKind.StreetLamp, M(lamp).Kind);
		Assert.Null(M(badHeight).HeightMeters);
		Assert.Equal("lowered", M(kerb).Variant);
	}

	[Fact]
	public void NewPointProps_AreExportedToMapVmfAndObj()
	{
		var doc = new OsmDoc();
		var rows = new (double Lat, double Lon, string Tags)[]
		{
			(0.0001, 0.0001, Tag("amenity", "drinking_water")),
			(0.0001, 0.0002, Tag("amenity", "vending_machine") + Tag("vending", "drinks")),
			(0.0001, 0.0003, Tag("amenity", "recycling") + Tag("recycling_type", "container")),
			(0.0001, 0.0004, Tag("amenity", "bicycle_parking") + Tag("bicycle_parking", "stands")),
			(0.0001, 0.0005, Tag("amenity", "fountain")),
			(0.0001, 0.0006, Tag("amenity", "shelter")),
			(0.0002, 0.0001, Tag("leisure", "picnic_table")),
			(0.0002, 0.0002, Tag("man_made", "mast") + Tag("height", "40")),
			(0.0002, 0.0003, Tag("man_made", "chimney")),
			(0.0002, 0.0004, Tag("man_made", "water_tower")),
			(0.0002, 0.0005, Tag("man_made", "silo")),
			(0.0002, 0.0006, Tag("man_made", "storage_tank")),
			(0.0003, 0.0001, Tag("man_made", "water_well")),
			(0.0003, 0.0002, Tag("man_made", "lighthouse")),
			(0.0003, 0.0003, Tag("man_made", "crane")),
			(0.0003, 0.0004, Tag("historic", "wayside_cross")),
			(0.0003, 0.0005, Tag("historic", "wayside_shrine")),
			(0.0003, 0.0006, Tag("historic", "pyramid")),
			(0.0004, 0.0001, Tag("man_made", "summit_cross")),
			(0.0004, 0.0002, Tag("emergency", "fire_hydrant")),
			(0.0004, 0.0003, Tag("advertising", "billboard")),
			(0.0004, 0.0004, Tag("advertising", "column")),
			(0.0004, 0.0005, Tag("advertising", "poster_box")),
			(0.0004, 0.0006, Tag("man_made", "flagpole")),
			(0.0005, 0.0001, Tag("tourism", "information") + Tag("information", "board")),
			(0.0005, 0.0002, Tag("amenity", "atm")),
			(0.0005, 0.0003, Tag("highway", "street_lamp")),
			(0.0005, 0.0004, Tag("power", "tower")),
			(0.0005, 0.0005, Tag("power", "generator") + Tag("generator:source", "wind") + Tag("height", "90")),
			(0.0005, 0.0006, Tag("power", "generator") + Tag("generator:source", "solar")),
		};
		foreach ((double lat, double lon, string tags) in rows)
			doc.Node(lat, lon, tags);
		OsmMap map = OsmReader.LoadXml(doc.Build(0, 0.001, 0, 0.001));
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection);
		Assert.Equal(rows.Length, layout.Points.Count);

		using var temp = new TempDirectory();
		var options = new MapOptions { Target = MapTarget.Sven };

		string mapPath = temp.File("newprops.map");
		MapExporter.MapExportResult result = MapExporter.Export(mapPath, layout, options);
		MapStats stats = (MapStats)result.Stats!;
		Assert.True(stats.Layers.Single(l => l.Layer == "points").Brushes > rows.Length);
		string mapText = File.ReadAllText(mapPath);
		Assert.Contains(MaterialPalette.DefaultHlWall, mapText);

		string vmfPath = temp.File("newprops.vmf");
		VmfExporter.Export(vmfPath, layout, options.WithTarget(MapTarget.Hl2));
		string vmfText = File.ReadAllText(vmfPath);
		Assert.Contains(MaterialPalette.DefaultVmfWall, vmfText);
		Assert.Contains(MaterialPalette.DefaultVmfRoof, vmfText);

		string objPath = temp.File("newprops.obj");
		ObjExporter.Export(objPath, layout, options);
		string objText = File.ReadAllText(objPath);
		Assert.Contains("usemtl wall_mat", objText);
		Assert.Contains("usemtl roof_mat", objText);
	}

	private static (OsmMap Map, MapLayout Layout) Build(string xml, GeoBounds? region = null)
	{
		OsmMap map = OsmReader.LoadXml(xml);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		return (map, MapLayout.Build(map, projection, region));
	}

	private static string Tag(string key, string value) => $"<tag k=\"{key}\" v=\"{value}\"/>";

	private sealed class OsmDoc
	{
		private readonly StringBuilder _body = new();
		private long _nextNode = 1;
		private long _nextWay = 101;

		public long Rect(double lat, double lon, double latSize, double lonSize, string tags)
		{
			long wayId = _nextWay++;
			long a = _nextNode++, b = _nextNode++, c = _nextNode++, d = _nextNode++;
			AddNode(a, lat, lon);
			AddNode(b, lat, lon + lonSize);
			AddNode(c, lat + latSize, lon + lonSize);
			AddNode(d, lat + latSize, lon);
			_body.Append($"  <way id=\"{wayId}\"><nd ref=\"{a}\"/><nd ref=\"{b}\"/><nd ref=\"{c}\"/><nd ref=\"{d}\"/><nd ref=\"{a}\"/>");
			_body.Append(tags).AppendLine("</way>");
			return wayId;
		}

		public long Square(double lat, double lon, double size, string tags) => Rect(lat, lon, size, size, tags);

		public long Node(double lat, double lon, string tags)
		{
			long id = _nextNode++;
			AddNode(id, lat, lon, tags);
			return id;
		}

		public long Way(long id, long[] nodeIds, string tags)
		{
			_body.Append($"  <way id=\"{id}\">");
			foreach (long nodeId in nodeIds)
				_body.Append($"<nd ref=\"{nodeId}\"/>");
			_body.Append(tags).AppendLine("</way>");
			return id;
		}

		public void Relation(long id, string tags, params (long Ref, string Role)[] members)
		{
			_body.Append($"  <relation id=\"{id}\">");
			foreach ((long reference, string role) in members)
				_body.Append($"<member type=\"way\" ref=\"{reference}\" role=\"{role}\"/>");
			_body.Append(tags).AppendLine("</relation>");
		}

		public string Build(double minLat, double maxLat, double minLon, double maxLon)
		{
			var sb = new StringBuilder();
			sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
			sb.AppendLine("<osm version=\"0.6\" generator=\"tests\">");
			sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"  <bounds minlat=\"{minLat}\" minlon=\"{minLon}\" maxlat=\"{maxLat}\" maxlon=\"{maxLon}\"/>"));
			sb.Append(_body);
			sb.AppendLine("</osm>");
			return sb.ToString();
		}

		private void AddNode(long id, double lat, double lon, string tags = "")
		{
			string tail = tags.Length == 0 ? "/>" : $">{tags}</node>";
			_body.AppendLine(string.Create(CultureInfo.InvariantCulture, $"  <node id=\"{id}\" lat=\"{lat}\" lon=\"{lon}\"{tail}"));
		}
	}
}
