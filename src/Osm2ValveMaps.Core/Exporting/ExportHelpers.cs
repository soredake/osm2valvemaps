using System.Text;

namespace Osm2ValveMaps.Core;

/// <summary>Shared conversion helpers for exporters.</summary>
public static class ExportHelpers
{
	public static StreamWriter CreateWriter(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		return new StreamWriter(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
		{
			NewLine = "\n"
		};
	}

	/// <summary>Converts local map metres (X east, Z north) and a height in metres to exported Hammer coordinates (X east, Y -north, Z up).</summary>
	public static Vec3 ToMapCoordinates(Vec3 localMeters, double heightMeters, double unitsPerMeter)
	{
		return new Vec3(localMeters.X * unitsPerMeter, -localMeters.Z * unitsPerMeter, heightMeters * unitsPerMeter);
	}

	/// <summary>Converts local map metres to Y-up OBJ coordinates (X east, Y height, Z north).</summary>
	public static Vec3 ToObjCoordinates(Vec3 localMeters, double heightMeters, double unitsPerMeter)
	{
		return new Vec3(localMeters.X * unitsPerMeter, heightMeters * unitsPerMeter, localMeters.Z * unitsPerMeter);
	}

	public static string TextureAxis(Vec3 axis)
	{
		return $"[ {Vec3.Format(axis.X)} {Vec3.Format(axis.Y)} {Vec3.Format(axis.Z)} 0 ]";
	}
}
