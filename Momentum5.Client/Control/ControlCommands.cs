using System.Globalization;
using Momentum5.Core.Settings;
using Momentum5.Core.Transport;
using Momentum5.Protocol;
using Momentum5.Protocol.Bindings;

namespace Momentum5.Client;

/// <summary>Exit codes: 1 connection or headset, 2 usage or invalid value, 3 refused by the safety gate.</summary>
public sealed class CommandException(int exitCode, string message) : Exception(message)
{
	public int ExitCode { get; } = exitCode;

	public static ControlResult Describe(Exception ex) => ex switch
	{
		CommandException c => new(c.ExitCode, c.Message),
		SafetyDeniedException => new(3, $"Refused: {ex.Message}"),
		ArgumentException => new(2, ex.Message),
		LinkException l => new(1, $"Link error {l.Error}: {ex.Message}"),
		OperationCanceledException => new(1, "Cancelled."),
		_ => new(1, ex.Message),
	};
}

public sealed record Headset(ActiveSession Session, SettingService Settings, HeadsetStateStore Store);

public static class ControlCommands
{
	private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
	{
		["anc"] = nameof(Keys.AncEnabled),
		["transparency"] = nameof(Keys.TransparencyStatus),
		["bass"] = nameof(Keys.BassBoost),
		["immersive"] = nameof(Keys.ImmersiveAudio),
		["headtracking"] = nameof(Keys.HeadTracking),
		["touch"] = nameof(Keys.TouchControlsEnabled),
		["wear"] = nameof(Keys.WearDetection),
		["battery"] = nameof(Keys.BatteryPercent),
		["name"] = nameof(Keys.LocalName),
		["sidetone"] = nameof(Keys.ComfortCall),
		["prompt"] = nameof(Keys.PromptMode),
		["soundmode"] = nameof(Keys.SoundMode),
		["autooff"] = nameof(Keys.AutoOff),
	};

	private static readonly Dictionary<string, string> AncSub = new(StringComparer.OrdinalIgnoreCase)
	{
		["adaptive"] = nameof(Keys.AncAdaptive),
		["antiwind"] = nameof(Keys.AncAntiWind),
		["comfort"] = nameof(Keys.AncComfort),
	};

	private static readonly Dictionary<string, string> AntiWindNames = new(StringComparer.OrdinalIgnoreCase)
	{
		["off"] = "0",
		["max"] = "1",
		["auto"] = "2",
	};

	public static async Task<ControlResult> RunAsync(string[] args, Func<Task<Headset>> connect, CancellationToken ct)
	{
		try
		{
			var json = args[0] == "json";
			var rest = args[2..];
			return new ControlResult(0, args[1] switch
			{
				"get" => await GetAsync(rest, json, connect, ct).ConfigureAwait(false),
				"set" => await SetAsync(rest, json, connect, ct).ConfigureAwait(false),
				"toggle" => await ToggleAsync(rest, json, connect, ct).ConfigureAwait(false),
				"eq" => await EqAsync(rest, json, connect, ct).ConfigureAwait(false),
				"status" => await StatusAsync(json, connect, ct).ConfigureAwait(false),
				"multipoint" => await MultipointAsync(connect, ct).ConfigureAwait(false),
				_ => throw new CommandException(2, $"Unknown command '{args[1]}'."),
			});
		}
		catch (Exception ex)
		{
			return CommandException.Describe(ex);
		}
	}

	private static async Task<string> GetAsync(string[] tokens, bool json, Func<Task<Headset>> connect, CancellationToken ct)
	{
		var (binding, index, rest) = Resolve(tokens, read: true);
		if (rest.Count > 0)
		{
			throw new CommandException(2, $"Unexpected extra arguments: {string.Join(' ', rest)}");
		}

		var headset = await connect().ConfigureAwait(false);
		return Print(json, binding, index, await headset.Settings.GetValueAsync(binding, index, ct).ConfigureAwait(false));
	}

	private static Task<string> SetAsync(string[] tokens, bool json, Func<Task<Headset>> connect, CancellationToken ct)
	{
		var (binding, index, rest) = Resolve(tokens, read: false);
		return rest.Count == 0
			? throw new CommandException(2, $"Missing value for {binding.Name}.")
			: WriteAsync(json, binding, index, ParseValue(binding, string.Join(' ', rest)), connect, ct);
	}

