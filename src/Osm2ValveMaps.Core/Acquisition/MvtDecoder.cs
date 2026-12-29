using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Osm2ValveMaps.Core.Acquisition;

/// <summary>A building footprint and height attributes decoded from one Mapbox Vector Tile feature.</summary>
internal sealed record MvtBuilding(
	string Id,
	IReadOnlyList<(double Lon, double Lat)> Ring,
	double? Height,
	double? MinHeight,
	double? NumFloors,
	double? MinFloor,
	string? Subtype);

/// <summary>
/// Minimal Mapbox Vector Tile decoder for the Overture <c>building</c> layer: one polygon per feature,
/// largest exterior ring, height attributes only. Follows the Mapbox Vector Tile 2.x specification.
/// </summary>
internal static class MvtDecoder
{
	private const int WireVarint = 0;
	private const int WireFixed64 = 1;
	private const int WireLengthDelimited = 2;
	private const int WireFixed32 = 5;

	private const uint GeometryMoveTo = 1;
	private const uint GeometryLineTo = 2;
	private const uint GeometryClosePath = 7;
	private const uint GeometryPolygon = 3;

	public static List<MvtBuilding> DecodeBuildings(
		byte[] tile,
		int zoom,
		uint tileX,
		uint tileY,
		GeoSelection bounds)
	{
		var buildings = new List<MvtBuilding>();
		int pos = 0;
		while (pos < tile.Length && TryReadVarint(tile, ref pos, out ulong tag))
		{
			int field = (int)(tag >> 3);
			int wire = (int)(tag & 7);
			if (wire != WireLengthDelimited || !TryReadBytes(tile, ref pos, out ReadOnlySpan<byte> payload))
				break;

			if (field == 3)
				DecodeLayer(payload, zoom, tileX, tileY, bounds, buildings);
		}
		return buildings;
	}

	private static void DecodeLayer(
		ReadOnlySpan<byte> layer,
		int zoom,
		uint tileX,
		uint tileY,
		GeoSelection bounds,
		List<MvtBuilding> output)
	{
		string? name = null;
		uint extent = 4096;
		var features = new List<byte[]>();
		var keys = new List<string>();
		var values = new List<MvtValue>();

		int pos = 0;
		while (pos < layer.Length && TryReadVarint(layer, ref pos, out ulong tag))
		{
			int field = (int)(tag >> 3);
			int wire = (int)(tag & 7);
			switch (field)
			{
				case 1 when wire == WireLengthDelimited && TryReadBytes(layer, ref pos, out ReadOnlySpan<byte> text):
					name = Encoding.UTF8.GetString(text);
					break;
				case 2 when wire == WireLengthDelimited && TryReadBytes(layer, ref pos, out ReadOnlySpan<byte> feature):
					features.Add(feature.ToArray());
					break;
				case 3 when wire == WireLengthDelimited && TryReadBytes(layer, ref pos, out ReadOnlySpan<byte> key):
					keys.Add(Encoding.UTF8.GetString(key));
					break;
				case 4 when wire == WireLengthDelimited && TryReadBytes(layer, ref pos, out ReadOnlySpan<byte> value):
					values.Add(DecodeValue(value));
					break;
				case 5 when wire == WireVarint && TryReadVarint(layer, ref pos, out ulong extentValue):
					extent = extentValue > 0 && extentValue <= 65536 ? (uint)extentValue : 4096;
					break;
				case 15 when wire == WireVarint && TryReadVarint(layer, ref pos, out _):
					break;
				default:
					if (!SkipField(layer, ref pos, wire))
						return;
					break;
			}
		}

		if (!string.Equals(name, "building", StringComparison.Ordinal))
			return;

		var layerInfo = new LayerInfo(keys, values, extent);
		foreach (byte[] featureBytes in features)
		{
			MvtBuilding? building = DecodeBuilding(featureBytes, layerInfo, zoom, tileX, tileY);
			if (building is null)
				continue;

			// A tile covers more than the selected area: clip each footprint to the box instead of
			// keeping the whole building, otherwise the downloaded file extends the map bounds to
			// the tile edges.
			List<(double Lon, double Lat)>? clipped = ClipToBounds(building.Ring, bounds);
			if (clipped is null)
				continue;
			output.Add(building with { Ring = clipped });
		}
	}

