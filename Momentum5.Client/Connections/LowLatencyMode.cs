using System.Diagnostics;
using System.Globalization;
using Momentum5.Core.Domain;
using Momentum5.Core.Settings;
using Momentum5.Protocol;

namespace Momentum5.Client;

/// <summary>What Hi-Res and Lossless were before low latency turned them off. Kept until low latency is off again.</summary>
public sealed record LowLatencyRestore(bool HiRes, bool Lossless);

/// <summary>The official app's low latency mode: Hi-Res off, Lossless off, 0817 on. Turning it off always goes through, so the headset can't be stuck in it.</summary>
public sealed class LowLatencyMode : IDisposable
{
	/// <summary>The firmware the first attempt (2026-10-15) was made with. Another version is the reason to try again.</summary>
	public const string TriedFirmware = "6.21.5";

	private readonly ConnectionSupervisor _supervisor;
	private readonly ISettingService _settings;
	private readonly HeadsetStateStore _store;
	private readonly Func<AppSettings> _app;
	private readonly Action<Func<AppSettings, AppSettings>> _update;
	private readonly SemaphoreSlim _one = new(1, 1);
	private readonly Lock _gate = new();
	private string _state = string.Empty;
	private (int Percent, bool On, long At, bool Exact)? _battery;

	public LowLatencyMode(
		ConnectionSupervisor supervisor, ISettingService settings, HeadsetStateStore store, LowLatencyLog log,
		Func<AppSettings> app, Action<Func<AppSettings, AppSettings>> update)
	{
		_supervisor = supervisor;
		_settings = settings;
		_store = store;
		_app = app;
		_update = update;
		Log = log;
		log.Enabled = () => Active;
		log.IsOn = () => IsOn;
		store.Changed += (_, s) => OnSnapshot(s);
		supervisor.StateChanged += (_, s) =>
		{
			if (Active)
			{
				Log.Write("connection", $"{s.Phase} {s.Detail}".Trim());
			}
		};
	}

	public event EventHandler? QualityChanged;

	public LowLatencyLog Log { get; }

	public bool Allowed => _app().LowLatencyAllowed;

	public bool IsOn => _store.Current.TryGet(Keys.LowLatency, out var on) && on;

	/// <summary>The kill switch is on, or the mode still has to be undone.</summary>
	private bool Active => Allowed || _app().LowLatencyRestore is not null;

	public string? NewFirmware =>
		_store.Current.Session?.Firmware is { Length: > 0 } f && f != TriedFirmware && f != _app().LowLatencyFirmwareSeen ? f : null;

	public void DismissFirmware()
	{
		var firmware = _store.Current.Session?.Firmware;
		_update(s => s with { LowLatencyFirmwareSeen = firmware });
	}

	public async Task AllowAsync(bool allow, CancellationToken ct)
	{
		if (allow == Allowed)
		{
			return;
		}

		if (allow)
		{
			_update(s => s with { LowLatencyAllowed = true });
			Log.Write("allowed", Describe());
			await ReadAsync(ct).ConfigureAwait(false);
			return;
		}

		Log.Write("blocked", Describe());
		var undo = IsOn;
		_update(s => s with { LowLatencyAllowed = false });
		if ((undo || _app().LowLatencyRestore is not null) && _supervisor.Current is not null)
		{
			await SetAsync(false, ct).ConfigureAwait(false);
		}
	}

	public async Task SetAsync(bool on, CancellationToken ct, bool restore = true)
	{
		if (on && !Allowed)
		{
			throw new SafetyDeniedException("Low latency isn't allowed. Turn it on in Low latency first.");
		}

		await _one.WaitAsync(ct).ConfigureAwait(false);
		try
		{
			Log.Write(on ? "turn on" : "turn off", Describe());
			if (on)
			{
				var before = _app().LowLatencyRestore ?? new LowLatencyRestore(Value(Keys.HiResAudio), Value(Keys.LosslessAudio));
				_update(s => s with { LowLatencyRestore = before });
				try
				{
					await StepAsync(Keys.HiResAudio, false, ct).ConfigureAwait(false);
					await StepAsync(Keys.LosslessAudio, false, ct).ConfigureAwait(false);
					await StepAsync(Keys.LowLatency, true, ct).ConfigureAwait(false);
				}
				catch (Exception ex)
				{
					Log.Write("undo", ex.Message);
					try
					{
						await LeaveAsync(true, CancellationToken.None).ConfigureAwait(false);
					}
					catch (Exception undo)
					{
						// The saved values stay, so the next connection finishes this.
						Log.Write("undo", $"failed: {undo.Message}");
					}

					throw;
				}
			}
			else
			{
				await LeaveAsync(restore, ct).ConfigureAwait(false);
			}

			Log.Write("done", Describe());
			QualityChanged?.Invoke(this, EventArgs.Empty);
		}
		finally
		{
			_one.Release();
		}
	}

