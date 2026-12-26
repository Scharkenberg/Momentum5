using System.Globalization;
using System.Text;
using System.Text.Json;
using Momentum5.Protocol;

namespace Momentum5.Client;

public sealed record LowLatencyEntry(DateTimeOffset Time, string Event, string Text, bool On, double? Value = null, double? Hours = null)
{
	public string Line => string.Create(CultureInfo.InvariantCulture, $"{Time.ToLocalTime():yyyy-MM-dd HH:mm:ss}  {Event}: {Text}");
}

public sealed class LowLatencyLog(string? directory = null) : IFrameTap
{
	/// <summary>Restart, Hi-Res, Lossless, codec, low latency, sample rate.</summary>
	private static readonly HashSet<ushort> Watched = [0x060F, 0x0405, 0x0406, 0x0407, 0x0408, 0x0800, 0x0817, 0x0818, 0x081A];

	private readonly string _path = Path.Combine(directory ?? JsonlFrameTap.DefaultDirectory, FileName);
	private readonly Lock _gate = new();
	private List<LowLatencyEntry>? _entries;

	public const string FileName = "lowlatency.jsonl";

	public event EventHandler? Changed;

	public Func<bool> Enabled { get; set; } = static () => false;

	public Func<bool> IsOn { get; set; } = static () => false;

	public IReadOnlyList<LowLatencyEntry> Entries
	{
		get
		{
			lock (_gate)
			{
				return [.. Load()];
			}
		}
	}

	public void Record(FrameDirection direction, string transportId, GaiaFrame frame)
	{
		if (frame.Vendor == GaiaVendor.Sennheiser && Watched.Contains(frame.Classify().BaseCommand) && Enabled())
		{
			Write(direction == FrameDirection.Tx ? "sent" : "received", GaiaFormatter.Describe(frame, direction));
		}
	}

	public void Write(string name, string text, double? value = null, double? hours = null)
	{
		var entry = new LowLatencyEntry(DateTimeOffset.Now, name, text, IsOn(), value, hours);
		lock (_gate)
		{
			Load().Add(entry);
			LogFile.Append(FileName, Serialize(entry), directory);
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	public double? DrainPerHour(bool on)
	{
		var drops = Entries.Where(e => e.Event == "battery" && e.On == on && e is { Value: not null, Hours: > 0 }).ToList();
		return drops.Count == 0 ? null : drops.Sum(e => e.Value!.Value) / drops.Sum(e => e.Hours!.Value);
	}

	public double? LastDelay(bool on) => Entries.LastOrDefault(e => e.Event == "delay" && e.On == on)?.Value;

	private List<LowLatencyEntry> Load()
	{
		if (_entries is not null)
		{
			return _entries;
		}

		_entries = [];
		try
		{
			if (File.Exists(_path))
			{
				foreach (var line in File.ReadLines(_path))
				{
					if (Parse(line) is { } entry)
					{
						_entries.Add(entry);
					}
				}
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// an unreadable log only means there is no history to show
		}

		return _entries;
	}

	private static string Serialize(LowLatencyEntry e)
	{
		using var stream = new MemoryStream();
		using (var w = new Utf8JsonWriter(stream))
		{
			w.WriteStartObject();
			w.WriteString("ts", e.Time.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
			w.WriteString("event", e.Event);
			w.WriteString("text", e.Text);
			w.WriteBoolean("on", e.On);
			if (e.Value is { } value)
			{
				w.WriteNumber("value", value);
			}

			if (e.Hours is { } hours)
			{
				w.WriteNumber("hours", hours);
			}

			w.WriteEndObject();
		}

		return Encoding.UTF8.GetString(stream.ToArray());
	}

	private static LowLatencyEntry? Parse(string line)
	{
		try
		{
			using var doc = JsonDocument.Parse(line);
			var r = doc.RootElement;
			return new LowLatencyEntry(
				r.GetProperty("ts").GetDateTimeOffset(), r.GetProperty("event").GetString()!, r.GetProperty("text").GetString()!, r.GetProperty("on").GetBoolean(),
				r.TryGetProperty("value", out var v) ? v.GetDouble() : null, r.TryGetProperty("hours", out var h) ? h.GetDouble() : null);
		}
		catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
		{
			return null;
		}
	}
}
