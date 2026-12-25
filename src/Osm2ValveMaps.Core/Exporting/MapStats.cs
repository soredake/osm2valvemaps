using System.Globalization;

namespace Osm2ValveMaps.Core;

/// <summary>
/// Brushes, plane definitions and entities per source layer, plus the face count of every
/// texture in the finished .map. The numbers match what `grep -c` on the file would report,
/// so documentation tables can be regenerated from one run instead of hand counting.
/// </summary>
public sealed class MapStats
{
	/// <summary>What one layer contributed to the world.</summary>
	public sealed record LayerStats(string Layer, int Brushes, int Planes, int Entities);

	private readonly List<LayerStats> _layers = [];
	private readonly Dictionary<string, int> _textures = new(StringComparer.Ordinal);

	public IReadOnlyList<LayerStats> Layers => _layers;

	public IReadOnlyDictionary<string, int> FacesPerTexture => _textures;

	public int Brushes => _layers.Sum(layer => layer.Brushes);

	public int Planes => _layers.Sum(layer => layer.Planes);

	public int Entities => _layers.Sum(layer => layer.Entities);

	public int Faces => _textures.Values.Sum();

	public void AddLayer(string layer, int brushes, int planes, int entities) =>
		_layers.Add(new LayerStats(layer, brushes, planes, entities));

	internal void SetTextures(IReadOnlyDictionary<string, int> textures)
	{
		_textures.Clear();
		foreach ((string texture, int faces) in textures)
			_textures[texture] = faces;
	}

	/// <summary>Report lines: a layer table, then a texture table, both with totals.</summary>
	public IReadOnlyList<string> Format(string path)
	{
		var lines = new List<string> { $"stats: {Path.GetFileName(path)}" };
		string header = string.Create(CultureInfo.InvariantCulture, $"  {"layer",-18}{"brushes",12}{"planes",12}{"entities",12}");
		lines.Add(header);
		foreach (LayerStats layer in _layers)
			lines.Add(string.Create(CultureInfo.InvariantCulture,
				$"  {layer.Layer,-18}{layer.Brushes,12:N0}{layer.Planes,12:N0}{layer.Entities,12:N0}"));
		lines.Add(string.Create(CultureInfo.InvariantCulture,
			$"  {"total",-18}{Brushes,12:N0}{Planes,12:N0}{Entities,12:N0}"));

		lines.Add(string.Create(CultureInfo.InvariantCulture, $"  {"texture",-18}{"faces",12}"));
		foreach ((string texture, int faces) in _textures.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal))
			lines.Add(string.Create(CultureInfo.InvariantCulture, $"  {texture,-18}{faces,12:N0}"));
		lines.Add(string.Create(CultureInfo.InvariantCulture, $"  {"total",-18}{Faces,12:N0}"));
		return lines;
	}
}