	private static MvtBuilding? DecodeBuilding(
		byte[] feature,
		LayerInfo layer,
		int zoom,
		uint tileX,
		uint tileY)
	{
		uint? type = null;
		var tags = new List<uint>();
		var geometry = new List<uint>();
		int pos = 0;
		while (pos < feature.Length && TryReadVarint(feature, ref pos, out ulong tag))
		{
			int field = (int)(tag >> 3);
			int wire = (int)(tag & 7);
			if (field == 3 && wire == WireVarint && TryReadVarint(feature, ref pos, out ulong featureType))
			{
				type = (uint)featureType;
				continue;
			}
			if (field == 2 && wire == WireLengthDelimited && TryReadBytes(feature, ref pos, out ReadOnlySpan<byte> packedTags))
			{
				ReadPackedUInt32(packedTags, tags);
				continue;
			}
			if (field == 4 && wire == WireLengthDelimited && TryReadBytes(feature, ref pos, out ReadOnlySpan<byte> packedGeometry))
			{
				ReadPackedUInt32(packedGeometry, geometry);
				continue;
			}
			if (!SkipField(feature, ref pos, wire))
				return null;
		}

		if (type != GeometryPolygon)
			return null;

		string? id = ReadStringAttribute(layer, tags, "id");
		if (string.IsNullOrWhiteSpace(id))
			return null;

		List<List<(double X, double Y)>> rings = DecodeRings(geometry);
		if (rings.Count == 0)
			return null;

		// Exterior rings are clockwise (positive area in y-down tile coordinates). Take the
		// largest exterior ring, as Overture footprints are emitted as their main polygon.
		List<(double X, double Y)>? exterior = null;
		double bestArea = -1;
		foreach (List<(double X, double Y)> ring in rings)
		{
			double area = SignedArea(ring);
			if (area > 0 && area > bestArea)
			{
				bestArea = area;
				exterior = ring;
			}
		}
		if (exterior is null)
		{
			foreach (List<(double X, double Y)> ring in rings)
			{
				double area = Math.Abs(SignedArea(ring));
				if (area > bestArea)
				{
					bestArea = area;
					exterior = ring;
				}
			}
		}
		if (exterior is null || exterior.Count < 3)
			return null;

		double extent = layer.Extent;
		var geographic = new List<(double Lon, double Lat)>(exterior.Count + 1);
		foreach ((double x, double y) in exterior)
		{
			double lon = TileXToLongitude(zoom, tileX, x / extent);
			double lat = TileYToLatitude(zoom, tileY, y / extent);
			if (geographic.Count == 0 || geographic[^1] != (lon, lat))
				geographic.Add((lon, lat));
		}
		if (geographic.Count < 3)
			return null;

		return new MvtBuilding(
			id,
			geographic,
			ReadDoubleAttribute(layer, tags, "height"),
			ReadDoubleAttribute(layer, tags, "min_height"),
			ReadDoubleAttribute(layer, tags, "num_floors"),
			ReadDoubleAttribute(layer, tags, "min_floor"),
			ReadStringAttribute(layer, tags, "subtype") ?? ReadStringAttribute(layer, tags, "class"));
	}

	private static List<List<(double X, double Y)>> DecodeRings(List<uint> geometry)
	{
		var rings = new List<List<(double X, double Y)>>();
		List<(double X, double Y)>? current = null;
		long cursorX = 0;
		long cursorY = 0;
		int index = 0;
		while (index < geometry.Count)
		{
			uint commandInteger = geometry[index++];
			uint command = commandInteger & 7;
			uint count = commandInteger >> 3;
			if (count == 0)
				return rings;

			switch (command)
			{
				case GeometryMoveTo:
					for (uint i = 0; i < count; i++)
					{
						if (index + 1 >= geometry.Count)
							return rings;
						cursorX += Unzigzag(geometry[index++]);
						cursorY += Unzigzag(geometry[index++]);
						// Each MoveTo starts a new ring in polygon geometry.
						current = [(cursorX, cursorY)];
						rings.Add(current);
					}
					break;

				case GeometryLineTo:
					if (current is null)
						return rings;
					for (uint i = 0; i < count; i++)
					{
						if (index + 1 >= geometry.Count)
							return rings;
						cursorX += Unzigzag(geometry[index++]);
						cursorY += Unzigzag(geometry[index++]);
						current.Add((cursorX, cursorY));
					}
					break;

				case GeometryClosePath:
					current = null;
					break;

				default:
					return rings;
			}
		}
		return rings;
	}

	private static double SignedArea(List<(double X, double Y)> ring)
	{
		double sum = 0;
		for (int i = 0; i < ring.Count; i++)
		{
			(double x1, double y1) = ring[i];
			(double x2, double y2) = ring[(i + 1) % ring.Count];
			sum += x1 * y2 - x2 * y1;
		}
		return sum * 0.5;
	}

