using Osm2ValveMaps.Core;
using Osm2ValveMaps.Cli;

namespace Osm2ValveMaps.Tests;

internal static class TestHelpers
{
	public const string SimpleOsm = """
		<?xml version="1.0" encoding="UTF-8"?>
		<osm version="0.6" generator="tests">
		  <bounds minlat="0" minlon="0" maxlat="0.0001" maxlon="0.0001"/>
		  <node id="1" lat="0" lon="0"/>
		  <node id="2" lat="0" lon="0.0001"/>
		  <node id="3" lat="0.0001" lon="0.0001"/>
		  <node id="4" lat="0.0001" lon="0"/>
		  <way id="10">
		    <nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="1"/>
		    <tag k="building" v="yes"/>
		    <tag k="height" v="10"/>
			<tag k="min_height" v="4"/>
		  </way>
		</osm>
		""";

	/// <summary>
	/// Builds an OSM document with one axis-aligned square building per position. Positions are
	/// building centres in degrees and size is the side length in degrees.
	/// </summary>
	public static string OsmWithBuildings(IEnumerable<(double Lat, double Lon, double Size, double Height)> buildings)
	{
		var list = buildings.ToList();
		double minLat = list.Min(item => item.Lat - item.Size / 2);
		double maxLat = list.Max(item => item.Lat + item.Size / 2);
		double minLon = list.Min(item => item.Lon - item.Size / 2);
		double maxLon = list.Max(item => item.Lon + item.Size / 2);
		var text = new System.Text.StringBuilder();
		text.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
		text.AppendLine("<osm version=\"0.6\" generator=\"tests\">");
		text.AppendLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
			$"  <bounds minlat=\"{minLat:R}\" minlon=\"{minLon:R}\" maxlat=\"{maxLat:R}\" maxlon=\"{maxLon:R}\"/>"));
		long nodeId = 1;
		for (int i = 0; i < list.Count; i++)
		{
			(double lat, double lon, double size, _) = list[i];
			double half = size / 2;
			for (int corner = 0; corner < 4; corner++)
			{
				double cornerLat = lat + ((corner == 2 || corner == 3) ? half : -half);
				double cornerLon = lon + ((corner == 1 || corner == 2) ? half : -half);
				text.AppendLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
					$"  <node id=\"{nodeId++}\" lat=\"{cornerLat:R}\" lon=\"{cornerLon:R}\"/>"));
			}
		}
		for (int i = 0; i < list.Count; i++)
		{
			long first = i * 4 + 1;
			text.AppendLine($"  <way id=\"{i + 1}\">");
			text.AppendLine($"    <nd ref=\"{first}\"/><nd ref=\"{first + 1}\"/><nd ref=\"{first + 2}\"/><nd ref=\"{first + 3}\"/><nd ref=\"{first}\"/>");
			text.AppendLine("    <tag k=\"building\" v=\"yes\"/>");
			text.AppendLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
				$"    <tag k=\"height\" v=\"{list[i].Height}\"/>"));
			text.AppendLine("  </way>");
		}
		text.AppendLine("</osm>");
		return text.ToString();
	}

	/// <summary>
	/// One small block exercising many import layers: two buildings, a road, a railway, a water
	/// polygon, a landuse polygon, a forest polygon, a tree point, a barrier, a power line, a
	/// boundary, a route relation, a restriction relation, an indoor area, an amenity point and a
	/// plain node — enough for the 2D and 3D previews to draw every layer.
	/// </summary>
	public const string LayeredOsm = """
		<?xml version="1.0" encoding="UTF-8"?>
		<osm version="0.6" generator="tests">
		  <bounds minlat="46.47" minlon="30.72" maxlat="46.48" maxlon="30.73"/>
		  <node id="1" lat="46.471" lon="30.721"/>
		  <node id="2" lat="46.471" lon="30.723"/>
		  <node id="3" lat="46.473" lon="30.723"/>
		  <node id="4" lat="46.473" lon="30.721"/>
		  <node id="5" lat="46.476" lon="30.721"/>
		  <node id="6" lat="46.476" lon="30.723"/>
		  <node id="7" lat="46.478" lon="30.723"/>
		  <node id="8" lat="46.478" lon="30.721"/>
		  <node id="9" lat="46.4715" lon="30.722"/>
		  <node id="10" lat="46.4725" lon="30.722"/>
		  <node id="11" lat="46.474" lon="30.7215"/>
		  <node id="12" lat="46.474" lon="30.7225"/>
		  <node id="13" lat="46.4755" lon="30.7215"/>
		  <node id="14" lat="46.4755" lon="30.7225"/>
		  <node id="15" lat="46.4775" lon="30.722"/>
		  <node id="16" lat="46.4775" lon="30.721"/>
		  <node id="17" lat="46.4775" lon="30.723"/>
		  <node id="18" lat="46.471" lon="30.722"/>
		  <node id="19" lat="46.472" lon="30.722"/>
		  <node id="20" lat="46.472" lon="30.7225"/>
		  <node id="21" lat="46.471" lon="30.7225"/>
		  <node id="22" lat="46.475" lon="30.722"/>
		  <node id="23" lat="46.477" lon="30.722"/>
		  <node id="24" lat="46.4712" lon="30.7212"/>
		  <node id="25" lat="46.4712" lon="30.7218"/>
		  <node id="26" lat="46.4718" lon="30.7218"/>
		  <node id="27" lat="46.4718" lon="30.7212"/>
		  <node id="28" lat="46.473" lon="30.7212"/>
		  <node id="29" lat="46.473" lon="30.7218"/>
		  <node id="30" lat="46.4734" lon="30.7215"/>
		  <node id="31" lat="46.473" lon="30.7222"/>
		  <node id="32" lat="46.4734" lon="30.7222"/>
		  <node id="33" lat="46.4734" lon="30.7215"/>
		  <node id="34" lat="46.4745" lon="30.7212"/>
		  <node id="35" lat="46.4745" lon="30.7218"/>
		  <node id="36" lat="46.4745" lon="30.7225"/>
		  <node id="37" lat="46.4745" lon="30.723"/>
		  <node id="38" lat="46.476" lon="30.7212"/>
		  <node id="39" lat="46.476" lon="30.7218"/>
		  <node id="40" lat="46.4765" lon="30.7212"/>
		  <node id="41" lat="46.4765" lon="30.7218"/>
		  <node id="42" lat="46.4728" lon="30.7222"/>
		  <node id="43" lat="46.473" lon="30.7215"/>
		  <node id="44" lat="46.473" lon="30.7222"/>
		  <node id="45" lat="46.473" lon="30.7228"/>
		  <node id="46" lat="46.4734" lon="30.7228"/>
		  <node id="47" lat="46.4734" lon="30.7222"/>
		  <node id="48" lat="46.4734" lon="30.7215"/>
		  <node id="49" lat="46.475" lon="30.7215"/>
		  <node id="50" lat="46.475" lon="30.7225"/>
		  <node id="51" lat="46.4712" lon="30.722"/>
		  <node id="52" lat="46.4718" lon="30.722"/>
		  <node id="53" lat="46.4715" lon="30.722"/>
		  <node id="54" lat="46.477" lon="30.7212"/>
		  <node id="55" lat="46.477" lon="30.7228"/>
		  <node id="56" lat="46.4778" lon="30.7212"/>
		  <node id="57" lat="46.4778" lon="30.7228"/>
		  <node id="58" lat="46.4742" lon="30.7213"/>
		  <node id="59" lat="46.4742" lon="30.7217"/>
		  <node id="60" lat="46.4742" lon="30.7219"/>
		  <node id="61" lat="46.474" lon="30.7216"/>
		  <node id="62" lat="46.474" lon="30.7214"/>
		  <way id="10">
		    <nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="1"/>
		    <tag k="building" v="yes"/>
		    <tag k="height" v="12"/>
		  </way>
		  <way id="11">
		    <nd ref="5"/><nd ref="6"/><nd ref="7"/><nd ref="8"/><nd ref="5"/>
		    <tag k="building" v="yes"/>
		    <tag k="height" v="6"/>
		  </way>
		  <way id="12">
		    <nd ref="9"/><nd ref="10"/>
		    <tag k="highway" v="residential"/>
		  </way>
		  <way id="13">
		    <nd ref="11"/><nd ref="12"/>
		    <tag k="railway" v="rail"/>
		  </way>
		  <way id="14">
		    <nd ref="18"/><nd ref="19"/><nd ref="20"/><nd ref="21"/><nd ref="18"/>
		    <tag k="natural" v="water"/>
		  </way>
		  <way id="15">
		    <nd ref="24"/><nd ref="25"/><nd ref="26"/><nd ref="27"/><nd ref="24"/>
		    <tag k="landuse" v="residential"/>
		  </way>
		  <way id="16">
		    <nd ref="28"/><nd ref="29"/><nd ref="43"/><nd ref="28"/>
		    <tag k="leisure" v="park"/>
		  </way>
		  <way id="17">
		    <nd ref="30"/><nd ref="31"/><nd ref="32"/><nd ref="33"/><nd ref="30"/>
		    <tag k="landuse" v="forest"/>
		  </way>
		  <way id="18">
		    <nd ref="34"/><nd ref="35"/>
		    <tag k="barrier" v="fence"/>
		    <tag k="height" v="2"/>
		  </way>
		  <way id="19">
		    <nd ref="36"/><nd ref="37"/>
		    <tag k="power" v="line"/>
		    <tag k="height" v="12"/>
		  </way>
		  <way id="20">
		    <nd ref="38"/><nd ref="39"/>
		    <tag k="boundary" v="administrative"/>
		  </way>
		  <way id="21">
		    <nd ref="40"/><nd ref="41"/>
		    <tag k="highway" v="footway"/>
		    <tag k="indoor" v="passage"/>
		  </way>
		  <way id="22">
		    <nd ref="42"/><nd ref="42"/>
		    <tag k="building" v="yes"/>
		  </way>
		  <way id="23">
		    <nd ref="49"/><nd ref="50"/>
		    <tag k="building" v="yes"/>
		    <tag k="building:levels" v="3"/>
		  </way>
		  <way id="24">
		    <nd ref="58"/><nd ref="59"/>
		    <tag k="highway" v="service"/>
		  </way>
		  <way id="25">
		    <nd ref="61"/><nd ref="62"/>
		    <tag k="building" v="yes"/>
		    <tag k="height" v="8"/>
		  </way>
		  <way id="26">
		    <nd ref="54"/><nd ref="55"/>
		    <tag k="barrier" v="wall"/>
		  </way>
		  <way id="27">
		    <nd ref="56"/><nd ref="57"/>
		    <tag k="waterway" v="stream"/>
		  </way>
		  <way id="28">
		    <nd ref="44"/><nd ref="45"/><nd ref="46"/><nd ref="47"/><nd ref="48"/><nd ref="44"/>
		    <tag k="area:highway" v="pedestrian"/>
		  </way>
		  <way id="29">
		    <nd ref="13"/><nd ref="14"/>
		    <tag k="building" v="yes"/>
		    <tag k="height" v="9"/>
		  </way>
		  <node id="30" lat="46.4722" lon="30.7215">
		    <tag k="natural" v="tree"/>
		  </node>
		  <node id="31" lat="46.4726" lon="30.7225">
		    <tag k="amenity" v="cafe"/>
		  </node>
		  <node id="32" lat="46.4724" lon="30.7216">
		    <tag k="barrier" v="bollard"/>
		  </node>
		  <node id="33" lat="46.4722" lon="30.7216">
		    <tag k="highway" v="traffic_signals"/>
		  </node>
		  <node id="34" lat="46.4728" lon="30.7218">
		    <tag k="addr:housenumber" v="7"/>
		  </node>
		  <relation id="100">
		    <member type="way" ref="12" role=""/>
		    <tag k="type" v="route"/>
		    <tag k="route" v="bus"/>
		  </relation>
		  <relation id="101">
		    <member type="way" ref="13" role=""/>
		    <tag k="type" v="restriction"/>
		    <tag k="restriction" v="no_right_turn"/>
		  </relation>
		  <relation id="102">
		    <member type="way" ref="16" role=""/>
		    <tag k="type" v="multipolygon"/>
		    <tag k="building" v="yes"/>
		    <tag k="height" v="7"/>
		  </relation>
		  <relation id="103">
		    <member type="way" ref="23" role=""/>
		    <tag k="type" v="multipolygon"/>
		    <tag k="building" v="yes"/>
		    <tag k="building:levels" v="2"/>
		  </relation>
		</osm>
		""";

	/// <summary>Creates a rectangular building in local metres (X east, Z north) with its convex parts.</summary>
	public static PlacedBuilding Building(
		double minX,
		double minZ,
		double maxX,
		double maxZ,
		double height = 10,
		double minHeight = 0,
		long id = 1)
	{
		var footprint = new Polygon(new[]
		{
			new Vec3(minX, 0, minZ),
			new Vec3(maxX, 0, minZ),
			new Vec3(maxX, 0, maxZ),
			new Vec3(minX, 0, maxZ)
		}).EnsureCcw();
		var source = new OsmBuilding(id, new long[] { 1, 2, 3, 4 }, height, minHeight, 0, false);
		return new PlacedBuilding(source, footprint, ConvexPartitioner.Partition(footprint));
	}

	public static MapLayout Layout(params PlacedBuilding[] buildings)
	{
		return new MapLayout(buildings, Array.Empty<PlacedRoad>(), Array.Empty<PlacedVegetation>(), Array.Empty<string>(), 0, 0, 0);
	}

	public static MapLayout SimpleLayout(double minX = 0, double minZ = 0, double maxX = 10, double maxZ = 10, double height = 10, double minHeight = 0)
	{
		return Layout(Building(minX, minZ, maxX, maxZ, height, minHeight));
	}

	public static (int ExitCode, string Stdout, string Stderr) RunCli(params string[] args)
	{
		using var stdout = new StringWriter();
		using var stderr = new StringWriter();
		int exitCode = Program.Run(args, stdout, stderr);
		return (exitCode, stdout.ToString(), stderr.ToString());
	}
}

internal sealed class TempDirectory : IDisposable
{
	public TempDirectory()
	{
		Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "osm2valvemaps-tests", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path);
	}

	public string Path { get; }

	public string File(string name) => System.IO.Path.Combine(Path, name);

	public void Dispose()
	{
		try
		{
			if (Directory.Exists(Path))
				Directory.Delete(Path, recursive: true);
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}
}
