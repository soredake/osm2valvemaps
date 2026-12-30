using System.Globalization;
using System.Text;

namespace Osm2ValveMaps.Core;

/// <summary>
/// Derives the name an exported map is written under. The engines resolve <c>+map &lt;name&gt;</c>
/// against the file on disk and accept only ASCII letters, digits, underscore and hyphen, so a
/// non-Latin place name must be folded before any output file is written.
/// </summary>
public static class MapNaming
{
	/// <summary>Transliteration multiplies the length of a name, so the result is capped to keep the
	/// generated file name comfortably inside filesystem limits.</summary>
	public const int MaximumNameLength = 64;

	/// <summary>Used when nothing survives folding and no coordinates are available.</summary>
	public const string DefaultName = "map";

	private const char Separator = '_';

	// Codepoints are written as escapes so the table cannot be silently altered by an encoding or
	// normalisation pass in an editor or source pipeline.
	//
	// Latin letters with no canonical decomposition, then Cyrillic (Russian, Ukrainian,
	// Belarusian, Serbian, Macedonian) and Greek. Multi-letter values follow the common
	// romanisation schemes; the hard and soft signs fold to nothing. Scripts with no Latin
	// romanisation (CJK, Arabic, Hebrew, Thai) are deliberately absent and are dropped instead.
	// Letters that do decompose under FormD (U+00E9, U+0450) need no entry.
	private static readonly (char Letter, string Ascii)[] Transliterations =
	[
		('\u0111', "d"), ('\u0127', "h"), ('\u0131', "i"), ('\u0142', "l"), ('\u0140', "l"),
		('\u014b', "n"), ('\u00f8', "o"), ('\u0153', "oe"), ('\u00e6', "ae"), ('\u00df', "ss"),
		('\u00fe', "th"), ('\u00f0', "d"), ('\u0133', "ij"), ('\u0167', "t"), ('\u017f', "s"),

		('\u0430', "a"), ('\u0431', "b"), ('\u0432', "v"), ('\u0433', "g"), ('\u0434', "d"),
		('\u0435', "e"), ('\u0451', "yo"), ('\u0436', "zh"), ('\u0437', "z"), ('\u0438', "i"),
		('\u0439', "y"), ('\u043a', "k"), ('\u043b', "l"), ('\u043c', "m"), ('\u043d', "n"),
		('\u043e', "o"), ('\u043f', "p"), ('\u0440', "r"), ('\u0441', "s"), ('\u0442', "t"),
		('\u0443', "u"), ('\u0444', "f"), ('\u0445', "kh"), ('\u0446', "ts"), ('\u0447', "ch"),
		('\u0448', "sh"), ('\u0449', "shch"), ('\u044a', ""), ('\u044b', "y"), ('\u044c', ""),
		('\u044d', "e"), ('\u044e', "yu"), ('\u044f', "ya"),
		('\u0456', "i"), ('\u0457', "yi"), ('\u0454', "ye"), ('\u0491', "g"), ('\u045e', "w"),
		('\u045f', "dz"), ('\u0455', "dz"), ('\u0458', "j"), ('\u0459', "lj"), ('\u045a', "nj"),
		('\u045b', "c"), ('\u0452', "dj"), ('\u0463', "ie"), ('\u046b', "o"),

		('\u03b1', "a"), ('\u03b2', "b"), ('\u03b3', "g"), ('\u03b4', "d"), ('\u03b5', "e"),
		('\u03b6', "z"), ('\u03b7', "i"), ('\u03b8', "th"), ('\u03b9', "i"), ('\u03ba', "k"),
		('\u03bb', "l"), ('\u03bc', "m"), ('\u03bd', "n"), ('\u03be', "x"), ('\u03bf', "o"),
		('\u03c0', "p"), ('\u03c1', "r"), ('\u03c3', "s"), ('\u03c2', "s"), ('\u03c4', "t"),
		('\u03c5', "y"), ('\u03c6', "f"), ('\u03c7', "ch"), ('\u03c8', "ps"), ('\u03c9', "o"),
	];

	private static readonly Dictionary<char, string> Transliterable = BuildTable();

	/// <summary>True when the name can reach the game's <c>+map</c> command unchanged.</summary>
	public static bool IsMapSafe(string? name)
	{
		if (string.IsNullOrEmpty(name))
			return false;
		foreach (char c in name)
		{
			if (!IsMapChar(c))
				return false;
		}
		return true;
	}

	/// <summary>
	/// Returns <paramref name="suggestedName"/> when it is already usable, otherwise its ASCII
	/// transliteration. A name that leaves nothing behind becomes <c>map_&lt;lat&gt;_&lt;lon&gt;</c>
	/// from the centre of <paramref name="fallbackBounds"/>, or <see cref="DefaultName"/>.
	/// </summary>
	public static string ToMapName(string? suggestedName, GeoBounds? fallbackBounds = null)
	{
		string trimmed = (suggestedName ?? string.Empty).Trim();
		if (IsMapSafe(trimmed))
			return trimmed;

		string folded = Fold(trimmed);
		if (folded.Length > 0)
			return folded;

		if (fallbackBounds is GeoBounds bounds && bounds.IsValid)
			return string.Create(CultureInfo.InvariantCulture,
				$"{DefaultName}{Separator}{Hemisphere(bounds.CenterLat, 'n', 's')}{Separator}{Hemisphere(bounds.CenterLon, 'e', 'w')}");

		return DefaultName;
	}