	/// <summary>
	/// Clips a footprint ring to the selection box with Sutherland-Hodgman. Returns null when the
	/// footprint has no area inside the box.
	/// </summary>
	private static List<(double Lon, double Lat)>? ClipToBounds(
		IReadOnlyList<(double Lon, double Lat)> ring,
		GeoSelection bounds)
	{
		var polygon = ring.ToList();
		polygon = ClipAgainst(polygon,
			point => point.Lon >= bounds.MinLon,
			(a, b) => IntersectVertical(a, b, bounds.MinLon));
		polygon = ClipAgainst(polygon,
			point => point.Lon <= bounds.MaxLon,
			(a, b) => IntersectVertical(a, b, bounds.MaxLon));
		polygon = ClipAgainst(polygon,
			point => point.Lat >= bounds.MinLat,
			(a, b) => IntersectHorizontal(a, b, bounds.MinLat));
		polygon = ClipAgainst(polygon,
			point => point.Lat <= bounds.MaxLat,
			(a, b) => IntersectHorizontal(a, b, bounds.MaxLat));
		if (polygon.Count < 3)
			return null;

		var cleaned = new List<(double Lon, double Lat)>(polygon.Count);
		foreach ((double lon, double lat) in polygon)
		{
			if (cleaned.Count == 0 || !NearlyEqual(cleaned[^1], (lon, lat)))
				cleaned.Add((lon, lat));
		}
		if (cleaned.Count > 1 && NearlyEqual(cleaned[0], cleaned[^1]))
			cleaned.RemoveAt(cleaned.Count - 1);
		if (cleaned.Count < 3 || Math.Abs(SignedArea(cleaned)) < 1e-18)
			return null;
		return cleaned;
	}

	private static List<(double Lon, double Lat)> ClipAgainst(
		List<(double Lon, double Lat)> polygon,
		Func<(double Lon, double Lat), bool> inside,
		Func<(double Lon, double Lat), (double Lon, double Lat), (double Lon, double Lat)> intersect)
	{
		if (polygon.Count == 0)
			return polygon;
		var output = new List<(double Lon, double Lat)>(polygon.Count + 4);
		for (int i = 0; i < polygon.Count; i++)
		{
			(double Lon, double Lat) current = polygon[i];
			(double Lon, double Lat) next = polygon[(i + 1) % polygon.Count];
			bool currentInside = inside(current);
			bool nextInside = inside(next);
			if (currentInside && nextInside)
			{
				output.Add(next);
			}
			else if (currentInside)
			{
				output.Add(intersect(current, next));
			}
			else if (nextInside)
			{
				output.Add(intersect(current, next));
				output.Add(next);
			}
		}
		return output;
	}

	private static (double Lon, double Lat) IntersectVertical(
		(double Lon, double Lat) a,
		(double Lon, double Lat) b,
		double lon)
	{
		double t = (lon - a.Lon) / (b.Lon - a.Lon);
		return (lon, a.Lat + (b.Lat - a.Lat) * t);
	}

	private static (double Lon, double Lat) IntersectHorizontal(
		(double Lon, double Lat) a,
		(double Lon, double Lat) b,
		double lat)
	{
		double t = (lat - a.Lat) / (b.Lat - a.Lat);
		return (a.Lon + (b.Lon - a.Lon) * t, lat);
	}

	private static bool NearlyEqual((double Lon, double Lat) a, (double Lon, double Lat) b) =>
		Math.Abs(a.Lon - b.Lon) < 1e-12 && Math.Abs(a.Lat - b.Lat) < 1e-12;

	private static string? ReadStringAttribute(LayerInfo layer, List<uint> tags, string name)
	{
		MvtValue? value = FindAttribute(layer, tags, name);
		if (value is null)
			return null;
		if (value.Value.Text is not null)
			return value.Value.Text;
		if (value.Value.Number is double number)
			return number.ToString("0.############", CultureInfo.InvariantCulture);
		if (value.Value.Bool is bool flag)
			return flag ? "true" : "false";
		return null;
	}

	private static double? ReadDoubleAttribute(LayerInfo layer, List<uint> tags, string name)
	{
		MvtValue? value = FindAttribute(layer, tags, name);
		if (value is null)
			return null;
		if (value.Value.Number is double number && double.IsFinite(number))
			return number;
		if (value.Value.Text is string text
			&& double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
			&& double.IsFinite(parsed))
			return parsed;
		return null;
	}

