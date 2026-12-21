using Osm2ValveMaps.Core;
using Osm2ValveMaps.Cli;

namespace Osm2ValveMaps.Tests;

public class MeasurementParserTests
{
	[Theory]
	[InlineData("12 m", 12.0)]
	[InlineData("12,5", 12.5)]
	[InlineData(" 8 ", 8.0)]
	[InlineData("180 cm", 1.8)]
	[InlineData("3000 mm", 3.0)]
	[InlineData("1.2 km", 1200.0)]
	[InlineData("40 ft", 12.192)]
	[InlineData("40 feet", 12.192)]
	[InlineData("6'", 1.8288)]
	[InlineData("5'6\"", 1.6764)]
	[InlineData("72 in", 1.8288)]
	[InlineData("72\"", 1.8288)]
	[InlineData("-3 m", -3.0)]
	public void ParseLength_ReadsSupportedUnits(string text, double expected)
	{
		double? result = MeasurementParser.ParseLength(text);

		Assert.NotNull(result);
		Assert.Equal(expected, result.Value, 6);
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("tall")]
	[InlineData("10 yards")]
	[InlineData("NaN m")]
	[InlineData("12,3,4")]
	public void ParseLength_RejectsMalformedValues(string text)
	{
		Assert.Null(MeasurementParser.ParseLength(text));
	}

	[Fact]
	public void ParseLength_NullIsNull()
	{
		Assert.Null(MeasurementParser.ParseLength(null));
	}

	[Theory]
	[InlineData("13", 13.0)]
	[InlineData("13.5", 13.5)]
	[InlineData("2,5", 2.5)]
	[InlineData("13C", 13.0)]
	[InlineData(" 4 ", 4.0)]
	public void ParseLevels_ReadsLeadingNumber(string text, double expected)
	{
		Assert.Equal(expected, MeasurementParser.ParseLevels(text));
	}

	[Theory]
	[InlineData("")]
	[InlineData("0")]
	[InlineData("-2")]
	[InlineData("ground")]
	public void ParseLevels_RejectsInvalidValues(string text)
	{
		Assert.Null(MeasurementParser.ParseLevels(text));
	}
}
