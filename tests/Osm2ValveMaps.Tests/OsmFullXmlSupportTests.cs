using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class OsmFullXmlSupportTests
{
	private const string Bounds = """<bounds minlat="0" maxlat="0.001" minlon="0" maxlon="0.001"/>""";

	private const string SquareNodes = """
		<node id="1" lat="0.0001" lon="0.0001"/>
		<node id="2" lat="0.0001" lon="0.0009"/>
		<node id="3" lat="0.0009" lon="0.0009"/>
		<node id="4" lat="0.0009" lon="0.0001"/>
		""";

	private const string InnerSquareNodes = """
		<node id="5" lat="0.0003" lon="0.0003"/>
		<node id="6" lat="0.0003" lon="0.0007"/>
		<node id="7" lat="0.0007" lon="0.0007"/>
		<node id="8" lat="0.0007" lon="0.0003"/>
		""";

	private static string Osm(string body, string attributes = "version=\"0.6\"")
	{
		return $"""<?xml version="1.0" encoding="UTF-8"?><osm {attributes}>{body}</osm>""";
	}

	private static string ClosedWay(long id, int a, int b, int c, int d, string tags = "")
	{
		return $"""<way id="{id}"><nd ref="{a}"/><nd ref="{b}"/><nd ref="{c}"/><nd ref="{d}"/><nd ref="{a}"/>{tags}</way>""";
	}

	[Fact]
	public void LoadXml_RetainsAllElementsTagsAttributesAndMetadata()
	{
		string xml = Osm(Bounds + """
			<node id="1" lat="0.0001" lon="0.0001" version="7" timestamp="2024-05-01T10:20:30Z" changeset="123456" user="mapper" uid="42" visible="true">
				<tag k="amenity" v="bench"/>
				<tag k="custom:any" v="value with spaces"/>
			</node>
			<node id="2" lat="0.0002" lon="0.0002"/>
			<way id="10" version="3" timestamp="2024-05-02T11:00:00Z" changeset="123457" user="wayuser" uid="43" visible="true">
				<nd ref="1"/>
				<nd ref="2"/>
				<tag k="highway" v="path"/>
				<tag k="surface" v="gravel"/>
			</way>
			<relation id="20" version="2" timestamp="2024-05-03T12:00:00Z" changeset="123458" user="reluser" uid="44" visible="true">
				<member type="node" ref="1" role="stop"/>
				<member type="way" ref="10" role="outer"/>
				<member type="relation" ref="999" role="child"/>
				<tag k="type" v="custom_type"/>
				<tag k="note" v="any relation tag"/>
			</relation>
			""", "version=\"0.6\" generator=\"JOSM 19000\" upload=\"false\" custom=\"root-attr\"");

		OsmMap map = OsmReader.LoadXml(xml);

		Assert.Equal("0.6", map.Attributes["version"]);
		Assert.Equal("JOSM 19000", map.Attributes["generator"]);
		Assert.Equal("false", map.Attributes["upload"]);
		Assert.Equal("root-attr", map.Attributes["custom"]);

		OsmNode node = map.Nodes[1];
		Assert.Equal("bench", node.Tags["amenity"]);
		Assert.Equal("value with spaces", node.Tags["custom:any"]);
		Assert.Equal(7, node.Metadata.Version);
		Assert.Equal(new DateTimeOffset(2024, 5, 1, 10, 20, 30, TimeSpan.Zero), node.Metadata.Timestamp);
		Assert.Equal(123456, node.Metadata.Changeset);
		Assert.Equal("mapper", node.Metadata.User);
		Assert.Equal(42, node.Metadata.Uid);
		Assert.True(node.Metadata.Visible);
		Assert.Equal("7", node.Attributes["version"]);
		Assert.Equal("mapper", node.Attributes["user"]);
		Assert.Equal("0.0001", node.Attributes["lat"]);

		OsmWay way = Assert.Single(map.Ways);
		Assert.Equal(10, way.Id);
		Assert.Equal(new long[] { 1, 2 }, way.NodeIds);
		Assert.False(way.IsClosed);
		Assert.Equal("path", way.Tags["highway"]);
		Assert.Equal("gravel", way.Tags["surface"]);
		Assert.Equal(3, way.Metadata.Version);
		Assert.Equal("wayuser", way.Metadata.User);
		Assert.Equal("10", way.Attributes["id"]);

		OsmRelation relation = Assert.Single(map.Relations);
		Assert.Equal(20, relation.Id);
		Assert.Equal("custom_type", relation.Type);
		Assert.Equal("any relation tag", relation.Tags["note"]);
		Assert.Equal(3, relation.Members.Count);
		Assert.Equal(OsmElementType.Node, relation.Members[0].Type);
		Assert.Equal(1, relation.Members[0].Ref);
		Assert.Equal("stop", relation.Members[0].Role);
		Assert.Equal(OsmElementType.Way, relation.Members[1].Type);
		Assert.Equal(10, relation.Members[1].Ref);
		Assert.Equal(OsmElementType.Relation, relation.Members[2].Type);
		Assert.Equal(999, relation.Members[2].Ref);
		Assert.Equal("relation", relation.Members[2].TypeName);
		Assert.Equal(2, relation.Metadata.Version);
		Assert.Equal("reluser", relation.Metadata.User);
		Assert.Equal("20", relation.Attributes["id"]);
		Assert.Equal("reluser", relation.Attributes["user"]);
	}

	[Fact]
	public void LoadXml_HistoryFileSelectsHighestVersionAndSkipsDeleted()
	{
		string xml = Osm(Bounds + """
			<node id="1" version="1" lat="0.0001" lon="0.0001"/>
			<node id="1" version="2" lat="0.0005" lon="0.0005"/>
			<node id="1" version="3" visible="false" lat="0.0005" lon="0.0005"/>
			<node id="2" version="1" lat="0.0001" lon="0.0001"/>
			<node id="2" version="2" lat="0.0004" lon="0.0004" user="latest"/>
			<way id="10" version="1"><nd ref="2"/><tag k="highway" v="path"/></way>
			<way id="10" version="2"><nd ref="1"/><nd ref="2"/><tag k="highway" v="track"/></way>
			<relation id="20" version="1"><member type="node" ref="1" role=""/><tag k="type" v="old"/></relation>
			<relation id="20" version="2"><member type="node" ref="2" role=""/><tag k="type" v="new"/></relation>
			""");

		OsmMap map = OsmReader.LoadXml(xml);

		OsmNode node = Assert.Single(map.Nodes).Value;
		Assert.Equal(2, node.Id);
		Assert.Equal(0.0004, node.Lat);
		Assert.Equal("latest", node.Metadata.User);
		Assert.Equal(2, node.Metadata.Version);
		OsmWay way = Assert.Single(map.Ways);
		Assert.Equal("track", way.Tags["highway"]);
		Assert.Equal(2, way.Metadata.Version);
		OsmRelation relation = Assert.Single(map.Relations);
		Assert.Equal("new", relation.Type);
		Assert.Equal(2, relation.Metadata.Version);
		Assert.Contains(map.Warnings, w => w.Contains("Skipped 1 deleted <node>"));
		Assert.Contains(map.Warnings, w => w.Contains("latest version"));
	}

	[Fact]
	public void LoadXml_OsmChange_AppliesCreateModifyDeleteWrappers()
	{
		string xml = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osmChange version="0.6" generator="editor">
				<create>
					<node id="1" version="1" lat="0.0001" lon="0.0001"/>
					<node id="2" version="1" lat="0.0002" lon="0.0002"/>
					<way id="10" version="1"><nd ref="1"/><nd ref="2"/><tag k="highway" v="path"/></way>
				</create>
				<modify>
					<node id="2" version="2" lat="0.0003" lon="0.0003"/>
				</modify>
				<delete>
					<node id="1" version="2"/>
				</delete>
			</osmChange>
			""";

		OsmMap map = OsmReader.LoadXml(xml);

		// Node 1 was deleted, so only node 2 remains; the way keeps referencing it.
		Assert.Single(map.Nodes);
		Assert.True(map.Nodes.ContainsKey(2));
		Assert.Equal(0.0003, map.Nodes[2].Lat);
		Assert.Equal(2, map.Nodes[2].Metadata.Version);
		Assert.Single(map.Ways);
		Assert.Contains(map.Warnings, w => w.Contains("Skipped 1 deleted <node>"));
	}

	[Fact]
	public void LoadXml_MultipolygonVegetation_AssemblesHoles()
	{
		string xml = Osm(Bounds + SquareNodes + InnerSquareNodes
			+ ClosedWay(10, 1, 2, 3, 4)
			+ ClosedWay(11, 5, 6, 7, 8)
			+ """
			  <relation id="20">
			    <member type="way" ref="10" role="outer"/>
			    <member type="way" ref="11" role="inner"/>
			    <tag k="type" v="multipolygon"/>
			    <tag k="natural" v="wood"/>
			    <tag k="name" v="Wood with clearing"/>
			  </relation>
			  """);

		OsmMap map = OsmReader.LoadXml(xml);

		OsmVegetation vegetation = Assert.Single(map.Vegetation);
		Assert.Equal(VegetationType.Wood, vegetation.Type);
		Assert.Equal("natural=wood", vegetation.SourceTag);
		long[] hole = Assert.Single(vegetation.InnerNodeIds);
		Assert.Equal(new long[] { 5, 6, 7, 8 }, hole);
		Assert.DoesNotContain(map.RelationWarnings, w => w.Contains("holes are not cut out"));
		OsmRelation relation = Assert.Single(map.Relations);
		Assert.Equal("Wood with clearing", relation.Tags["name"]);
	}

	[Fact]
	public void LoadXml_MultipolygonLanduse_AssemblesHoles()
	{
		string xml = Osm(Bounds + SquareNodes + InnerSquareNodes
			+ ClosedWay(10, 1, 2, 3, 4)
			+ ClosedWay(11, 5, 6, 7, 8)
			+ """
			  <relation id="20">
			    <member type="way" ref="10" role="outer"/>
			    <member type="way" ref="11" role="inner"/>
			    <tag k="type" v="multipolygon"/>
			    <tag k="landuse" v="residential"/>
			  </relation>
			  """);

		OsmMap map = OsmReader.LoadXml(xml);

		OsmLandusePolygon landuse = Assert.Single(map.LandusePolygons);
		Assert.Equal("residential", landuse.Landuse);
		long[] hole = Assert.Single(landuse.InnerNodeIds);
		Assert.Equal(new long[] { 5, 6, 7, 8 }, hole);
	}

	[Fact]
	public void LoadXml_NestedRouteRelations_CollectMemberWays()
	{
		string xml = Osm(Bounds + SquareNodes + """
			<way id="10"><nd ref="1"/><nd ref="2"/><tag k="highway" v="path"/></way>
			<way id="11"><nd ref="2"/><nd ref="3"/><tag k="highway" v="path"/></way>
			<relation id="20">
				<member type="way" ref="10" role=""/>
				<tag k="type" v="route"/>
				<tag k="route" v="hiking"/>
			</relation>
			<relation id="30">
				<member type="relation" ref="20" role=""/>
				<member type="way" ref="11" role="forward"/>
				<member type="way" ref="11" role="platform"/>
				<tag k="type" v="route"/>
				<tag k="route" v="bus"/>
				<tag k="name" v="Outer route"/>
			</relation>
			""");

		OsmMap map = OsmReader.LoadXml(xml);

		OsmRoute route = Assert.Single(map.Routes, r => r.Id == 30);
		Assert.Equal("bus", route.RouteType);
		Assert.Equal("Outer route", route.Name);
		Assert.Equal(new long[] { 10, 11 }, route.MemberWayIds);
		Assert.Equal(2, map.Relations.Count);
	}

	[Fact]
	public void LoadXml_NestedBoundaryRelations_ExpandMemberWays()
	{
		string xml = Osm(Bounds + SquareNodes + """
			<way id="10"><nd ref="1"/><nd ref="2"/></way>
			<way id="11"><nd ref="2"/><nd ref="3"/></way>
			<relation id="20">
				<member type="way" ref="10" role="outer"/>
				<tag k="type" v="boundary"/>
				<tag k="boundary" v="administrative"/>
			</relation>
			<relation id="30">
				<member type="relation" ref="20" role="outer"/>
				<member type="way" ref="11" role="outer"/>
				<tag k="type" v="boundary"/>
				<tag k="boundary" v="administrative"/>
				<tag k="admin_level" v="8"/>
				<tag k="name" v="District"/>
			</relation>
			""");

		OsmMap map = OsmReader.LoadXml(xml);

		// Direct boundary relations (20, then expanded 30) both produce boundary entries.
		Assert.Contains(map.Boundaries, b => b.Name == "District" && b.AdminLevel == 8);
		Assert.Contains(map.Boundaries, b => b.Name == "District" && b.NodeIds.SequenceEqual(new long[] { 1, 2 }));
		Assert.Contains(map.Boundaries, b => b.Name == "District" && b.NodeIds.SequenceEqual(new long[] { 2, 3 }));
	}

	[Fact]
	public void LoadXml_UnknownRelationMemberType_WarnsAndKeepsRest()
	{
		string xml = Osm(Bounds + SquareNodes + """
			<relation id="20">
				<member type="area" ref="5" role="x"/>
				<member type="node" ref="1" role="stop"/>
				<tag k="type" v="unknown"/>
			</relation>
			""");

		OsmMap map = OsmReader.LoadXml(xml);

		OsmRelation relation = Assert.Single(map.Relations);
		OsmRelationMember member = Assert.Single(relation.Members);
		Assert.Equal(OsmElementType.Node, member.Type);
		Assert.Contains(map.Warnings, w => w.Contains("unknown type 'area'"));
	}

	[Fact]
	public void LoadXml_WayWithMissingNodeReference_Warns()
	{
		string xml = Osm(Bounds + """
			<node id="1" lat="0.0001" lon="0.0001"/>
			<way id="10"><nd ref="1"/><nd ref="99"/><tag k="highway" v="residential"/></way>
			""");

		OsmMap map = OsmReader.LoadXml(xml);

		Assert.Single(map.Ways);
		Assert.Contains(map.Warnings, w => w.Contains("missing"));
	}

	[Fact]
	public void LoadXml_MalformedNd_IsReportedNotTreatedAsNodeZero()
	{
		string xml = Osm(Bounds + """
			<node id="1" lat="0.0001" lon="0.0001"/>
			<way id="10"><nd ref="1"/><nd ref="abc"/><tag k="highway" v="residential"/></way>
			""");

		OsmMap map = OsmReader.LoadXml(xml);

		OsmWay way = Assert.Single(map.Ways);
		Assert.Equal(new long[] { 1 }, way.NodeIds);
		Assert.Contains(map.Warnings, w => w.Contains("malformed node reference"));
	}
}
