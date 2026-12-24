using System.Text.Json;

namespace Osm2ValveMaps.Core;

/// <summary>Writes the machine-readable manifest describing a budget-aware tile export.</summary>
public static class TileManifest
{
	public static void Write(
		string path,
		string stem,
		MapTilePlan plan,
		IReadOnlyDictionary<string, IReadOnlyList<CampaignGate>>? campaign)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(stem);
		ArgumentNullException.ThrowIfNull(plan);

		using var stream = File.Create(path);
		using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
		{
			writer.WriteStartObject();
			writer.WriteString("source", stem + ".osm");
			writer.WriteBoolean("linked", campaign is not null);
			writer.WriteNumber("faceBudget", plan.FaceBudget);
			writer.WriteNumber("clipnodeBudget", plan.ClipnodeBudget);
			writer.WritePropertyName("region");
			WriteBounds(writer, plan.Region);
			writer.WriteStartArray("tiles");
			foreach (MapTile tile in plan.Tiles)
			{
				writer.WriteStartObject();
				writer.WriteString("name", tile.Name);
				writer.WriteString("map", $"{stem}_{tile.Name}");
				writer.WritePropertyName("bounds");
				WriteBounds(writer, tile.Bounds);
				writer.WriteNumber("buildings", tile.BuildingCount);
				writer.WriteNumber("estimatedFaces", tile.EstimatedFaceDefinitions);
				writer.WriteNumber("estimatedBrushes", tile.EstimatedBrushes);
				writer.WriteNumber("estimatedClipnodes", tile.EstimatedClipnodes);
				writer.WriteBoolean("exceedsBudget", tile.ExceedsBudget);
				writer.WriteBoolean("exceedsClipnodeBudget", tile.ExceedsClipnodeBudget);
				writer.WriteStartArray("links");
				if (campaign is not null && campaign.TryGetValue(tile.Name, out IReadOnlyList<CampaignGate>? gates))
				{
					foreach (CampaignGate gate in gates)
					{
						writer.WriteStartObject();
						writer.WriteString("map", gate.TargetMap);
						writer.WriteString("landmark", gate.LandmarkName);
						writer.WriteEndObject();
					}
				}

				writer.WriteEndArray();
				writer.WriteEndObject();
			}

			writer.WriteEndArray();
			writer.WriteEndObject();
		}

		stream.WriteByte((byte)'\n');
	}

	private static void WriteBounds(Utf8JsonWriter writer, GeoBounds bounds)
	{
		writer.WriteStartObject();
		writer.WriteNumber("minLat", bounds.MinLat);
		writer.WriteNumber("maxLat", bounds.MaxLat);
		writer.WriteNumber("minLon", bounds.MinLon);
		writer.WriteNumber("maxLon", bounds.MaxLon);
		writer.WriteEndObject();
	}
}
