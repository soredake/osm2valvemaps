using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Osm2ValveMaps.Core.Acquisition;

/// <summary>
/// Removes the geometry a box-clipped Overpass extract cannot complete: open building rings,
/// dangling way nodes and building relations whose outer ways lost boundary-crossing vertices.
/// The result is a self-contained OSM XML file with explicit bounds.
/// </summary>
internal static class OsmExtractCleaner
{
	public static void CleanInPlace(string path, GeoSelection bounds)
	{
		string cleaned = path + ".cleaned";
		try
		{
			Clean(path, cleaned, bounds);
			File.Move(cleaned, path, overwrite: true);
		}
		finally
		{
			if (File.Exists(cleaned))
				File.Delete(cleaned);
		}
	}

	public static void Clean(string inputPath, string outputPath, GeoSelection bounds)
	{
		XmlReaderSettings readSettings = new()
		{
			DtdProcessing = DtdProcessing.Prohibit,
			XmlResolver = null,
			IgnoreWhitespace = true,
			IgnoreComments = true,
		};
		XmlWriterSettings writeSettings = new()
		{
			Indent = false,
			OmitXmlDeclaration = false,
			Encoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
		};

		using XmlReader reader = XmlReader.Create(inputPath, readSettings);
		Plan plan = BuildPlan(reader);

		using XmlReader source = XmlReader.Create(inputPath, readSettings);
		using XmlWriter writer = XmlWriter.Create(outputPath, writeSettings);
		while (source.Read())
		{
			if (source.NodeType != XmlNodeType.Element || source.Depth != 0 || source.LocalName != "osm")
				continue;
			writer.WriteStartDocument();
			writer.WriteStartElement("osm");
			CopyAttributes(source, writer);
			writer.WriteStartElement("bounds");
			writer.WriteAttributeString("minlat", bounds.MinLat.ToString("R", CultureInfo.InvariantCulture));
			writer.WriteAttributeString("minlon", bounds.MinLon.ToString("R", CultureInfo.InvariantCulture));
			writer.WriteAttributeString("maxlat", bounds.MaxLat.ToString("R", CultureInfo.InvariantCulture));
			writer.WriteAttributeString("maxlon", bounds.MaxLon.ToString("R", CultureInfo.InvariantCulture));
			writer.WriteEndElement();
			break;
		}

		bool advance = true;
		while (true)
		{
			if (advance && !source.Read())
				break;
			advance = true;
			if (source.NodeType != XmlNodeType.Element || source.Depth != 1)
				continue;

			string name = source.LocalName;
			if (name == "bounds")
			{
				source.Skip();
				advance = false;
				continue;
			}

			if (name == "node")
			{
				writer.WriteNode(source, defattr: true);
				advance = false;
				continue;
			}

			if (name == "way")
			{
				string id = source.GetAttribute("id") ?? "";
				if (!plan.WayIds.Contains(id))
				{
					source.Skip();
					advance = false;
					continue;
				}
				WriteWay(source, writer, plan.NodeIds);
				advance = false;
				continue;
			}

			if (name == "relation")
			{
				XElement relation = (XElement)XNode.ReadFrom(source);
				advance = false;
				if (plan.DroppedRelationIds.Contains(relation.Attribute("id")?.Value ?? ""))
					continue;
				if (FilterRelation(relation, plan))
					relation.WriteTo(writer);
			}
		}

		writer.WriteEndElement();
		writer.WriteEndDocument();
	}

	private static Plan BuildPlan(XmlReader reader)
	{
		HashSet<string> nodeIds = [];
		Dictionary<string, string[]> wayRefs = [];
		HashSet<string> buildingWays = [];
		HashSet<string> relationIds = [];
		Dictionary<string, List<(string Type, string Ref)>> buildingRelationOuters = [];

		while (reader.Read())
		{
			if (reader.NodeType != XmlNodeType.Element || reader.Depth != 1)
				continue;
			switch (reader.LocalName)
			{
				case "node":
					nodeIds.Add(reader.GetAttribute("id") ?? "");
					break;
				case "way":
					ReadWay(reader, wayRefs, buildingWays);
					break;
				case "relation":
					ReadRelation(reader, relationIds, buildingRelationOuters);
					break;
			}
		}

		HashSet<string> droppedRelations = [];
		HashSet<string> waysInDroppedRelations = [];
		foreach ((string relationId, List<(string Type, string Ref)> outers) in buildingRelationOuters)
		{
			bool broken = outers.Count == 0;
			foreach ((string type, string reference) in outers)
			{
				if (type != "way" || !wayRefs.TryGetValue(reference, out string[]? refs)
					|| !IsClosedNodeRing(refs, nodeIds))
				{
					broken = true;
					break;
				}
			}
			if (!broken)
				continue;
			droppedRelations.Add(relationId);
			foreach ((string _, string reference) in outers)
				waysInDroppedRelations.Add(reference);
		}

		HashSet<string> keptWayIds = [];
		foreach ((string wayId, string[] refs) in wayRefs)
		{
			string[] inside = refs.Where(nodeIds.Contains).ToArray();
			if (inside.Length < 2)
				continue;
			if (waysInDroppedRelations.Contains(wayId))
				continue;
			if (buildingWays.Contains(wayId) && !IsClosedRing(inside))
				continue;
			keptWayIds.Add(wayId);
		}

		HashSet<string> keptRelationIds = new(relationIds);
		keptRelationIds.ExceptWith(droppedRelations);
		return new Plan(nodeIds, keptWayIds, keptRelationIds, droppedRelations);
	}

