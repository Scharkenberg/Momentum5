using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Momentum5.Client;

namespace Momentum5.App.Services;

/// <summary>Share format for EQ presets: <c>{"schema":1,"presets":[...]}</c>; also accepts a bare array or a single preset.</summary>
public static partial class PresetCodec
{
	public const int MaxBands = 16;

	internal sealed record Envelope(int Schema, List<EqPreset> Presets);

	[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true, UseStringEnumConverter = true)]
	[JsonSerializable(typeof(Envelope))]
	[JsonSerializable(typeof(List<EqPreset>))]
	[JsonSerializable(typeof(EqPreset))]
	private sealed partial class PresetJson : JsonSerializerContext;

	public static string Serialize(IEnumerable<EqPreset> presets)
	{
		return JsonSerializer.Serialize(new Envelope(1, [.. presets]), PresetJson.Default.Envelope);
	}

	public static IReadOnlyList<EqPreset> Parse(string json)
	{
		try
		{
			using var doc = JsonDocument.Parse(json);
			var root = doc.RootElement;
			List<EqPreset>? list = root.ValueKind switch
			{
				JsonValueKind.Array => root.Deserialize(PresetJson.Default.ListEqPreset),
				JsonValueKind.Object when root.TryGetProperty("presets", out var arr) => arr.Deserialize(PresetJson.Default.ListEqPreset),
				JsonValueKind.Object => [root.Deserialize(PresetJson.Default.EqPreset)!],
				_ => null,
			};

			if (list is null || list.Count == 0)
			{
				throw new FormatException("No presets found.");
			}

			foreach (var p in list)
			{
				Validate(p);
			}

			return list;
		}
		catch (JsonException ex)
		{
			throw new FormatException($"Not valid preset JSON: {ex.Message}", ex);
		}
	}

	/// <summary>Spreads a preset made for another number of bands over this headset's bands, along the frequency axis.</summary>
	public static double[] Fit(double[] gains, int bands, Func<int, int> frequency)
	{
		double[] five = [50, 250, 800, 3000, 8000]; // the usual five-band layout of the other models
		double Source(int i) => gains.Length == five.Length ? five[i] : 60 * Math.Pow(16000.0 / 60, i / Math.Max(1.0, gains.Length - 1));
		var result = new double[bands];
		for (var band = 0; band < bands; band++)
		{
			var hz = frequency(band) is > 0 and var f ? f : 60 * Math.Pow(16000.0 / 60, band / Math.Max(1.0, bands - 1));
			var hi = 0;
			while (hi < gains.Length - 1 && Source(hi) < hz)
			{
				hi++;
			}

			var lo = Math.Max(0, hi - 1);
			var t = hi == lo ? 0 : Math.Clamp(Math.Log(hz / Source(lo)) / Math.Log(Source(hi) / Source(lo)), 0, 1);
			result[band] = Math.Round(gains[lo] + (t * (gains[hi] - gains[lo])), 1);
		}

		return result;
	}

	private static void Validate(EqPreset? p)
	{
		if (p is null || string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > 60)
		{
			throw new FormatException("A preset needs a name (1-60 characters).");
		}

		if (p.Gains is null || p.Gains.Length is 0 or > MaxBands || p.Gains.Any(g => !double.IsFinite(g)))
		{
			throw new FormatException($"Preset '{p.Name}' has invalid gains.");
		}

		if (!Enum.IsDefined(p.Mode))
		{
			throw new FormatException($"Preset '{p.Name}' has an unknown sound mode.");
		}
	}
}
