using System.Globalization;

namespace Osm2ValveMaps.Core;

/// <summary>
/// Decodes OSM PBF blocks (OSMHeader, OSMData) into the neutral <see cref="OsmReader.ParsedOsm"/>
/// container. Framing and compression live in <see cref="PbfBlockReader"/>; protobuf primitives in
/// <see cref="ProtoReader"/>.
/// </summary>
/// <remarks>
/// Wire format reference: https://wiki.openstreetmap.org/wiki/PBF_Format and the .proto files at
/// https://github.com/openstreetmap/OSM-binary/tree/master/osmpbf (fileformat.proto, osmformat.proto).
/// Unknown fields are skipped by wire type, so later spec revisions stay readable.
/// </remarks>
internal static class OsmPbfDecoder
{
	private const double NanodegreesPerDegree = 1_000_000_000.0;

	private static readonly HashSet<string> SupportedRequiredFeatures = new(StringComparer.Ordinal)
	{
		"OsmSchema-V0.6",
		"DenseNodes"
	};

	private static readonly HashSet<string> RefusedRequiredFeatures = new(StringComparer.Ordinal)
	{
		"HistoricalInformation"
	};

	/// <summary>Decodes an entire .osm.pbf stream.</summary>
	public static OsmMap Load(Stream stream)
	{
		ArgumentNullException.ThrowIfNull(stream);

		var parsed = new OsmReader.ParsedOsm();
		var pendingWays = new List<PendingWay>();
		var pendingRelations = new List<PendingRelation>();
		bool headerSeen = false;
		bool dataSeen = false;

		while (PbfBlockReader.TryReadNextBlock(stream, out string blockType, out byte[] payload))
		{
			switch (blockType)
			{
				case "OSMHeader":
					ReadHeaderBlock(payload, parsed);
					headerSeen = true;
					break;
				case "OSMData":
					if (!headerSeen)
						throw new OsmFormatException("PBF data block appears before the OSMHeader block.");
					dataSeen = true;
					ReadDataBlock(payload, parsed, pendingWays, pendingRelations);
					break;
				default:
					// Unknown block types are reserved for future use; skip them.
					break;
			}
		}

		if (!headerSeen)
			throw new OsmFormatException("The .osm.pbf stream has no OSMHeader block.");
		if (!dataSeen)
			throw new OsmFormatException("The .osm.pbf stream has no OSMData block.");

		// Ways and relations are interpreted only after every node is known, matching the XML path.
		foreach (PendingWay way in pendingWays)
		{
			OsmReader.AddWay(
				way.Id,
				way.Tags,
				way.NodeIds,
				parsed.Ways,
				parsed.WaysById,
				parsed.Warnings,
				parsed.Roads,
				parsed.WayVegetation,
				parsed.Layers,
				way.Metadata,
				way.Attributes);
		}

		foreach (PendingRelation relation in pendingRelations)
			OsmReader.AddRelation(new OsmRelation(relation.Id, OsmReader.ToTagDictionary(relation.Tags), relation.Members)
			{
				Metadata = relation.Metadata,
				Attributes = relation.Attributes
			}, parsed);

		return OsmReader.Finish(parsed);
	}

	private static void ReadHeaderBlock(byte[] payload, OsmReader.ParsedOsm parsed)
	{
		var reader = new ProtoReader(payload);
		while (reader.TryReadTag(out int field, out WireType wireType))
		{
			switch (field)
			{
				// required_features is a repeated string in the real PBF spec.
				case 4 when wireType == WireType.LengthDelimited:
					CheckRequiredFeature(reader.ReadString());
					break;
				case 1 when wireType == WireType.LengthDelimited:
					parsed.ExplicitBounds = ReadHeaderBBox(reader.ReadBytes()) ?? parsed.ExplicitBounds;
					break;
				default:
					reader.Skip(wireType);
					break;
			}
		}

		parsed.Version = "0.6";
	}

