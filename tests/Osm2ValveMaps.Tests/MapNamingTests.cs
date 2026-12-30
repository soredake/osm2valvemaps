using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

/// <summary>
/// Map names must survive the trip to the engine's <c>+map</c> command, which only accepts ASCII
/// letters, digits, underscore and hyphen, so non-Latin place names are transliterated.
/// </summary>
public class MapNamingTests
{
	// Odessa, used for the coordinate fallback.
	private static readonly GeoBounds Odessa = new(46.42, 46.55, 30.65, 30.80);

	[Theory]
	[InlineData("building")]
	[InlineData("ny_manhattan1")]
	[InlineData("test-map")]
	[InlineData("Kyiv")]
	[InlineData("d1_canals_01")]
	public void ToMapName_KeepsUsableNamesUnchanged(string name)
	{
		Assert.Equal(name, MapNaming.ToMapName(name, Odessa));
	}

	[Theory]
	// "Vodogray parfumiv", the Ukrainian name from the failing launch.
	[InlineData("\u0412\u043e\u0434\u043e\u0433\u0440\u0430\u0439 \u043f\u0430\u0440\u0444\u0443\u043c\u0456\u0432", "Vodogray_parfumiv")]
	// "Vodoprovay parfumia", exercising the Ukrainian letters і and ю.
	[InlineData("\u0412\u043e\u0434\u043e\u043f\u0440\u043e\u0432\u0430\u0439 \u043f\u0430\u0440\u0444\u044e\u043c\u0456\u0430", "Vodoprovay_parfyumia")]
	// A decomposed NFD name (Kyiv with і + combining diaeresis) composes before folding, so the
	// combining mark does not become a separator.
	[InlineData("\u041a\u0438\u0456\u0308\u0432", "Kiyiv")]
	// Odesa.
	[InlineData("\u041e\u0434\u0435\u0441\u0430", "Odesa")]
	// Shchelkovo: an uppercase digraph capitalises once, not letter by letter.
	[InlineData("\u0429\u0435\u043b\u043a\u043e\u0432\u043e", "Shchelkovo")]
	// Moskva.
	[InlineData("\u041c\u043e\u0441\u043a\u0432\u0430", "Moskva")]
	// The Ukrainian i (U+0456) and short u (U+0439) keep their own romanisation instead of
	// decomposing to the Russian letter.
	[InlineData("\u0406\u043b\u043b\u044f", "Illya")]
	// Thiva, in Greek.
	[InlineData("\u0398\u03ae\u03b2\u03b1", "Thiba")]
	public void ToMapName_TransliteratesNonLatinNames(string name, string expected)
	{
		string actual = MapNaming.ToMapName(name, Odessa);

		Assert.Equal(expected, actual);
		Assert.True(MapNaming.IsMapSafe(actual));
	}

	[Theory]
	[InlineData("Z\u00fcrich", "Zurich")]
	[InlineData("Krak\u00f3w", "Krakow")]
	[InlineData("\u010cesk\u00e9 Bud\u011bjovice", "Ceske_Budejovice")]
	[InlineData("C\u00f8benhavn", "Cobenhavn")]
	[InlineData("\u00d0\u00e6g\u00f3", "Daego")]
	public void ToMapName_FoldsLatinLettersWithoutDecomposition(string name, string expected)
	{
		Assert.Equal(expected, MapNaming.ToMapName(name, Odessa));
	}

	[Theory]
	[InlineData("Kiev/2024", "Kiev_2024")]
	[InlineData("New York!", "New_York")]
	[InlineData("  padded  name  ", "padded_name")]
	[InlineData("St-Germain-en-Laye", "St-Germain-en-Laye")]
	public void ToMapName_CollapsesSeparators(string name, string expected)
	{
		Assert.Equal(expected, MapNaming.ToMapName(name, Odessa));
	}

