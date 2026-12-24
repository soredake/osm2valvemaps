using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class MapGeometryProbeTests
{
	private const string Sample = """
		{
		"classname" "worldspawn"
		"wad" ""
		{
		( 0 0 0 ) ( 1 0 0 ) ( 0 1 0 ) GROUND [ 1 0 0 0 ] [ 0 1 0 0 ] 0 1 1
		( 0 0 0 ) ( 0 1 0 ) ( 0 0 1 ) GROUND [ 1 0 0 0 ] [ 0 1 0 0 ] 0 1 1
		( 0 0 0 ) ( 0 0 1 ) ( 1 0 0 ) GROUND [ 1 0 0 0 ] [ 0 1 0 0 ] 0 1 1
		( 0 0 0 ) ( 1 0 0 ) ( 0 0 1 ) GROUND [ 1 0 0 0 ] [ 0 1 0 0 ] 0 1 1
		( 0 0 0 ) ( 0 1 0 ) ( 1 1 0 ) GROUND [ 1 0 0 0 ] [ 0 1 0 0 ] 0 1 1
		( 0 0 0 ) ( 0 0 1 ) ( 0 1 1 ) GROUND [ 1 0 0 0 ] [ 0 1 0 0 ] 0 1 1
		}
		{
		( 0 0 0 ) ( 1 0 0 ) ( 0 1 0 ) WALL [ 1 0 0 0 ] [ 0 1 0 0 ] 0 1 1
		}
		}
		{
		"classname" "light_environment"
		"origin" "0 0 0"
		}
		""";

	[Fact]
	public void CountBrushes_CountsOnlyBrushBlocks()
	{
		using var temp = new TempDirectory();
		string path = temp.File("sample.map");
		File.WriteAllText(path, Sample);

		Assert.Equal(2, MapGeometryProbe.CountBrushes(path));
	}

	[Fact]
	public void DescribeClipnodeRisk_IsQuietForSmallMaps()
	{
		using var temp = new TempDirectory();
		string path = temp.File("small.map");
		File.WriteAllText(path, Sample);

		Assert.Null(MapGeometryProbe.DescribeClipnodeRisk(path));
	}

	[Fact]
	public void DescribeClipnodeRisk_MentionsTilingForOversizedMaps()
	{
		using var temp = new TempDirectory();
		string path = temp.File("big.map");
		var builder = new System.Text.StringBuilder("{\n\"classname\" \"worldspawn\"\n");
		for (int i = 0; i < 4000; i++)
		{
			builder.Append("{\n");
			for (int face = 0; face < 6; face++)
				builder.Append("( 0 0 0 ) ( 1 0 0 ) ( 0 1 0 ) WALL\n");
			builder.Append("}\n");
		}
		builder.Append("}\n");
		File.WriteAllText(path, builder.ToString());

		string? risk = MapGeometryProbe.DescribeClipnodeRisk(path);

		Assert.NotNull(risk);
		Assert.Contains("--tile auto", risk);
		Assert.Contains("4000", risk);
	}

	[Fact]
	public void CertainlyExceeds_UsesTheObservedLowerBound()
	{
		Assert.False(MapGeometryProbe.CertainlyExceeds(8000));
		Assert.True(MapGeometryProbe.CertainlyExceeds(24000));
	}

	[Fact]
	public void CountPlaneDefinitions_CountsFaceLines()
	{
		using var temp = new TempDirectory();
		string path = temp.File("sample.map");
		File.WriteAllText(path, Sample);

		Assert.Equal(7, MapGeometryProbe.CountPlaneDefinitions(path));
	}
}
