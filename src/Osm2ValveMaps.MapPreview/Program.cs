using System.Globalization;
using System.Text;

using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.MapPreview;

/// <summary>
/// Draws a .map from above to a PNG, so a tile can be reviewed without launching the game.
/// Every brush is filled with the colour of its top face and painted from low to high.
/// </summary>
internal static class Program
{
	private const int Supersample = 2;
	private const int Margin = 8;
	private static readonly Rgb Background = new(24, 30, 40);

	private static int Main(string[] args)
	{
		Console.OutputEncoding = Encoding.UTF8;
		if (args.Length == 0 || args.Any(arg => arg is "--help" or "-h" or "/?"))
		{
			PrintHelp(Console.Out);
			return args.Length == 0 ? 1 : 0;
		}

		string? path = null;
		string? output = null;
		int width = 1600;
		for (int i = 0; i < args.Length; i++)
		{
			switch (args[i])
			{
				case "--out":
				case "-o":
					if (++i >= args.Length)
						return Fail("--out needs a path");
					output = args[i];
					break;
				case "--width":
					if (++i >= args.Length || !int.TryParse(args[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out width) || width < 64)
						return Fail("--width needs a pixel count of at least 64");
					break;
				default:
					if (args[i].StartsWith('-'))
						return Fail($"unknown option {args[i]}");
					if (path is not null)
						return Fail("give one .map file");
					path = args[i];
					break;
			}
		}

		if (path is null)
			return Fail("give a .map file");
		if (!File.Exists(path))
			return Fail($"file not found: {path}");

		output ??= Path.ChangeExtension(path, ".png");
		string[] lines = File.ReadAllLines(path);
		IReadOnlyList<MapBrush> brushes = MapBrushGeometry.ReadWorldBrushes(lines);
		if (brushes.Count == 0)
			return Fail("no world brushes found; is this a Valve 220 .map?");

		List<MapBrush> drawn = brushes.Where(brush => !IsSky(brush)).ToList();
		if (drawn.Count == 0)
			return Fail("every brush is sky; nothing to draw");

		// A Valve 220 .map is Z-up like Quake: X is east, Y is north and Z is height.
		double minX = drawn.Min(brush => brush.Min.X);
		double maxX = drawn.Max(brush => brush.Max.X);
		double minY = drawn.Min(brush => brush.Min.Y);
		double maxY = drawn.Max(brush => brush.Max.Y);
		double worldWidth = Math.Max(maxX - minX, 1e-6);
		double worldDepth = Math.Max(maxY - minY, 1e-6);

		int inner = width * Supersample;
		double scale = (inner - (2.0 * Margin * Supersample)) / worldWidth;
		int height = (int)Math.Ceiling((worldDepth * scale) + (2.0 * Margin * Supersample));
		if (height < 1 || height > 20000)
			return Fail("the map is too wide or too tall for one image; split it or use a bigger --width");

		var canvas = new Canvas(inner, height, Background);
		var legend = new Dictionary<string, Rgb>(StringComparer.OrdinalIgnoreCase);
		int skipped = 0;
		// Low first, so a taller shape covers what it stands on.
		foreach (MapBrush brush in drawn.OrderBy(TopHeight))
		{
			if (!TryTopPolygon(brush, out Vec3[] polygon, out string texture))
			{
				skipped++;
				continue;
			}

			if (!legend.TryGetValue(texture, out Rgb colour))
			{
				colour = ColourFor(texture);
				legend[texture] = colour;
			}

			Vec3[] pixels = polygon
				.Select(vertex => new Vec3(
					((vertex.X - minX) * scale) + (Margin * Supersample),
					((maxY - vertex.Y) * scale) + (Margin * Supersample),
					0))
				.ToArray();
			canvas.FillPolygon(pixels, colour);
			canvas.StrokePolygon(pixels, colour.Darken(0.72));
		}

		byte[] png = canvas.ToPng(Supersample);
		File.WriteAllBytes(output, png);

		Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
			$"{Path.GetFileName(path)}: {drawn.Count} brushes, {drawn.Count - skipped} drawn, {skipped} without a top face"));
		Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
			$"world {maxX - minX:N0} x {maxY - minY:N0} units, image {width} x {height / Supersample} px"));
		Console.WriteLine($"png: {output}");
		foreach ((string texture, Rgb colour) in legend.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
			Console.WriteLine($"  {texture,-16} #{colour.R:X2}{colour.G:X2}{colour.B:X2}");
		return 0;
	}

	private static bool IsSky(MapBrush brush) =>
		brush.FaceTextures.Any(texture => texture.Contains("SKY", StringComparison.OrdinalIgnoreCase));

	/// <summary>Height of the brush, used only to order the painting.</summary>
	private static double TopHeight(MapBrush brush) => brush.Max.Z;

	private static bool TryTopPolygon(MapBrush brush, out Vec3[] polygon, out string texture)
	{
		polygon = [];
		texture = string.Empty;
		int best = -1;
		for (int i = 0; i < brush.Planes.Count; i++)
			if (brush.Planes[i].Normal.Z > 0.5 && (best < 0 || brush.Planes[i].Normal.Z > brush.Planes[best].Normal.Z))
				best = i;
		if (best < 0)
			return false;

		MapPlane plane = brush.Planes[best];
		Vec3[] corners = brush.Vertices.Where(vertex => Math.Abs(plane.SideOf(vertex)) <= MapBrushGeometry.Epsilon).ToArray();
		if (corners.Length < 3)
			return false;

		texture = brush.FaceTextures[best];
		// Convex polygon: sort the corners around their centre so the outline does not cross itself.
		double cx = corners.Average(vertex => vertex.X);
		double cy = corners.Average(vertex => vertex.Y);
		polygon = corners
			.OrderBy(vertex => Math.Atan2(vertex.Y - cy, vertex.X - cx))
			.ToArray();
		return true;
	}

	private static Rgb ColourFor(string texture) => texture.ToUpperInvariant() switch
	{
		"OUT_ROOF4" => new Rgb(158, 74, 62),
		"OUT_WALL1A" => new Rgb(186, 181, 174),
		"OUT_WALL8" => new Rgb(150, 150, 140),
		"C1A0_LABFLRB" => new Rgb(118, 128, 148),
		"OUT_GRAVEL" => new Rgb(150, 140, 108),
		"OUT_PAVE2" => new Rgb(92, 96, 104),
		"OUT_PAVE1" => new Rgb(222, 198, 62),
		"OUT_GALV1" => new Rgb(176, 178, 196),
		"OUT_SHRB1" => new Rgb(64, 140, 72),
		"TRRM_WOOD" => new Rgb(118, 88, 58),
		"OUT_GRND1" => new Rgb(84, 122, 64),
		_ => FromHash(texture),
	};

	private static Rgb FromHash(string texture)
	{
		int hash = 0;
		foreach (char letter in texture)
			hash = (hash * 31) + letter;
		double hue = Math.Abs(hash % 360) / 360.0;
		return Rgb.FromHue(hue);
	}

	private static int Fail(string message)
	{
		Console.Error.WriteLine($"mappreview: {message}");
		return 1;
	}

	private static void PrintHelp(TextWriter writer)
	{
		writer.WriteLine("usage: mappreview <file.map> [--out <image.png>] [--width <pixels>]");
		writer.WriteLine();
		writer.WriteLine("Draws the world brushes of a Valve 220 .map from above into a PNG.");
		writer.WriteLine("Each brush is filled with the colour of the texture on its top face,");
		writer.WriteLine("and taller brushes are painted last so they cover what is under them.");
		writer.WriteLine("Sky brushes are left out, so the image frames the map, not the shell.");
		writer.WriteLine();
		writer.WriteLine("  --out, -o   output image path (default: the .map path with .png)");
		writer.WriteLine("  --width     image width in pixels, default 1600");
	}

	/// <summary>8-bit RGB image with a tiny scanline filler and a stored-deflate PNG writer.</summary>
	private sealed class Canvas
	{
		private readonly int _width;
		private readonly int _height;
		private readonly byte[] _pixels;

		public Canvas(int width, int height, Rgb background)
		{
			_width = width;
			_height = height;
			_pixels = new byte[width * height * 3];
			for (int i = 0; i < _pixels.Length; i += 3)
			{
				_pixels[i] = background.R;
				_pixels[i + 1] = background.G;
				_pixels[i + 2] = background.B;
			}
		}

		public void FillPolygon(Vec3[] polygon, Rgb colour)
		{
			if (polygon.Length < 3)
				return;

			double top = polygon.Min(point => point.Y);
			double bottom = polygon.Max(point => point.Y);
			int firstRow = Math.Max(0, (int)Math.Floor(top));
			int lastRow = Math.Min(_height - 1, (int)Math.Ceiling(bottom));
			var crossings = new List<double>();
			for (int row = firstRow; row <= lastRow; row++)
			{
				double y = row + 0.5;
				crossings.Clear();
				for (int i = 0; i < polygon.Length; i++)
				{
					Vec3 a = polygon[i];
					Vec3 b = polygon[(i + 1) % polygon.Length];
					if ((a.Y <= y) == (b.Y <= y))
						continue;
					crossings.Add(a.X + ((y - a.Y) / (b.Y - a.Y) * (b.X - a.X)));
				}

				if (crossings.Count < 2)
					continue;
				crossings.Sort();
				for (int i = 0; i + 1 < crossings.Count; i += 2)
				{
					int from = Math.Max(0, (int)Math.Ceiling(crossings[i] - 0.5));
					int to = Math.Min(_width - 1, (int)Math.Floor(crossings[i + 1] - 0.5));
					for (int x = from; x <= to; x++)
						Set(x, row, colour);
				}
			}
		}

		public void StrokePolygon(Vec3[] polygon, Rgb colour)
		{
			for (int i = 0; i < polygon.Length; i++)
				StrokeLine(polygon[i], polygon[(i + 1) % polygon.Length], colour);
		}

		private void StrokeLine(Vec3 a, Vec3 b, Rgb colour)
		{
			int steps = (int)Math.Ceiling(Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)));
			if (steps <= 0)
				return;
			for (int step = 0; step <= steps; step++)
			{
				double t = (double)step / steps;
				int x = (int)Math.Round(a.X + ((b.X - a.X) * t));
				int y = (int)Math.Round(a.Y + ((b.Y - a.Y) * t));
				if (x >= 0 && x < _width && y >= 0 && y < _height)
					Set(x, y, colour);
			}
		}

		private void Set(int x, int y, Rgb colour)
		{
			int offset = ((y * _width) + x) * 3;
			_pixels[offset] = colour.R;
			_pixels[offset + 1] = colour.G;
			_pixels[offset + 2] = colour.B;
		}

		public byte[] ToPng(int downsample)
		{
			int width = _width / downsample;
			int height = _height / downsample;
			var raw = new byte[((width * 3) + 1) * height];
			int target = 0;
			for (int y = 0; y < height; y++)
			{
				raw[target++] = 0; // no PNG filter
				for (int x = 0; x < width; x++)
				{
					int red = 0;
					int green = 0;
					int blue = 0;
					for (int dy = 0; dy < downsample; dy++)
					{
						int source = ((((y * downsample) + dy) * _width) + (x * downsample)) * 3;
						for (int dx = 0; dx < downsample; dx++)
						{
							red += _pixels[source];
							green += _pixels[source + 1];
							blue += _pixels[source + 2];
							source += 3;
						}
					}

					int count = downsample * downsample;
					raw[target++] = (byte)(red / count);
					raw[target++] = (byte)(green / count);
					raw[target++] = (byte)(blue / count);
				}
			}

			return Png.Encode(width, height, raw);
		}
	}

	private readonly record struct Rgb(byte R, byte G, byte B)
	{
		public Rgb Darken(double factor) => new((byte)(R * factor), (byte)(G * factor), (byte)(B * factor));

		public static Rgb FromHue(double hue)
		{
			// Simple, readable colours: fixed saturation and value, hue from the name.
			double h = (hue - Math.Floor(hue)) * 6.0;
			double x = 1.0 - Math.Abs((h % 2.0) - 1.0);
			(double r, double g, double b) = (int)h switch
			{
				0 => (1.0, x, 0.0),
				1 => (x, 1.0, 0.0),
				2 => (0.0, 1.0, x),
				3 => (0.0, x, 1.0),
				4 => (x, 0.0, 1.0),
				_ => (1.0, 0.0, x),
			};
			const double low = 0.35;
			const double span = 0.5;
			return new Rgb((byte)((low + (r * span)) * 255), (byte)((low + (g * span)) * 255), (byte)((low + (b * span)) * 255));
		}
	}

	/// <summary>Minimal PNG writer: 8-bit RGB, one IDAT chunk with stored deflate blocks.</summary>
	private static class Png
	{
		private static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
		private static readonly uint[] CrcTable = BuildCrcTable();

		public static byte[] Encode(int width, int height, byte[] raw)
		{
			using var stream = new MemoryStream();
			stream.Write(Signature);
			var header = new byte[13];
			WriteBigEndian(header, 0, (uint)width);
			WriteBigEndian(header, 4, (uint)height);
			header[8] = 8; // bit depth
			header[9] = 2; // colour type: truecolour
			WriteChunk(stream, "IHDR", header);
			WriteChunk(stream, "IDAT", Compress(raw));
			WriteChunk(stream, "IEND", []);
			return stream.ToArray();
		}

		private static byte[] Compress(byte[] raw)
		{
			using var stream = new MemoryStream();
			stream.WriteByte(0x78); // zlib, default window
			stream.WriteByte(0x01); // no preset dictionary, fastest
			int offset = 0;
			do
			{
				int length = Math.Min(65535, raw.Length - offset);
				bool last = offset + length >= raw.Length;
				stream.WriteByte((byte)(last ? 1 : 0));
				stream.WriteByte((byte)(length & 0xFF));
				stream.WriteByte((byte)(length >> 8));
				stream.WriteByte((byte)(~length & 0xFF));
				stream.WriteByte((byte)((~length >> 8) & 0xFF));
				stream.Write(raw, offset, length);
				offset += length;
			}
			while (offset < raw.Length);

			uint a = 1;
			uint b = 0;
			foreach (byte value in raw)
			{
				a = (a + value) % 65521;
				b = (b + a) % 65521;
			}

			WriteBigEndian(stream, (b << 16) | a);
			return stream.ToArray();
		}

		private static void WriteChunk(Stream stream, string type, byte[] data)
		{
			var length = new byte[4];
			WriteBigEndian(length, 0, (uint)data.Length);
			stream.Write(length);
			byte[] typeBytes = Encoding.ASCII.GetBytes(type);
			stream.Write(typeBytes);
			stream.Write(data);
			uint crc = 0xFFFFFFFF;
			crc = UpdateCrc(crc, typeBytes);
			crc = UpdateCrc(crc, data);
			var crcBytes = new byte[4];
			WriteBigEndian(crcBytes, 0, crc ^ 0xFFFFFFFF);
			stream.Write(crcBytes);
		}

		private static uint UpdateCrc(uint crc, byte[] data)
		{
			foreach (byte value in data)
				crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
			return crc;
		}

		private static uint[] BuildCrcTable()
		{
			var table = new uint[256];
			for (uint i = 0; i < 256; i++)
			{
				uint value = i;
				for (int bit = 0; bit < 8; bit++)
					value = (value & 1) == 1 ? 0xEDB88320 ^ (value >> 1) : value >> 1;
				table[i] = value;
			}

			return table;
		}

		private static void WriteBigEndian(byte[] buffer, int offset, uint value)
		{
			buffer[offset] = (byte)(value >> 24);
			buffer[offset + 1] = (byte)(value >> 16);
			buffer[offset + 2] = (byte)(value >> 8);
			buffer[offset + 3] = (byte)value;
		}

		private static void WriteBigEndian(Stream stream, uint value)
		{
			stream.WriteByte((byte)(value >> 24));
			stream.WriteByte((byte)(value >> 16));
			stream.WriteByte((byte)(value >> 8));
			stream.WriteByte((byte)value);
		}
	}
}