	/// <summary>
	/// HeaderBBox is stored in nanodegrees as sint64 (left, right, top, bottom), independent of the
	/// block granularity used for node coordinates.
	/// </summary>
	private static GeoBounds? ReadHeaderBBox(ReadOnlySpan<byte> payload)
	{
		long left = 0, right = 0, top = 0, bottom = 0;
		bool seen = false;

		var reader = new ProtoReader(payload);
		while (reader.TryReadTag(out int field, out WireType wireType))
		{
			if (wireType != WireType.Varint)
			{
				reader.Skip(wireType);
				continue;
			}

			switch (field)
			{
				case 1:
					left = reader.ReadSInt64();
					seen = true;
					break;
				case 2:
					right = reader.ReadSInt64();
					break;
				case 3:
					top = reader.ReadSInt64();
					break;
				case 4:
					bottom = reader.ReadSInt64();
					break;
				default:
					reader.Skip(wireType);
					break;
			}
		}

		if (!seen)
			return null;

		var bounds = new GeoBounds(
			bottom / NanodegreesPerDegree,
			top / NanodegreesPerDegree,
			left / NanodegreesPerDegree,
			right / NanodegreesPerDegree);

		return bounds.IsValid ? bounds : null;
	}

	private static void CheckRequiredFeature(string feature)
	{
		if (RefusedRequiredFeatures.Contains(feature))
			throw new OsmFormatException(
				$"This .osm.pbf is a history file (required feature '{feature}'). Export a current-data extract instead.");

		if (!SupportedRequiredFeatures.Contains(feature))
			throw new OsmFormatException(
				$"Unsupported required PBF feature '{feature}'. This file needs a reader that understands it.");
	}

	private static void ReadDataBlock(
		byte[] payload,
		OsmReader.ParsedOsm parsed,
		List<PendingWay> pendingWays,
		List<PendingRelation> pendingRelations)
	{
		// Field order in the wire format follows field number: stringtable (1), primitivegroup (2),
		// then granularity (17) and offsets (19/20). Groups therefore need the settings from a
		// separate pass, or coordinates would decode with the defaults.
		BlockSettings settings = ReadBlockSettings(payload);

		var reader = new ProtoReader(payload);
		while (reader.TryReadTag(out int field, out WireType wireType))
		{
			switch (field)
			{
				case 1 when wireType == WireType.LengthDelimited:
					DecodeStringTable(reader.ReadBytes(), parsed);
					break;
				case 2 when wireType == WireType.LengthDelimited:
					DecodePrimitiveGroup(reader.ReadBytes(), parsed, settings, pendingWays, pendingRelations);
					break;
				default:
					reader.Skip(wireType);
					break;
			}
		}
	}

	private static BlockSettings ReadBlockSettings(byte[] payload)
	{
		BlockSettings settings = BlockSettings.Default;
		var reader = new ProtoReader(payload);
		while (reader.TryReadTag(out int field, out WireType wireType))
		{
			switch (field)
			{
				case 17 when wireType == WireType.Varint:
					settings = settings with { Granularity = reader.ReadVarint32() };
					break;
				case 19 when wireType == WireType.Varint:
					settings = settings with { LatOffset = reader.ReadVarint64() };
					break;
				case 20 when wireType == WireType.Varint:
					settings = settings with { LonOffset = reader.ReadVarint64() };
					break;
				default:
					reader.Skip(wireType);
					break;
			}
		}

		if (settings.Granularity <= 0)
			settings = settings with { Granularity = 100 };
		return settings;
	}

	private static void DecodeStringTable(ReadOnlySpan<byte> payload, OsmReader.ParsedOsm parsed)
	{
		// The wire table already carries the reserved empty entry at index 0; do not prepend one,
		// or every key/value index would shift by one.
		var reader = new ProtoReader(payload);
		parsed.StringTable.Clear();

		while (reader.TryReadTag(out int field, out WireType wireType))
		{
			if (field == 1 && wireType == WireType.LengthDelimited)
				parsed.StringTable.Add(reader.ReadString());
			else
				reader.Skip(wireType);
		}
	}

	private static void DecodePrimitiveGroup(
		ReadOnlySpan<byte> payload,
		OsmReader.ParsedOsm parsed,
		BlockSettings settings,
		List<PendingWay> pendingWays,
		List<PendingRelation> pendingRelations)
	{
		var reader = new ProtoReader(payload);
		while (reader.TryReadTag(out int field, out WireType wireType))
		{
			switch (field)
			{
				case 1 when wireType == WireType.LengthDelimited:
					DecodeNode(reader.ReadBytes(), parsed, settings);
					break;
				case 2 when wireType == WireType.LengthDelimited:
					DecodeDenseNodes(reader.ReadBytes(), parsed, settings);
					break;
				case 3 when wireType == WireType.LengthDelimited:
					pendingWays.Add(DecodeWay(reader.ReadBytes(), parsed));
					break;
				case 4 when wireType == WireType.LengthDelimited:
					pendingRelations.Add(DecodeRelation(reader.ReadBytes(), parsed));
					break;
				default:
					reader.Skip(wireType);
					break;
			}
		}
	}