	/// <summary>Runs after the first refresh of a new connection: records what survived a restart, and puts Hi-Res and Lossless back when the mode is blocked or did not survive.</summary>
	public async Task OnConnectedAsync(CancellationToken ct)
	{
		if (Allowed)
		{
			await ReadAsync(ct).ConfigureAwait(false);
			Log.Write("connected", Describe());
			if (_app().LowLatencyRestore is not null && !IsOn)
			{
				Log.Write("not kept", "The headset left low latency by itself.");
			}
		}

		if (_app().LowLatencyRestore is not null && !(Allowed && IsOn))
		{
			await SetAsync(false, ct).ConfigureAwait(false);
		}
	}

	public void SaveDelay(double milliseconds) =>
		Log.Write("delay", string.Create(CultureInfo.InvariantCulture, $"{milliseconds:0} ms, {Describe()}"), milliseconds);

	public void Dispose() => _one.Dispose();

	public string Describe()
	{
		var s = _store.Current;
		string OnOff(SettingKey<bool> key) => s.TryGet(key, out var v) ? v ? "on" : "off" : "unknown";
		var codec = s.TryGet(Keys.Codec, out var c) ? AudioCodecs.Name(c) : "unknown";
		var rate = s.TryGet(Keys.SampleRate, out var hz) ? hz : 0;
		var battery = s.TryGet(Keys.BatteryPercent, out var p) ? $"{p}%" : "unknown";
		return $"firmware {s.Session?.Firmware ?? "unknown"}, low latency {OnOff(Keys.LowLatency)}, Hi-Res {OnOff(Keys.HiResAudio)}, Lossless {OnOff(Keys.LosslessAudio)}, codec {codec} {rate} Hz, battery {battery}";
	}

	private bool Value(SettingKey<bool> key) => _store.Current.TryGet(key, out var v) && v;

	private async Task LeaveAsync(bool restore, CancellationToken ct)
	{
		await StepAsync(Keys.LowLatency, false, ct, always: true).ConfigureAwait(false);
		if (restore && _app().LowLatencyRestore is { } before)
		{
			await StepAsync(Keys.HiResAudio, before.HiRes, ct).ConfigureAwait(false);
			await StepAsync(Keys.LosslessAudio, before.Lossless, ct).ConfigureAwait(false);
		}

		_update(s => s with { LowLatencyRestore = null });
	}

	private async Task StepAsync(SettingKey<bool> key, bool value, CancellationToken ct, bool always = false)
	{
		if (!always && _store.Current.TryGet(key, out var now) && now == value)
		{
			return;
		}

		var clock = Stopwatch.StartNew();
		try
		{
			var result = await _settings.SetAsync(key, value, ct).ConfigureAwait(false);
			Log.Write("step", $"{key.Name} {(value ? "on" : "off")}, headset says {(result.Actual ? "on" : "off")}, {clock.ElapsedMilliseconds} ms");
			if (!result.Verified && key.Name == Keys.LowLatency.Name)
			{
				throw new InvalidOperationException($"The headset kept low latency {(result.Actual ? "on" : "off")}.");
			}
		}
		catch (Exception ex) when (ex is not InvalidOperationException)
		{
			Log.Write("step", $"{key.Name} {(value ? "on" : "off")} failed after {clock.ElapsedMilliseconds} ms: {ex.Message}");
			throw;
		}
	}

	private async Task ReadAsync(CancellationToken ct)
	{
		if (_supervisor.Current is null)
		{
			return;
		}

		try
		{
			await _settings.GetAsync(Keys.LowLatency, ct).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is GaiaProtocolException or TimeoutException)
		{
			Log.Write("read", $"The headset doesn't answer: {ex.Message}");
		}
	}

	private void OnSnapshot(HeadsetSnapshot s)
	{
		if (!Active)
		{
			_battery = null;
			return;
		}

		lock (_gate)
		{
			Track(s);
		}
	}

	private void Track(HeadsetSnapshot s)
	{
		var on = IsOn;
		var state = $"{on} {s.Get(Keys.HiResAudio)} {s.Get(Keys.LosslessAudio)} {s.Get(Keys.Codec)} {s.Get(Keys.SampleRate)}";
		if (state != _state)
		{
			_state = state;
			Log.Write("state", Describe());
		}

		if (!s.TryGet(Keys.BatteryPercent, out var percent) || (s.TryGet(Keys.ChargingState, out var charging) && charging != ChargingState.None))
		{
			_battery = null;
			return;
		}

		if (_battery is not { } last || last.On != on || percent > last.Percent)
		{
			_battery = (percent, on, Stopwatch.GetTimestamp(), false);
		}
		else if (percent < last.Percent)
		{
			// The first drop only marks a starting point: how long the headset had been at that percentage is unknown.
			var hours = Stopwatch.GetElapsedTime(last.At).TotalHours;
			Log.Write("battery", $"{percent}%", last.Exact ? last.Percent - percent : null, last.Exact ? hours : null);
			_battery = (percent, on, Stopwatch.GetTimestamp(), true);
		}
	}
}
