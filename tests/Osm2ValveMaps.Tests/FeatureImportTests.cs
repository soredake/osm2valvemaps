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
			(doc.Node(0.0002, 0.0001, Tag("amenity", "atm")), OsmPointKind.AmenityMarker, OsmLayer.Amenities),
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
		// bench 4, cafe 3, memorial 2, artwork 2, toilets 2, shop sign 2, park sign 3,
		// stop position 2, bollard 1, block 1, kerb 1.
		Assert.Equal(23, stats.Layers.Single(l => l.Layer == "points").Brushes);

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