	private static void DecodeNode(ReadOnlySpan<byte> payload, OsmReader.ParsedOsm parsed, BlockSettings settings)
	{
		long id = 0;
		long rawLat = 0;
		long rawLon = 0;
		var keys = new List<uint>();
		var vals = new List<uint>();
		OsmElementMetadata metadata = OsmElementMetadata.Empty;

		var reader = new ProtoReader(payload);
		while (reader.TryReadTag(out int field, out WireType wireType))
		{
			switch (field)
			{
				case 1 when wireType == WireType.Varint:
					id = reader.ReadSInt64();
					break;
				case 2 when wireType == WireType.LengthDelimited:
					ReadPackedUInt32(reader.ReadBytes(), keys);
					break;
				case 3 when wireType == WireType.LengthDelimited:
					ReadPackedUInt32(reader.ReadBytes(), vals);
					break;
				case 4 when wireType == WireType.LengthDelimited:
					metadata = ReadInfo(reader.ReadBytes(), parsed);
					break;
				case 8 when wireType == WireType.Varint:
					rawLat = reader.ReadSInt64();
					break;
				case 9 when wireType == WireType.Varint:
					rawLon = reader.ReadSInt64();
					break;
				default:
					reader.Skip(wireType);
					break;
			}
		}

		AddNode(parsed, id, rawLat, rawLon, settings, ResolveTags(parsed, keys, vals), metadata);
	}

	private static void DecodeDenseNodes(ReadOnlySpan<byte> payload, OsmReader.ParsedOsm parsed, BlockSettings settings)
	{
		var ids = new List<long>();
		var lats = new List<long>();
		var lons = new List<long>();
		var keysVals = new List<int>();
		DenseInfoColumns denseInfo = DenseInfoColumns.Empty;

		var reader = new ProtoReader(payload);
		while (reader.TryReadTag(out int field, out WireType wireType))
		{
			switch (field)
			{
				case 1 when wireType == WireType.LengthDelimited:
					ReadPackedSInt64(reader.ReadBytes(), ids);
					break;
				case 5 when wireType == WireType.LengthDelimited:
					denseInfo = ReadDenseInfo(reader.ReadBytes());
					break;
				case 8 when wireType == WireType.LengthDelimited:
					ReadPackedSInt64(reader.ReadBytes(), lats);
					break;
				case 9 when wireType == WireType.LengthDelimited:
					ReadPackedSInt64(reader.ReadBytes(), lons);
					break;
				case 10 when wireType == WireType.LengthDelimited:
					ReadPackedInt32(reader.ReadBytes(), keysVals);
					break;
				default:
					reader.Skip(wireType);
					break;
			}
		}

		// Dense columns are delta coded: every entry is an offset from the previous one.
		long idAcc = 0, latAcc = 0, lonAcc = 0;
		int kvIndex = 0;

		for (int i = 0; i < ids.Count; i++)
		{
			idAcc += ids[i];
			latAcc += i < lats.Count ? lats[i] : 0;
			lonAcc += i < lons.Count ? lons[i] : 0;

			var keys = new List<uint>();
			var vals = new List<uint>();
			if (keysVals.Count > 0)
			{
				while (kvIndex < keysVals.Count)
				{
					int keyIndex = keysVals[kvIndex++];
					if (keyIndex == 0)
						break;
					if (kvIndex >= keysVals.Count)
						break;
					int valueIndex = keysVals[kvIndex++];
					keys.Add((uint)keyIndex);
					vals.Add((uint)valueIndex);
				}
			}

			AddNode(parsed, idAcc, latAcc, lonAcc, settings, ResolveTags(parsed, keys, vals), denseInfo.Build(parsed, i));
		}
	}