	[Theory]
	// Beijing: no Latin romanisation is available, so the area coordinates name the map.
	[InlineData("\u5317\u4eac")]
	// Only punctuation survives as nothing.
	[InlineData("\u2014 \u2014 \u2014")]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData(null)]
	public void ToMapName_FallsBackToCoordinates(string? name)
	{
		Assert.Equal("map_n46485_e30725", MapNaming.ToMapName(name, Odessa));
	}

	[Fact]
	public void ToMapName_FallsBackToDefaultNameWithoutBounds()
	{
		Assert.Equal(MapNaming.DefaultName, MapNaming.ToMapName("\u5317\u4eac"));
		Assert.Equal(MapNaming.DefaultName, MapNaming.ToMapName(null));
	}

	[Fact]
	public void ToMapName_UsesWestAndSouthHemispheres()
	{
		var santiago = new GeoBounds(-33.90, -33.80, -70.10, -70.00);

		Assert.Equal("map_s33850_w70050", MapNaming.ToMapName("\u0633\u0646\u062a\u064a\u0627\u063a\u0648", santiago));
	}

	[Fact]
	public void ToMapName_TruncatesAnExpandedName()
	{
		string name = string.Concat(Enumerable.Repeat("\u0449", 40));

		string actual = MapNaming.ToMapName(name, Odessa);

		Assert.Equal(MapNaming.MaximumNameLength, actual.Length);
		Assert.True(MapNaming.IsMapSafe(actual));
	}

	[Theory]
	[InlineData("building", true)]
	[InlineData("test-map_01", true)]
	[InlineData("bad map", false)]
	[InlineData("\u041e\u0434\u0435\u0441\u0430", false)]
	[InlineData("", false)]
	[InlineData(null, false)]
	public void IsMapSafe_AcceptsOnlyLaunchableNames(string? name, bool expected)
	{
		Assert.Equal(expected, MapNaming.IsMapSafe(name));
	}

	[Fact]
	public void MapExporter_WritesSourceNameCommentWhenTransliterated()
	{
		using var temp = new TempDirectory();
		string path = temp.File("Odesa.map");
		MapLayout layout = TestHelpers.SimpleLayout(height: 10, minHeight: 4);
		var options = new MapOptions
		{
			Target = MapTarget.Hl1,
			SourceDisplayName = "\u041e\u0434\u0435\u0441\u044c\u043a\u0430 \u0433\u0443\u0431\u0435\u0440\u043d\u0456\u044f"
		};

		MapExporter.Export(path, layout, options);

		string map = File.ReadAllText(path);
		Assert.StartsWith("// Game: Half-Life\n// Format: Valve\n// Name: \u041e\u0434\u0435\u0441\u044c\u043a\u0430 \u0433\u0443\u0431\u0435\u0440\u043d\u0456\u044f\n", map);
	}

	[Fact]
	public void MapExporter_OmitsSourceNameCommentWhenUnset()
	{
		using var temp = new TempDirectory();
		string path = temp.File("plain.map");
		MapLayout layout = TestHelpers.SimpleLayout(height: 10, minHeight: 4);

		MapExporter.Export(path, layout, new MapOptions { Target = MapTarget.Hl1 });

		Assert.StartsWith("// Game: Half-Life\n// Format: Valve\n\n{", File.ReadAllText(path));
	}

	[Fact]
	public void ObjExporter_WritesSourceNameCommentWhenTransliterated()
	{
		using var temp = new TempDirectory();
		string path = temp.File("Odesa.obj");
		MapLayout layout = TestHelpers.SimpleLayout(height: 10, minHeight: 4);
		var options = new MapOptions { Target = MapTarget.Hl1, SourceDisplayName = "\u041e\u0434\u0435\u0441\u0430" };

		ObjExporter.Export(path, layout, options);

		string obj = File.ReadAllText(path);
		Assert.StartsWith("# Name: \u041e\u0434\u0435\u0441\u0430\nmtllib Odesa.mtl\n", obj);
	}

	[Fact]
	public void SourceNameComment_ReplacesControlCharactersAndIgnoresBlankNames()
	{
		Assert.Equal("// Name: a b\n", ExportHelpers.SourceNameComment("a\u0000b", "// Name: "));
		Assert.Null(ExportHelpers.SourceNameComment("   ", "// Name: "));
		Assert.Null(ExportHelpers.SourceNameComment(null, "// Name: "));
	}

	[Fact]
	public void MapOptions_CloneKeepsSourceDisplayName()
	{
		var options = new MapOptions { SourceDisplayName = "\u041e\u0434\u0435\u0441\u0430" };

		Assert.Equal("\u041e\u0434\u0435\u0441\u0430", options.Clone().SourceDisplayName);
	}
}