	private static async Task<string> ToggleAsync(string[] tokens, bool json, Func<Task<Headset>> connect, CancellationToken ct)
	{
		var (binding, index, _) = Resolve(tokens, read: true);
		if (binding.ValueType != typeof(bool))
		{
			throw new CommandException(2, $"{binding.Name} isn't an on/off setting.");
		}

		var headset = await connect().ConfigureAwait(false);
		var on = (bool)await headset.Settings.GetValueAsync(binding, index, ct).ConfigureAwait(false);
		return await WriteAsync(json, binding, index, !on, () => Task.FromResult(headset), ct).ConfigureAwait(false);
	}

	private static async Task<string> EqAsync(string[] tokens, bool json, Func<Task<Headset>> connect, CancellationToken ct)
	{
		switch (tokens)
		{
			case ["get"]:
				return await GetAsync([Keys.EqAllGains.Name], json, connect, ct).ConfigureAwait(false);
			case ["band", var band, var gain]:
				return await SetAsync([Keys.EqBand(0).Name, band, gain], json, connect, ct).ConfigureAwait(false);
			case ["set", var gains]:
				var table = GaiaCatalog.Registry.ByName(Keys.EqAllGains.Name)!;
				var list = (IReadOnlyList<double>)ParseValue(table, gains);
				var headset = await connect().ConfigureAwait(false);
				var outcome = await headset.Settings.SetEqAsync(list, ct).ConfigureAwait(false);
				return Print(json, table, -1, outcome.Actual, outcome.Verified);
			default:
				throw new CommandException(2, "Use eq get, eq band <i> <dB> or eq set <g0,g1,...>.");
		}
	}

	private static async Task<string> StatusAsync(bool json, Func<Task<Headset>> connect, CancellationToken ct)
	{
		var headset = await connect().ConfigureAwait(false);
		if (!headset.Store.Current.TryGet(Keys.BatteryPercent, out _))
		{
			await headset.Settings.RefreshAllAsync(ct).ConfigureAwait(false);
		}

		var info = headset.Session.Info;
		var values = headset.Store.Current.Entries
			.Select(e => (Key: ValueText.Key(e.Key.Name, e.Key.Index), e.Value))
			.OrderBy(e => e.Key, StringComparer.Ordinal);
		if (!json)
		{
			return string.Join('\n', values.Select(v => $"{v.Key} = {ValueText.Text(v.Value)}")
				.Prepend($"{info.Model} | firmware {info.Firmware} | trust {info.Trust} | {info.TransportId}"));
		}

		return ValueText.Json(
			w =>
			{
				w.WriteStartObject();
				w.WriteNumber("schema", 1);
				w.WriteStartObject("session");
				w.WriteString("model", info.Model);
				w.WriteString("firmware", info.Firmware);
				w.WriteString("serial", info.Serial);
				w.WriteString("trust", info.Trust.ToString());
				w.WriteString("transport", info.TransportId);
				w.WritePropertyName("features");
				ValueText.WriteJson(w, info.Features);
				w.WriteEndObject();
				w.WriteStartObject("values");
				foreach (var (key, value) in values)
				{
					w.WritePropertyName(key);
					ValueText.WriteJson(w, value);
				}

				w.WriteEndObject();
				w.WriteEndObject();
			},
			indented: true);
	}

	private static async Task<string> MultipointAsync(Func<Task<Headset>> connect, CancellationToken ct)
	{
		var headset = await connect().ConfigureAwait(false);
		var table = await MultipointReader.ReadAsync(headset.Session, ct).ConfigureAwait(false);
		return table.Trace + string.Join('\n', table.Devices.Select(d => $"{d.Address:X12}  flags {d.FlagsHex}  {d.Name}{(d.Address == table.Current ? " *" : string.Empty)}"));
	}

	private static async Task<string> WriteAsync(bool json, ISettingBinding binding, int index, object value, Func<Task<Headset>> connect, CancellationToken ct)
	{
		if (binding.SetCmd is null)
		{
			throw new CommandException(2, $"{binding.Name} is read-only.");
		}

		if (binding.Safety >= SafetyClass.Gated)
		{
			throw new CommandException(3, $"Refused: {binding.Name} is {binding.Safety}; it is not available from the command line.");
		}

		if (!binding.TryEncodeSet(value, index, out _, out var failure))
		{
			throw new CommandException(2, $"Invalid value for {binding.Name}: {failure}");
		}

		var headset = await connect().ConfigureAwait(false);
		var (verified, actual) = await headset.Settings.SetValueAsync(binding, index, value, ct).ConfigureAwait(false);
		return Print(json, binding, index, actual, verified);
	}

