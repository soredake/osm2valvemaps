using System.Globalization;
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

	/// <summary>
	/// Writes the original place name into a comment header, so a map whose file name had to be
	/// transliterated for the engine's <c>+map</c> command still records where it came from.
	/// Returns null when no transliteration happened. Control characters become spaces because a
	/// file name is untrusted text and must not break out of the comment line.
	/// </summary>
	public static string? SourceNameComment(string? sourceName, string prefix)
	{
		if (string.IsNullOrWhiteSpace(sourceName))
			return null;

		var builder = new StringBuilder(sourceName.Length);
		foreach (char c in sourceName.Normalize(NormalizationForm.FormC))
		{
			if (char.IsControl(c))
				builder.Append(' ');
			else
				builder.Append(c);
		}

		string text = builder.ToString().Trim();
		return text.Length == 0 ? null : $"{prefix}{text}\n";
	}

	/// <summary>Converts local map metres (X east, Z north) and a height in metres to exported Hammer coordinates (X east, Y north, Z up).</summary>
	public static Vec3 ToMapCoordinates(Vec3 localMeters, double heightMeters, double unitsPerMeter)
	{
		return new Vec3(localMeters.X * unitsPerMeter, localMeters.Z * unitsPerMeter, heightMeters * unitsPerMeter);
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
