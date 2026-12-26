using Momentum5.Core.Domain;
using Momentum5.Core.Settings;
using Momentum5.Protocol;
using Momentum5.Protocol.Bindings;

namespace Momentum5.Simulation;

public sealed record ReplayExchange(byte[] Tx, byte[] Rx);

public sealed record FakeM5Options
{
	public string Model { get; init; } = "M5AEBT Black";

	public FirmwareVersion Firmware { get; init; } = new(6, 21, 5);

	public string Serial { get; init; } = "0000000000";

	public TimeSpan CommandLatency { get; init; }

	public IReadOnlyDictionary<ushort, TimeSpan> PerCommandLatency { get; init; } = new Dictionary<ushort, TimeSpan>();

	public TimeSpan BusyWindow { get; init; }

	public bool RefuseWrites { get; init; }

	/// <summary>Quirk: writing TransparencyStatus also moves AncLevel (100 on / 0 off).</summary>
	public bool CoupleLevelToTransparency { get; init; } = true;

	/// <summary>Quirk: transparency (and the ANC level) fall back to off after <see cref="FakeM5.PowerCycle"/>.</summary>
	public bool TransparencyResetsOnPowerCycle { get; init; } = true;

	public IReadOnlyList<ReplayExchange> Replay { get; init; } = [];

	public byte[] ApiVersionPayload { get; init; } = [0x03, 0x00];
}

public sealed partial class FakeM5
{
	private int _corruptNext;

	public void CorruptNextResponse() => Interlocked.Exchange(ref _corruptNext, 1);

	public void InjectGarbage(byte[]? bytes = null) => Enqueue(bytes ?? [0x00, 0x01, 0x02]);

	public void PowerCycle()
	{
		lock (_gate)
		{
			_registered.Clear();
			_busyUntil = _time.GetUtcNow() + _options.BusyWindow;
			if (_options.TransparencyResetsOnPowerCycle)
			{
				_state[(Keys.TransparencyStatus.Name, -1)] = false;
				_state[(Keys.AncLevel.Name, -1)] = 0;
			}
		}
	}

	// The connection table of the M5: address, connected, name. The first entry is this PC.
	private readonly List<(byte[] Mac, bool Connected, string Name)> _paired =
	[
		([0x02, 0, 0, 0, 0, 0x01], true, "This PC"),
		([0x02, 0, 0, 0, 0, 0x02], true, "Phone"),
		([0x02, 0, 0, 0, 0, 0x03], false, "Tablet"),
	];

	private int _orientation;

	/// <summary>False: 1413 answers zeros, so the client can't tell which entry is this PC.</summary>
	public bool OwnAddressKnown { get; set; } = true;

	/// <summary>The device with this name doesn't answer when asked to connect (140F).</summary>
	public string? OutOfReach { get; set; }

	public TimeSpan AnswerDelay { get; set; }

	/// <summary>Commands without a binding: the connection table, restart and the head orientation stream.</summary>
	private List<GaiaFrame>? Actions(GaiaFrame frame, ushort cmd)
	{
		var mac = frame.Payload.ToArray();
		var row = _paired.FindIndex(p => p.Mac.AsSpan().SequenceEqual(mac));
		switch (cmd)
		{
			case 0x1409:
				return [Ok(frame, [(byte)(_state.TryGetValue((Keys.Multipoint.Name, -1), out var multi) && multi is false ? 1 : 2)])];
			case 0x1413:
				return [Ok(frame, OwnAddressKnown ? _paired[0].Mac : new byte[6])];
			case 0x1414:
				return [Ok(frame, [.. _paired[0].Mac, 0])];
			case 0x140D:
				return [Ok(frame, [(byte)_paired.Count, .. _paired.SelectMany(p => p.Mac)])];
			case 0x140E or 0x140F or 0x1410 or 0x1412 when row < 0:
				return [Error(frame, ReasonIndex)];
			case 0x140E:
				return [Ok(frame, [.. mac, (byte)(_paired[row].Connected ? 2 : 1), 0, 0, .. System.Text.Encoding.UTF8.GetBytes(_paired[row].Name), 0])];
			case 0x140F when _paired[row].Name == OutOfReach:
				return [Ok(frame, []), new GaiaFrame(GaiaVendor.Sennheiser, 0x1491, (byte[])[.. mac, 1, 0])];
			case 0x140F or 0x1410:
				_paired[row] = _paired[row] with { Connected = cmd == 0x140F };
				return [Ok(frame, []), new GaiaFrame(GaiaVendor.Sennheiser, 0x1491, (byte[])[.. mac, (byte)(cmd == 0x140F ? 2 : 1), 0])];
			case 0x1412:
				_paired.RemoveAt(row);
				return [Ok(frame, [])];
			case 0x060F:
				PowerCycle();
				return [Ok(frame, [])];
			case 0x3608:
				_ = StreamOrientationAsync(++_orientation);
				return [Ok(frame, [])];
			case 0x3609:
				_orientation++;
				return [Ok(frame, [])];
			default:
				return null;
		}
	}

	private async Task StreamOrientationAsync(int run)
	{
		for (var step = 0; run == Volatile.Read(ref _orientation) && _outbox is not null; step++)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(250), _time).ConfigureAwait(false);
			Notify(Keys.HeadOrientation, new HeadOrientation((short)(45 * Math.Sin(step / 12.0)), 0, 0));
		}
	}

	private bool TryReplay(GaiaFrame request)
	{
		if (_replay.Count == 0 || !_replay.TryGetValue(Convert.ToHexString(request.Encode()), out var queue))
		{
			return false;
		}

		Enqueue(queue.Count > 1 ? queue.Dequeue() : queue.Peek());
		return true;
	}

	private void ApplyCouplings(ISettingBinding binding, object value, List<ISettingBinding> changed)
	{
		if (binding.Name == Keys.TransparencyStatus.Name && value is bool on && _options.CoupleLevelToTransparency)
		{
			_state[(Keys.AncLevel.Name, -1)] = on ? 100 : 0;
			if (GaiaCatalog.Registry.ByName(Keys.AncLevel.Name) is { } level)
			{
				changed.Add(level);
			}
		}
		else if (binding.Name == Keys.EqBand(0).Name)
		{
			var gains = new double[8];
			for (var i = 0; i < gains.Length; i++)
			{
				gains[i] = _state.TryGetValue((binding.Name, i), out var g) && g is double d ? d : 0.0;
			}

			_state[(Keys.EqAllGains.Name, -1)] = gains;
		}
		else if (binding.Name == Keys.SoundMode.Name && value is SoundMode mode)
		{
			_state[(Keys.PersonalizationState.Name, -1)] = mode == SoundMode.Personalization ? PersonalState.Active : PersonalState.Standby;
			if (GaiaCatalog.Registry.ByName(Keys.PersonalizationState.Name) is { } state)
			{
				changed.Add(state);
			}
		}
	}
}
