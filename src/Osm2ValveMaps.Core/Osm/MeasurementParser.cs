using System.Globalization;
using System.Text.RegularExpressions;

namespace Osm2ValveMaps.Core;

/// <summary>Parses OSM measurement tags such as <c>12 m</c>, <c>12,5</c>, <c>40 ft</c> or <c>5'6"</c>.</summary>
public static class MeasurementParser
{
	private static readonly Regex FeetInchesRegex = new(
		"""^\s*([0-9]+(?:[.,][0-9]+)?)\s*'\s*(?:([0-9]+(?:[.,][0-9]+)?)\s*"?)?\s*$""",
		RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex LengthRegex = new(
		"""^\s*([+-]?[0-9]+(?:[.,][0-9]+)?)\s*([a-zA-Z"']*)\s*$""",
		RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex LeadingNumberRegex = new(
		"""^\s*([0-9]+(?:[.,][0-9]+)?)""",
		RegexOptions.Compiled | RegexOptions.CultureInvariant);

	/// <summary>Parses a length in metres. Returns null when the value is missing, malformed or not finite.</summary>
	public static double? ParseLength(string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
			return null;

		string value = text.Trim();

		// Feet and inches, for example 5'6" or 5'.
		Match feetInches = FeetInchesRegex.Match(value);
		if (feetInches.Success)
		{
			double feet = ParseNumber(feetInches.Groups[1].Value);
			double inches = feetInches.Groups[2].Success ? ParseNumber(feetInches.Groups[2].Value) : 0;
			double result = feet * 0.3048 + inches * 0.0254;
			return double.IsFinite(result) ? result : null;
		}

		Match match = LengthRegex.Match(value);
		if (!match.Success)
			return null;

		double number = ParseNumber(match.Groups[1].Value);
		string unit = match.Groups[2].Value.Trim().ToLowerInvariant();
		double meters = unit switch
		{
			"" or "m" or "meter" or "meters" or "metre" or "metres" => number,
			"cm" or "centimeter" or "centimeters" or "centimetre" or "centimetres" => number * 0.01,
			"mm" or "millimeter" or "millimeters" or "millimetre" or "millimetres" => number * 0.001,
			"km" or "kilometer" or "kilometers" or "kilometre" or "kilometres" => number * 1000.0,
			"ft" or "foot" or "feet" or "'" => number * 0.3048,
			"in" or "inch" or "inches" or "\"" => number * 0.0254,
			_ => double.NaN
		};
		return double.IsFinite(meters) ? meters : null;
	}

	/// <summary>Parses a slope in degrees from tags such as <c>30</c>, <c>30°</c> or <c>30 deg</c>.</summary>
	public static double? ParseAngleDegrees(string? text)
	{
		double? levelsLike = ParseLevels(text);
		if (levelsLike is not double degrees || !double.IsFinite(degrees) || degrees <= 0 || degrees >= 90)
			return null;
		return degrees;
	}

	/// <summary>Parses the leading number of a building:levels tag (for example <c>13</c>, <c>13.5</c> or <c>13C</c>).</summary>
	public static double? ParseLevels(string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
			return null;

		Match match = LeadingNumberRegex.Match(text);
		if (!match.Success)
			return null;

		double number = ParseNumber(match.Groups[1].Value);
		return double.IsFinite(number) && number > 0 ? number : null;
	}

	private static double ParseNumber(string text)
	{
		return double.Parse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture);
	}
}
