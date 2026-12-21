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
		  </way>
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
		return new MapLayout(buildings, Array.Empty<string>(), 0);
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