	private static Dictionary<char, string> BuildTable()
	{
		var table = new Dictionary<char, string>(Transliterations.Length);
		foreach ((char letter, string ascii) in Transliterations)
			table[letter] = ascii;
		return table;
	}

	private static string Fold(string value)
	{
		// Compose first so a decomposed letter (for example Cyrillic и + combining breve on
		// filesystems that store NFD names) reaches the table as the single letter й.
		value = value.Normalize(NormalizationForm.FormC);
		var builder = new StringBuilder(value.Length);
		bool pendingSeparator = false;
		foreach (char c in value)
		{
			if (IsMapChar(c))
			{
				Append(builder, ref pendingSeparator, c);
				continue;
			}

			// A combining mark left over after composition belongs to the previous letter; it
			// must not introduce a separator.
			if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
				continue;

			// The table is consulted before decomposing, because FormD splits letters that have
			// their own romanisation into a base letter plus a combining mark (U+0439 becomes
			// U+0438 U+0306, which would fold to "i" instead of "y").
			if (TryTransliterate(c, out string replacement))
			{
				// A letter that folds to nothing must not consume a pending separator.
				if (replacement.Length > 0)
					Append(builder, ref pendingSeparator, replacement);
				continue;
			}

			if (TryStripAccents(c, out string stripped))
			{
				Append(builder, ref pendingSeparator, stripped);
				continue;
			}

			pendingSeparator = true;
		}

		string folded = builder.ToString();
		if (folded.Length > MaximumNameLength)
			folded = folded[..MaximumNameLength].TrimEnd(Separator);
		return folded;
	}

	/// <summary>
	/// Folds an accented letter that has no table entry, such as U+00E9 or U+0450, to its base
	/// letter by dropping the combining marks FormD separates from it.
	/// </summary>
	private static bool TryStripAccents(char c, out string stripped)
	{
		var builder = new StringBuilder(2);
		foreach (char part in c.ToString().Normalize(NormalizationForm.FormD))
		{
			if (CharUnicodeInfo.GetUnicodeCategory(part) != UnicodeCategory.NonSpacingMark)
				builder.Append(part);
		}

		stripped = builder.ToString();
		if (stripped.Length == 0)
			return false;

		// A Latin accented letter already lands on an ASCII base letter. A Greek or Cyrillic
		// accented letter decomposes to a non-Latin base (Greek eta with tonos becomes eta), so
		// that base still has to go through the transliteration table.
		var folded = new StringBuilder(stripped.Length);
		foreach (char part in stripped)
		{
			if (IsMapChar(part))
				folded.Append(part);
			else if (TryTransliterate(part, out string replacement))
				folded.Append(replacement);
			else
			{
				stripped = string.Empty;
				return false;
			}
		}

		stripped = folded.ToString();
		return stripped.Length > 0;
	}

	private static void Append(StringBuilder builder, ref bool pendingSeparator, string text)
	{
		if (pendingSeparator && builder.Length > 0)
			builder.Append(Separator);
		pendingSeparator = false;
		builder.Append(text);
	}

	private static void Append(StringBuilder builder, ref bool pendingSeparator, char text)
	{
		if (pendingSeparator && builder.Length > 0)
			builder.Append(Separator);
		pendingSeparator = false;
		builder.Append(text);
	}

	private static bool TryTransliterate(char c, out string replacement)
	{
		replacement = string.Empty;
		if (!Transliterable.TryGetValue(c, out string? value))
		{
			char lower = char.ToLowerInvariant(c);
			if (lower == c || !Transliterable.TryGetValue(lower, out value))
				return false;
		}

		// Only the first letter is capitalised, so a digraph keeps its reading: uppercase SHCHA
		// folds to "Shcha" rather than "SHCHa".
		replacement = char.IsUpper(c) ? Capitalize(value) : value;
		return true;
	}

	private static string Capitalize(string value) =>
		value.Length == 0 ? value : char.ToUpperInvariant(value[0]) + value[1..];

	private static bool IsMapChar(char c) =>
		(c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-';

	/// <summary>
	/// Absolute milli-degrees with a hemisphere letter, so a generated name identifies the area to
	/// within a kilometre without a sign that reads as a hyphen in a file name.
	/// </summary>
	private static string Hemisphere(double degrees, char positive, char negative)
	{
		double clamped = Math.Clamp(degrees, -180.0, 180.0);
		long milliDegrees = (long)Math.Round(Math.Abs(clamped) * 1000.0);
		return string.Create(CultureInfo.InvariantCulture, $"{(clamped < 0 ? negative : positive)}{milliDegrees:00000}");
	}
}
