namespace Osm2ValveMaps.Core;

/// <summary>
/// Low-level streaming decoder for protobuf wire encoding.
/// Supports varints, zigzag decoding, length-delimited spans, and skipping unknown fields.
/// </summary>
internal ref struct ProtoReader
{
	private ReadOnlySpan<byte> _buffer;
	private int _pos;

	public ProtoReader(ReadOnlySpan<byte> buffer)
	{
		_buffer = buffer;
		_pos = 0;
	}

	public readonly bool HasMore => _pos < _buffer.Length;
	public readonly int Position => _pos;
	public readonly int Length => _buffer.Length;
	public readonly int Remaining => _buffer.Length - _pos;

	public bool TryReadTag(out int fieldNumber, out WireType wireType)
	{
		if (_pos >= _buffer.Length)
		{
			fieldNumber = 0;
			wireType = WireType.Varint;
			return false;
		}

		ulong raw = ReadVarintU64();
		fieldNumber = (int)(raw >> 3);
		wireType = (WireType)(raw & 0x07);
		return true;
	}

	public ulong ReadVarintU64()
	{
		ulong result = 0;
		int shift = 0;

		while (_pos < _buffer.Length)
		{
			byte b = _buffer[_pos++];
			result |= (ulong)(b & 0x7F) << shift;
			if ((b & 0x80) == 0)
				return result;

			shift += 7;
			if (shift >= 64)
				throw new OsmFormatException("Protobuf varint exceeds 64 bits.");
		}

		throw new OsmFormatException("Unexpected end of stream while reading protobuf varint.");
	}

	public long ReadVarint64() => (long)ReadVarintU64();

	public int ReadVarint32() => (int)ReadVarintU64();

	public uint ReadVarintU32() => (uint)ReadVarintU64();

	public long ReadSInt64()
	{
		ulong raw = ReadVarintU64();
		return (long)(raw >> 1) ^ (-(long)(raw & 1));
	}

	public int ReadSInt32()
	{
		uint raw = (uint)ReadVarintU64();
		return (int)(raw >> 1) ^ (-(int)(raw & 1));
	}

	public uint ReadFixed32()
	{
		if (_pos + 4 > _buffer.Length)
			throw new OsmFormatException("Unexpected end of stream reading fixed32.");
		uint val = (uint)(_buffer[_pos] | (_buffer[_pos + 1] << 8) | (_buffer[_pos + 2] << 16) | (_buffer[_pos + 3] << 24));
		_pos += 4;
		return val;
	}

	public ulong ReadFixed64()
	{
		if (_pos + 8 > _buffer.Length)
			throw new OsmFormatException("Unexpected end of stream reading fixed64.");
		ulong lo = ReadFixed32();
		ulong hi = ReadFixed32();
		return lo | (hi << 32);
	}

	public double ReadDouble()
	{
		ulong bits = ReadFixed64();
		return BitConverter.UInt64BitsToDouble(bits);
	}

	public float ReadFloat()
	{
		uint bits = ReadFixed32();
		return BitConverter.UInt32BitsToSingle(bits);
	}

	public ReadOnlySpan<byte> ReadBytes()
	{
		int len = ReadVarint32();
		if (len < 0 || _pos + len > _buffer.Length)
			throw new OsmFormatException($"Protobuf length-delimited span of length {len} exceeds remaining buffer size.");

		ReadOnlySpan<byte> slice = _buffer.Slice(_pos, len);
		_pos += len;
		return slice;
	}

	public string ReadString()
	{
		ReadOnlySpan<byte> bytes = ReadBytes();
		return System.Text.Encoding.UTF8.GetString(bytes);
	}

	public void Skip(WireType wireType)
	{
		switch (wireType)
		{
			case WireType.Varint:
				_ = ReadVarintU64();
				break;
			case WireType.Fixed64:
				if (_pos + 8 > _buffer.Length)
					throw new OsmFormatException("Truncated fixed64.");
				_pos += 8;
				break;
			case WireType.LengthDelimited:
				int len = ReadVarint32();
				if (len < 0 || _pos + len > _buffer.Length)
					throw new OsmFormatException($"Truncated length-delimited field of length {len}.");
				_pos += len;
				break;
			case WireType.Fixed32:
				if (_pos + 4 > _buffer.Length)
					throw new OsmFormatException("Truncated fixed32.");
				_pos += 4;
				break;
			default:
				throw new OsmFormatException($"Unsupported protobuf wire type: {wireType}.");
		}
	}
}

internal enum WireType
{
	Varint = 0,
	Fixed64 = 1,
	LengthDelimited = 2,
	StartGroup = 3,
	EndGroup = 4,
	Fixed32 = 5
}