	private static PendingWay DecodeWay(ReadOnlySpan<byte> payload, OsmReader.ParsedOsm parsed)
	{
		long id = 0;
		var refs = new List<long>();
		var keys = new List<uint>();
		var vals = new List<uint>();
		OsmElementMetadata metadata = OsmElementMetadata.Empty;

		var reader = new ProtoReader(payload);
		while (reader.TryReadTag(out int field, out WireType wireType))
		{
			switch (field)
			{
				case 1 when wireType == WireType.Varint:
					id = reader.ReadVarint64(); // int64, not zigzag
					break;
				case 2 when wireType == WireType.LengthDelimited:
					ReadPackedUInt32(reader.ReadBytes(), keys);
					break;
				case 3 when wireType == WireType.LengthDelimited:
					ReadPackedUInt32(reader.ReadBytes(), vals);
					break;
				case 4 when wireType == WireType.LengthDelimited:
					metadata = ReadInfo(reader.ReadBytes(), parsed);
					break;
				case 8 when wireType == WireType.LengthDelimited:
					ReadPackedSInt64(reader.ReadBytes(), refs);
					break;
				default:
					reader.Skip(wireType);
					break;
			}
		}

		// refs are delta coded; expand to absolute node ids.
		var nodeIds = new long[refs.Count];
		long acc = 0;
		for (int i = 0; i < refs.Count; i++)
		{
			acc += refs[i];
			nodeIds[i] = acc;
		}

		return new PendingWay(id, nodeIds, ResolveTags(parsed, keys, vals), metadata, OsmElementEmpty.Attributes);
	}

	private static PendingRelation DecodeRelation(ReadOnlySpan<byte> payload, OsmReader.ParsedOsm parsed)
	{
		long id = 0;
		var keys = new List<uint>();
		var vals = new List<uint>();
		var roles = new List<int>();
		var memIds = new List<long>();
		var types = new List<int>();
		OsmElementMetadata metadata = OsmElementMetadata.Empty;

		var reader = new ProtoReader(payload);
		while (reader.TryReadTag(out int field, out WireType wireType))
		{
			switch (field)
			{
				case 1 when wireType == WireType.Varint:
					id = reader.ReadVarint64();
					break;
				case 2 when wireType == WireType.LengthDelimited:
					ReadPackedUInt32(reader.ReadBytes(), keys);
					break;
				case 3 when wireType == WireType.LengthDelimited:
					ReadPackedUInt32(reader.ReadBytes(), vals);
					break;
				case 4 when wireType == WireType.LengthDelimited:
					metadata = ReadInfo(reader.ReadBytes(), parsed);
					break;
				case 8 when wireType == WireType.LengthDelimited:
					ReadPackedInt32(reader.ReadBytes(), roles);
					break;
				case 9 when wireType == WireType.LengthDelimited:
					ReadPackedSInt64(reader.ReadBytes(), memIds);
					break;
				case 10 when wireType == WireType.LengthDelimited:
					ReadPackedInt32(reader.ReadBytes(), types);
					break;
				default:
					reader.Skip(wireType);
					break;
			}
		}

		var members = new List<OsmRelationMember>(memIds.Count);
		long memberAcc = 0;
		for (int i = 0; i < memIds.Count; i++)
		{
			memberAcc += memIds[i];
			int roleIndex = i < roles.Count ? roles[i] : 0;
			int memberType = i < types.Count ? types[i] : 0;
			string role = roleIndex > 0 && roleIndex < parsed.StringTable.Count
				? parsed.StringTable[roleIndex]
				: string.Empty;
			// MemberType: NODE = 0, WAY = 1, RELATION = 2.
			OsmElementType type = memberType switch
			{
				0 => OsmElementType.Node,
				1 => OsmElementType.Way,
				2 => OsmElementType.Relation,
				_ => OsmElementType.Node
			};
			if (memberType is < 0 or > 2)
				continue;
			members.Add(new OsmRelationMember(type, memberAcc, role));
		}

		return new PendingRelation(id, ResolveTags(parsed, keys, vals), members, metadata, OsmElementEmpty.Attributes);
	}