	private static MvtValue? FindAttribute(LayerInfo layer, List<uint> tags, string name)
	{
		for (int i = 0; i + 1 < tags.Count; i += 2)
		{
			uint keyIndex = tags[i];
			uint valueIndex = tags[i + 1];
			if (keyIndex < layer.Keys.Count && valueIndex < layer.Values.Count
				&& string.Equals(layer.Keys[(int)keyIndex], name, StringComparison.Ordinal))
				return layer.Values[(int)valueIndex];
		}
		return null;
	}

	private static MvtValue DecodeValue(ReadOnlySpan<byte> value)
	{
		int pos = 0;
		while (pos < value.Length && TryReadVarint(value, ref pos, out ulong tag))
		{
			int field = (int)(tag >> 3);
			int wire = (int)(tag & 7);
			if (field == 1 && wire == WireLengthDelimited && TryReadBytes(value, ref pos, out ReadOnlySpan<byte> text))
				return new MvtValue(Encoding.UTF8.GetString(text), null, null);
			if (field == 2 && wire == WireFixed32 && pos + 4 <= value.Length)
			{
				float number = BinaryPrimitives.ReadSingleLittleEndian(value.Slice(pos, 4));
				pos += 4;
				return new MvtValue(null, number, null);
			}
			if (field == 3 && wire == WireFixed64 && pos + 8 <= value.Length)
			{
				double number = BinaryPrimitives.ReadDoubleLittleEndian(value.Slice(pos, 8));
				pos += 8;
				return new MvtValue(null, number, null);
			}
			if (field is 4 or 5 && wire == WireVarint && TryReadVarint(value, ref pos, out ulong integer))
				return new MvtValue(null, integer, null);
			if (field == 6 && wire == WireVarint && TryReadVarint(value, ref pos, out ulong signed))
				return new MvtValue(null, Unzigzag64(signed), null);
			if (field == 7 && wire == WireVarint && TryReadVarint(value, ref pos, out ulong boolean))
				return new MvtValue(null, null, boolean != 0);
			if (!SkipField(value, ref pos, wire))
				break;
		}
		return new MvtValue(null, null, null);
	}

	private static void ReadPackedUInt32(ReadOnlySpan<byte> bytes, List<uint> values)
	{
		int pos = 0;
		while (pos < bytes.Length && TryReadVarint(bytes, ref pos, out ulong value))
			values.Add(unchecked((uint)value));
	}

	private static long Unzigzag(uint value) => (long)(value >> 1) ^ -((long)value & 1);

	private static long Unzigzag64(ulong value) => (long)(value >> 1) ^ -((long)value & 1);

	private static bool SkipField(ReadOnlySpan<byte> buffer, ref int pos, int wire)
	{
		switch (wire)
		{
			case WireVarint:
				return TryReadVarint(buffer, ref pos, out _);
			case WireFixed64:
				if (pos + 8 > buffer.Length)
					return false;
				pos += 8;
				return true;
			case WireLengthDelimited:
				if (!TryReadVarint(buffer, ref pos, out ulong length) || length > (ulong)(buffer.Length - pos))
					return false;
				pos += (int)length;
				return true;
			case WireFixed32:
				if (pos + 4 > buffer.Length)
					return false;
				pos += 4;
				return true;
			default:
				return false;
		}
	}

	private static bool TryReadVarint(ReadOnlySpan<byte> buffer, ref int pos, out ulong value)
	{
		value = 0;
		int shift = 0;
		while (pos < buffer.Length && shift < 64)
		{
			byte b = buffer[pos++];
			value |= (ulong)(b & 0x7F) << shift;
			if ((b & 0x80) == 0)
				return true;
			shift += 7;
		}
		return false;
	}

	private static bool TryReadBytes(ReadOnlySpan<byte> buffer, ref int pos, out ReadOnlySpan<byte> bytes)
	{
		bytes = default;
		if (!TryReadVarint(buffer, ref pos, out ulong length) || length > (ulong)(buffer.Length - pos))
			return false;
		bytes = buffer.Slice(pos, (int)length);
		pos += (int)length;
		return true;
	}

	internal static double TileXToLongitude(int zoom, uint tileX, double fraction)
	{
		double n = Math.Pow(2, zoom);
		return (tileX + fraction) / n * 360.0 - 180.0;
	}

	internal static double TileYToLatitude(int zoom, uint tileY, double fraction)
	{
		double n = Math.Pow(2, zoom);
		double t = Math.PI * (1.0 - 2.0 * (tileY + fraction) / n);
		return Math.Atan(Math.Sinh(t)) * 180.0 / Math.PI;
	}

	private readonly record struct MvtValue(string? Text, double? Number, bool? Bool);

	private sealed record LayerInfo(List<string> Keys, List<MvtValue> Values, uint Extent);
}