	private static void ReadWay(XmlReader reader, Dictionary<string, string[]> wayRefs, HashSet<string> buildingWays)
	{
		string id = reader.GetAttribute("id") ?? "";
		List<string> refs = [];
		bool building = false;
		if (reader.IsEmptyElement)
		{
			wayRefs[id] = [];
			return;
		}
		int wayDepth = reader.Depth;
		while (reader.Read())
		{
			if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == wayDepth)
				break;
			if (reader.NodeType != XmlNodeType.Element || reader.Depth != wayDepth + 1)
				continue;
			if (reader.LocalName == "nd")
				refs.Add(reader.GetAttribute("ref") ?? "");
			else if (reader.LocalName == "tag")
			{
				string key = reader.GetAttribute("k") ?? "";
				if (key is "building" or "building:part")
					building = true;
			}
		}
		wayRefs[id] = refs.ToArray();
		if (building)
			buildingWays.Add(id);
	}

	private static void ReadRelation(XmlReader reader, HashSet<string> relationIds,
		Dictionary<string, List<(string Type, string Ref)>> buildingRelationOuters)
	{
		string id = reader.GetAttribute("id") ?? "";
		relationIds.Add(id);
		if (reader.IsEmptyElement)
			return;
		List<(string Type, string Ref, string Role)> members = [];
		bool multipolygon = false;
		bool building = false;
		int relationDepth = reader.Depth;
		while (reader.Read())
		{
			if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == relationDepth)
				break;
			if (reader.NodeType != XmlNodeType.Element || reader.Depth != relationDepth + 1)
				continue;
			if (reader.LocalName == "member")
				members.Add((reader.GetAttribute("type") ?? "", reader.GetAttribute("ref") ?? "", reader.GetAttribute("role") ?? ""));
			else if (reader.LocalName == "tag")
			{
				string key = reader.GetAttribute("k") ?? "";
				string value = reader.GetAttribute("v") ?? "";
				if (key == "type" && value == "multipolygon")
					multipolygon = true;
				if (key is "building" or "building:part")
					building = true;
			}
		}
		if (multipolygon && building)
			buildingRelationOuters[id] = members.Where(m => m.Role == "outer").Select(m => (m.Type, m.Ref)).ToList();
	}

	private static bool IsClosedNodeRing(string[] refs, HashSet<string> nodeIds)
	{
		if (refs.Length < 4 || refs[0] != refs[^1])
			return false;
		foreach (string reference in refs)
			if (!nodeIds.Contains(reference))
				return false;
		return refs.Distinct().Count() >= 3;
	}

	private static bool IsClosedRing(string[] refs) =>
		refs.Length >= 4 && refs[0] == refs[^1] && refs.Distinct().Count() >= 3;

	private static void WriteWay(XmlReader source, XmlWriter writer, HashSet<string> nodeIds)
	{
		writer.WriteStartElement("way");
		CopyAttributes(source, writer);
		if (source.IsEmptyElement)
		{
			writer.WriteEndElement();
			return;
		}
		int wayDepth = source.Depth;
		bool advance = true;
		while (true)
		{
			if (advance && !source.Read())
				break;
			advance = true;
			if (source.NodeType == XmlNodeType.EndElement && source.Depth == wayDepth)
				break;
			if (source.NodeType != XmlNodeType.Element || source.Depth != wayDepth + 1)
				continue;
			if (source.LocalName == "nd")
			{
				if (nodeIds.Contains(source.GetAttribute("ref") ?? ""))
				{
					writer.WriteStartElement("nd");
					CopyAttributes(source, writer);
					writer.WriteEndElement();
				}
				continue;
			}
			writer.WriteNode(source, defattr: true);
			advance = false;
		}
		writer.WriteEndElement();
	}

	private static bool FilterRelation(XElement relation, Plan plan)
	{
		List<XElement> members = relation.Elements("member").ToList();
		List<XElement> kept = [];
		foreach (XElement member in members)
		{
			string type = member.Attribute("type")?.Value ?? "";
			string reference = member.Attribute("ref")?.Value ?? "";
			bool exists = type switch
			{
				"node" => plan.NodeIds.Contains(reference),
				"way" => plan.WayIds.Contains(reference),
				"relation" => plan.RelationIds.Contains(reference),
				_ => true,
			};
			if (exists)
				kept.Add(member);
		}
		if (members.Count > 0 && kept.Count == 0)
			return false;
		foreach (XElement member in members)
			member.Remove();
		for (int i = kept.Count - 1; i >= 0; i--)
			relation.AddFirst(kept[i]);
		return true;
	}

	private static void CopyAttributes(XmlReader reader, XmlWriter writer)
	{
		if (!reader.HasAttributes)
			return;
		while (reader.MoveToNextAttribute())
			writer.WriteAttributeString(reader.Prefix, reader.LocalName, reader.NamespaceURI, reader.Value);
		reader.MoveToElement();
	}

	private sealed record Plan(
		HashSet<string> NodeIds,
		HashSet<string> WayIds,
		HashSet<string> RelationIds,
		HashSet<string> DroppedRelationIds);
}