	private static List<(string Key, string Value)> ResolveTags(OsmReader.ParsedOsm parsed, List<uint> keys, List<uint> vals)
	{
		var tags = new List<(string Key, string Value)>(keys.Count);
		int count = Math.Min(keys.Count, vals.Count);
		for (int i = 0; i < count; i++)
		{
			uint keyIndex = keys[i];
			uint valueIndex = vals[i];
			if (keyIndex == 0 || keyIndex >= parsed.StringTable.Count || valueIndex >= parsed.StringTable.Count)
				continue;
			tags.Add((parsed.StringTable[(int)keyIndex], parsed.StringTable[(int)valueIndex]));
		}
		return tags;
	}

	private static void AddNode(
		OsmReader.ParsedOsm parsed,
		long id,
		long rawLat,
		long rawLon,
		BlockSettings settings,
		List<(string Key, string Value)> tags,
		OsmElementMetadata? metadata = null)
	{
		(double lat, double lon) = FromPbfOffset(rawLat, rawLon, settings);
		if (!double.IsFinite(lat) || !double.IsFinite(lon) || lat < -90 || lat > 90 || lon < -180 || lon > 180)
		{
			parsed.InvalidNodes++;
			return;
		}

		double? elevation = OsmReader.AddNodeTags(id, tags, true, parsed.NodeVegetation, parsed.PointFeatures);
		parsed.Nodes[id] = new OsmNode(id, lat, lon)
		{
			ElevationMeters = elevation,
			Tags = OsmReader.ToTagDictionary(tags),
			Metadata = metadata ?? OsmElementMetadata.Empty
		};
	}

	/// <summary>Reads the shared Info message used by Node, Way and Relation (field 4).</summary>
	private static OsmElementMetadata ReadInfo(ReadOnlySpan<byte> payload, OsmReader.ParsedOsm parsed)
	{
		int? version = null;
		DateTimeOffset? timestamp = null;
		long? changeset = null;
		long? uid = null;
		string? user = null;
		bool? visible = null;

		var reader = new ProtoReader(payload);
		while (reader.TryReadTag(out int field, out WireType wireType))
		{
			switch (field)
			{
				case 1 when wireType == WireType.Varint:
					version = (int)reader.ReadVarint64();
					break;
				case 2 when wireType == WireType.Varint:
					timestamp = FromUnixSeconds(reader.ReadVarint64());
					break;
				case 3 when wireType == WireType.Varint:
					changeset = reader.ReadVarint64();
					break;
				case 4 when wireType == WireType.Varint:
					uid = (int)reader.ReadVarint64();
					break;
				case 5 when wireType == WireType.Varint:
					uint userSid = reader.ReadVarintU32();
					user = userSid < (uint)parsed.StringTable.Count
						? parsed.StringTable[(int)userSid]
						: null;
					break;
				case 6 when wireType == WireType.Varint:
					visible = reader.ReadVarint64() != 0;
					break;
				default:
					reader.Skip(wireType);
					break;
			}
		}

		return BuildMetadata(version, timestamp, changeset, uid, user, visible);
	}

	private static OsmElementMetadata BuildMetadata(
		int? version,
		DateTimeOffset? timestamp,
		long? changeset,
		long? uid,
		string? user,
		bool? visible)
	{
		if (version is null && timestamp is null && changeset is null && uid is null && user is null && visible is null)
			return OsmElementMetadata.Empty;
		return new OsmElementMetadata
		{
			Version = version,
			Timestamp = timestamp,
			Changeset = changeset,
			User = user,
			Uid = uid,
			Visible = visible,
			IsDeleted = visible == false
		};
	}

	private static DateTimeOffset? FromUnixSeconds(long seconds)
	{
		try
		{
			return DateTimeOffset.FromUnixTimeSeconds(seconds);
		}
		catch (ArgumentOutOfRangeException)
		{
			return null;
		}
	}