	private static (ISettingBinding Binding, int Index, List<string> Tail) Resolve(string[] tokens, bool read)
	{
		var first = tokens[0];
		var rest = tokens.Skip(1).ToList();
		var index = -1;

		var open = first.IndexOf('[', StringComparison.Ordinal);
		if (open > 0 && first.EndsWith(']') && int.TryParse(first[(open + 1)..^1], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
		{
			index = parsed;
			first = first[..open];
		}

		string name;
		if (string.Equals(first, "anc", StringComparison.OrdinalIgnoreCase) && rest.Count > 0 && AncSub.TryGetValue(rest[0], out var sub))
		{
			name = sub;
			rest.RemoveAt(0);
		}
		else
		{
			name = Aliases.TryGetValue(first, out var alias) ? alias : first;
		}

		var binding = GaiaCatalog.Bindings.FirstOrDefault(b => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase))
			?? throw new CommandException(2, $"Unknown setting '{first}'. Run 'm5ctl keys'.");

		if (binding.Indexed && index < 0)
		{
			if (rest.Count == 0 || !int.TryParse(rest[0], NumberStyles.None, CultureInfo.InvariantCulture, out index))
			{
				throw new CommandException(2, $"{binding.Name} needs an index, e.g. '{binding.Name} 3'.");
			}

			rest.RemoveAt(0);
		}

		if (read && binding.GetCmd is null)
		{
			throw new CommandException(2, $"{binding.Name} cannot be read.");
		}

		return (binding, index, rest);
	}

	private static object ParseValue(ISettingBinding binding, string text)
	{
		var type = binding.ValueType;
		if (binding.Name == nameof(Keys.AncAntiWind) && AntiWindNames.TryGetValue(text, out var number))
		{
			text = number;
		}

		if (type == typeof(bool))
		{
			return text.ToUpperInvariant() switch
			{
				"ON" or "TRUE" or "1" or "YES" => true,
				"OFF" or "FALSE" or "0" or "NO" => false,
				_ => throw new CommandException(2, $"'{text}' is not on/off."),
			};
		}

		if (type.IsEnum)
		{
			if (Enum.TryParse(type, text, true, out var e) && Enum.IsDefined(type, e!))
			{
				return e!;
			}

			throw new CommandException(2, $"'{text}' is not one of: {string.Join(", ", Enum.GetNames(type))}.");
		}

		try
		{
			if (type == typeof(string))
			{
				return text;
			}

			if (type == typeof(double))
			{
				return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
			}

			if (type == typeof(byte[]))
			{
				return Convert.FromHexString(text.Replace(" ", string.Empty, StringComparison.Ordinal));
			}

			if (type == typeof(IReadOnlyList<double>))
			{
				return text.Split(',', StringSplitOptions.TrimEntries).Select(p => double.Parse(p, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();
			}

			if (type is { IsPrimitive: true })
			{
				return Convert.ChangeType(text, type, CultureInfo.InvariantCulture);
			}
		}
		catch (Exception ex) when (ex is FormatException or OverflowException)
		{
			throw new CommandException(2, $"'{text}' is not a valid {TypeName(type)}.");
		}

		throw new CommandException(2, $"{binding.Name} ({TypeName(type)}) cannot be set from the CLI.");
	}

	private static string Print(bool json, ISettingBinding binding, int index, object value, bool? verified = null)
	{
		if (!json)
		{
			var note = verified == false ? "\nThe headset kept a different value than the one written." : string.Empty;
			return $"{ValueText.Key(binding.Name, index)} = {ValueText.Text(value)}{note}";
		}

		return ValueText.Json(w =>
		{
			w.WriteStartObject();
			w.WriteString("key", binding.Name);
			if (index >= 0)
			{
				w.WriteNumber("index", index);
			}

			w.WritePropertyName("value");
			ValueText.WriteJson(w, value);
			if (verified is { } v)
			{
				w.WriteBoolean("verified", v);
			}

			w.WriteEndObject();
		});
	}

	public static string TypeName(Type t) => t.IsEnum ? t.Name : t == typeof(IReadOnlyList<double>) ? "double[]" : t.Name.ToLowerInvariant();
}