	/// <summary>Reads DenseInfo (field 5 of DenseNodes): delta-coded parallel columns.</summary>
	private static DenseInfoColumns ReadDenseInfo(ReadOnlySpan<byte> payload)
	{
		var versions = new List<int>();
		var timestamps = new List<long>();
		var changesets = new List<long>();
		var uids = new List<int>();
		var users = new List<int>();
		var visible = new List<int>();

		var reader = new ProtoReader(payload);
		while (reader.TryReadTag(out int field, out WireType wireType))
		{
			switch (field)
			{
				case 1 when wireType == WireType.LengthDelimited:
					ReadPackedInt32(reader.ReadBytes(), versions);
					break;
				case 2 when wireType == WireType.LengthDelimited:
					ReadPackedSInt64(reader.ReadBytes(), timestamps);
					break;
				case 3 when wireType == WireType.LengthDelimited:
					ReadPackedSInt64(reader.ReadBytes(), changesets);
					break;
				case 4 when wireType == WireType.LengthDelimited:
					ReadPackedInt32(reader.ReadBytes(), uids);
					break;
				case 5 when wireType == WireType.LengthDelimited:
					ReadPackedInt32(reader.ReadBytes(), users);
					break;
				case 6 when wireType == WireType.LengthDelimited:
					ReadPackedInt32(reader.ReadBytes(), visible);
					break;
				default:
					reader.Skip(wireType);
					break;
			}
		}

		// Delta decode in place.
		long tsAcc = 0;
		for (int i = 0; i < timestamps.Count; i++)
		{
			tsAcc += timestamps[i];
			timestamps[i] = tsAcc;
		}
		long csAcc = 0;
		for (int i = 0; i < changesets.Count; i++)
		{
			csAcc += changesets[i];
			changesets[i] = csAcc;
		}
		int uidAcc = 0;
		for (int i = 0; i < uids.Count; i++)
		{
			uidAcc += uids[i];
			uids[i] = uidAcc;
		}
		int userAcc = 0;
		for (int i = 0; i < users.Count; i++)
		{
			userAcc += users[i];
			users[i] = userAcc;
		}

		return new DenseInfoColumns(versions, timestamps, changesets, uids, users, visible);
	}

	private static (double Lat, double Lon) FromPbfOffset(long rawLat, long rawLon, BlockSettings settings)
	{
		double lat = (settings.LatOffset + (double)settings.Granularity * rawLat) / NanodegreesPerDegree;
		double lon = (settings.LonOffset + (double)settings.Granularity * rawLon) / NanodegreesPerDegree;
		return (lat, lon);
	}

	private static void ReadPackedSInt64(ReadOnlySpan<byte> payload, List<long> values)
	{
		var reader = new ProtoReader(payload);
		while (reader.HasMore)
			values.Add(reader.ReadSInt64());
	}

	private static void ReadPackedInt32(ReadOnlySpan<byte> payload, List<int> values)
	{
		var reader = new ProtoReader(payload);
		while (reader.HasMore)
			values.Add(reader.ReadVarint32());
	}

	private static void ReadPackedUInt32(ReadOnlySpan<byte> payload, List<uint> values)
	{
		var reader = new ProtoReader(payload);
		while (reader.HasMore)
			values.Add(reader.ReadVarintU32());
	}

	private readonly record struct BlockSettings(int Granularity, long LatOffset, long LonOffset)
	{
		public static BlockSettings Default { get; } = new(100, 0, 0);
	}

	private readonly record struct DenseInfoColumns(
		List<int> Versions,
		List<long> Timestamps,
		List<long> Changesets,
		List<int> Uids,
		List<int> Users,
		List<int> Visible)
	{
		public static DenseInfoColumns Empty { get; } = new(new(), new(), new(), new(), new(), new());

		public OsmElementMetadata Build(OsmReader.ParsedOsm parsed, int index)
		{
			int? version = index < Versions.Count ? Versions[index] : null;
			DateTimeOffset? timestamp = index < Timestamps.Count ? FromUnixSeconds(Timestamps[index]) : null;
			long? changeset = index < Changesets.Count ? Changesets[index] : null;
			long? uid = index < Uids.Count ? Uids[index] : null;
			string? user = null;
			if (index < Users.Count)
			{
				int userSid = Users[index];
				if (userSid >= 0 && userSid < parsed.StringTable.Count)
					user = parsed.StringTable[userSid];
			}
			bool? visible = index < Visible.Count ? Visible[index] != 0 : null;
			return BuildMetadata(version, timestamp, changeset, uid, user, visible);
		}
	}

	private readonly record struct PendingWay(
		long Id,
		long[] NodeIds,
		List<(string Key, string Value)> Tags,
		OsmElementMetadata Metadata,
		IReadOnlyDictionary<string, string> Attributes);

	private readonly record struct PendingRelation(
		long Id,
		List<(string Key, string Value)> Tags,
		List<OsmRelationMember> Members,
		OsmElementMetadata Metadata,
		IReadOnlyDictionary<string, string> Attributes);
}
