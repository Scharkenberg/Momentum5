using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Momentum5.Client;
using Momentum5.Core.Transport;
using Momentum5.Simulation;
using Momentum5.Transport.Ble;
using Momentum5.Transport.Rfcomm;

namespace Momentum5.App.Services;

public sealed class AppServices : IAsyncDisposable
{
	private static readonly DeviceIdentity SimDevice = new(0xA1B2C3D4E5F6, "M5 Simulator", null, true, true);

	private readonly ClassicPresence? _presence;
	private readonly BluetoothRadioMonitor? _radio;
	private readonly JsonlFrameTap _tap;
	private readonly IFrameTap _taps;
	private readonly AppSettingsStore _settingsStore = new();
	private readonly Lock _settingsGate = new();
	private readonly SemaphoreSlim _soundGate = new(1, 1);
	private volatile bool _wakeEnabled;
	private ActiveSession? _refreshedSession;

	public AppServices(IUiDispatcher ui, bool simulate)
	{
		Ui = ui;
		Simulated = simulate;
		Current = _settingsStore.Load();
		_wakeEnabled = Current.AutoConnect;
		Store = new HeadsetStateStore();
		_tap = new JsonlFrameTap(keepFiles: 30);
		Trace = new InMemoryTap();
		var lowLatencyLog = new LowLatencyLog();
		_taps = new CompositeFrameTap(_tap, Trace, lowLatencyLog);
		var gate = new SafetyGate(() => Current.LowLatencyAllowed, () => Current.DevModeUnlocked);

		ILinkTransport transport;
		SupervisorOptions options;
		if (simulate)
		{
			var loopback = new LoopbackTransport();
			Fake = new FakeM5();
			Fake.Attach(loopback);
			transport = loopback;
			options = new SupervisorOptions { Tap = _taps, Gate = gate, Log = AppLog.Write };
		}
		else
		{
			_presence = new ClassicPresence();
			_radio = new BluetoothRadioMonitor();
			_windowsBatteryTimer = new Timer(_ => ReadWindowsBattery(), null, Timeout.Infinite, Timeout.Infinite);
			_presence.Changed += (_, _) =>
			{
				PairedDevicesChanged?.Invoke(this, EventArgs.Empty);
				_windowsBatteryTimer.Change(1000, Timeout.Infinite);
			};
			PhaseChanged += (_, _) => _windowsBatteryTimer.Change(1000, Timeout.Infinite);
			transport = new RfcommGaiaTransport(OnUiThreadAsync);
			options = new SupervisorOptions
			{
				Tap = _taps,
				Gate = gate,
				Log = AppLog.Write,
				Radio = new GatedRadio(_radio, MayWake),
				Presence = new GatedPresence(_presence, MayWake),
			};
		}

		Supervisor = new ConnectionSupervisor((ILinkTransport[])[transport], Store, options);
		Settings = new SettingService(Supervisor, Store, AppLog.Write);
		LowLatency = new LowLatencyMode(Supervisor, Settings, Store, lowLatencyLog, () => Current, change => UpdateSettings(change));
		LowLatency.QualityChanged += (_, _) => MarkRestartNeeded();
		new ConnectionLog(simulate ? "app-sim" : "app").Attach(Supervisor, Store);
		Supervisor.StateChanged += OnSupervisorState;
	}

	private readonly Timer? _windowsBatteryTimer;

	/// <summary>The level Windows knows while the headset plays to this PC without a connection to the app.</summary>
	public int? WindowsBattery { get; private set; }

	public event EventHandler? WindowsBatteryChanged;

	private void ReadWindowsBattery()
	{
		var level = !IsConnected && _presence!.TargetConnected && Supervisor.Target is { } t ? Transport.Rfcomm.WindowsBattery.Read(t.Address) : null;
		if (level is not null)
		{
			_windowsBatteryTimer!.Change(TimeSpan.FromMinutes(5), Timeout.InfiniteTimeSpan);
		}

		if (level != WindowsBattery)
		{
			WindowsBattery = level;
			WindowsBatteryChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	private readonly CancellationTokenSource _exit = new();

	private Task<ControlResult> RunControlAsync(string[] args, CancellationToken ct) => ControlCommands.RunAsync(
		args,
		() => Task.FromResult(new Headset(Supervisor.Current ?? throw new CommandException(1, "Momentum5 isn't connected to the headset."), Settings, Store)),
		ct);

	/// <summary>Automatic connecting is on, or a connection the user asked for was lost.</summary>
	private bool MayWake() => _wakeEnabled || Supervisor is { State.Phase: SessionPhase.Backoff or SessionPhase.RadioOff };

	public IUiDispatcher Ui { get; }

	public bool Simulated { get; }

	public FakeM5? Fake { get; }

	public HeadsetStateStore Store { get; }

	public ConnectionSupervisor Supervisor { get; }

	public SettingService Settings { get; }

	public LowLatencyMode LowLatency { get; }

	/// <summary>The session in which an audio quality setting was changed; such a change takes effect after a restart.</summary>
	private ActiveSession? _qualityChangedIn;

	public event EventHandler? RestartNeededChanged;

	public bool RestartNeeded => _qualityChangedIn is not null && ReferenceEquals(_qualityChangedIn, Supervisor.Current);

	public InMemoryTap Trace { get; }

	public AppSettings Current { get; private set; }

	public string FrameLogDirectory => JsonlFrameTap.DefaultDirectory;

	public event EventHandler? SettingsChanged;

	public event EventHandler? PairedDevicesChanged;

	public event Action<string>? ErrorRaised;

	public void ReportError(string message) => Ui.Post(() => ErrorRaised?.Invoke(message));

	public void ReportError(string what, Exception ex)
	{
		AppLog.Write($"{what} {ex}");
		ReportError($"{what} {ErrorText.For(ex)}");
	}

	public async Task StartAsync(CancellationToken ct = default)
	{
		_ = ControlPipe.ServeAsync(Simulated, RunControlAsync, _exit.Token);
		await RestoreSoundAsync().ConfigureAwait(true);
		DeviceIdentity? target;
		if (Simulated)
		{
			target = SimDevice;
		}
		else
		{
			_presence!.Start();
			target = await PickTargetAsync(ct).ConfigureAwait(true);
		}

		if (target is not null)
		{
			await ApplyTargetAsync(target, persist: false, ct).ConfigureAwait(true);
		}

		if (Simulated || Current.AutoConnect)
		{
			Supervisor.Start();
		}
	}

	/// <summary>False after Disconnect and without automatic connecting: then only Connect brings the headset back.</summary>
	public bool WakesUp => _wakeEnabled;

	public async Task<IReadOnlyList<DeviceIdentity>> GetPairedAsync(CancellationToken ct = default)
	{
		if (Simulated)
		{
			return (DeviceIdentity[])[SimDevice with { IsConnected = Supervisor.State.Phase is SessionPhase.Ready or SessionPhase.ReadOnly }];
		}

		return await _presence!.GetPairedAsync(ct).ConfigureAwait(true);
	}

	public void MarkRestartNeeded()
	{
		_qualityChangedIn = Supervisor.Current;
		Ui.Post(() => RestartNeededChanged?.Invoke(this, EventArgs.Empty));
	}

	public async Task RestartHeadsetAsync()
	{
		if (Supervisor.Current is not { } session)
		{
			return;
		}

		var changedIn = _qualityChangedIn;
		_qualityChangedIn = null;
		RestartNeededChanged?.Invoke(this, EventArgs.Empty);
		try
		{
			await HeadsetActions.RestartAsync(session, CancellationToken.None).ConfigureAwait(true);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			_qualityChangedIn = changedIn;
			RestartNeededChanged?.Invoke(this, EventArgs.Empty);
			ReportError("Couldn't restart the headset.", ex);
		}
	}

	private readonly Lock _phaseGate = new();
	private SessionPhase? _requested;
	private CancellationTokenSource _connect = new();

	/// <summary>A click on Connect or Disconnect shows here at once, before the supervisor gets there.</summary>
	public SessionPhase Phase => _requested ?? Supervisor.State.Phase;

	public bool IsConnected => Phase is SessionPhase.Ready or SessionPhase.ReadOnly;

	public event EventHandler? PhaseChanged;

	private void Request(SessionPhase phase)
	{
		lock (_phaseGate)
		{
			_requested = phase;
		}

		PhaseChanged?.Invoke(this, EventArgs.Empty);
	}

	public void ToggleConnection()
	{
		if (IsConnected || Phase == SessionPhase.Connecting)
		{
			Disconnect();
		}
		else
		{
			Connect();
		}
	}

	public void Connect(DeviceIdentity? device = null)
	{
		device ??= Supervisor.Target;
		if (device is null || (IsConnected && device.Address == Supervisor.Target?.Address))
		{
			return;
		}

		_connect.Cancel();
		_connect = new CancellationTokenSource();
		if (IsConnected)
		{
			Supervisor.PauseUntilWake(); // another headset
		}

		Request(SessionPhase.Connecting);
		_ = ConnectCoreAsync(device, _connect.Token);
	}

	/// <summary>Drops the RFCOMM link and switches the Windows audio profiles off (the only way to really disconnect on Windows).</summary>
	public void Disconnect()
	{
		_connect.Cancel();
		_wakeEnabled = false;
		Supervisor.PauseUntilWake();
		Request(SessionPhase.Idle);
		if (Supervisor.Target is { } t)
		{
			_ = SwitchSoundAsync(t.Address, false);
		}
	}

	/// <summary>One change at a time, so a quick Disconnect, Connect or exit can't overtake the one before.</summary>
	private async Task SwitchSoundAsync(ulong address, bool on, bool quiet = false)
	{
		await _soundGate.WaitAsync().ConfigureAwait(false);
		try
		{
			if (!on)
			{
				UpdateSettings(s => s with { SoundOff = (ulong[])[.. s.SoundOff.Where(a => a != address), address] }, notify: false);
			}

			var detail = "simulated";
			var ok = Simulated || await Task.Run(() => WindowsAudioLink.SetEnabled(address, on, out detail)).ConfigureAwait(false);
			AppLog.Write($"Windows sound {(on ? "on" : "off")}: {(ok ? "ok" : "failed")} ({detail})");
			if (ok && on)
			{
				UpdateSettings(s => s with { SoundOff = (ulong[])[.. s.SoundOff.Where(a => a != address)] }, notify: false);
			}
			else if (!ok && !quiet)
			{
				ReportError($"Windows couldn't {(on ? "connect" : "disconnect")} the sound. {detail}");
			}
		}
		finally
		{
			_soundGate.Release();
		}
	}

	/// <summary>Gives Windows its audio back after Disconnect, so the headset also works without this app.</summary>
	private async Task RestoreSoundAsync()
	{
		await _soundGate.WaitAsync().ConfigureAwait(true);
		_soundGate.Release();
		foreach (var address in Current.SoundOff)
		{
			await SwitchSoundAsync(address, true, quiet: true).ConfigureAwait(true);
		}
	}

	private async Task ConnectCoreAsync(DeviceIdentity device, CancellationToken ct)
	{
		try
		{
			// Only when the Windows profiles are off do they have to come up first (3 s); the headset is connected again right after.
			if (Current.SoundOff.Contains(device.Address) || (!Simulated && !await Task.Run(() => WindowsAudioLink.IsEnabled(device.Address), ct).ConfigureAwait(true)))
			{
				await SwitchSoundAsync(device.Address, true).ConfigureAwait(true);
			}

			ct.ThrowIfCancellationRequested();
			_wakeEnabled = Current.AutoConnect;
			Supervisor.Start();
			if (Supervisor.Target?.Address == device.Address)
			{
				Supervisor.Connect();
			}
			else
			{
				await ApplyTargetAsync(device, persist: true, ct).ConfigureAwait(true);
			}
		}
		catch (OperationCanceledException)
		{
			// Disconnect or another Connect took over.
		}
		catch (Exception ex)
		{
			lock (_phaseGate)
			{
				_requested = null;
			}

			PhaseChanged?.Invoke(this, EventArgs.Empty);
			ReportError("Couldn't connect.", ex);
		}
	}

	/// <summary>Forgets only this app's association (last device); Windows pairing is untouched.</summary>
	public void ForgetAssociation()
	{
		_connect.Cancel();
		_wakeEnabled = false;
		Supervisor.PauseUntilWake();
		UpdateSettings(s => s with { LastDeviceAddress = null });
	}

	public void SetAutoConnect(bool value)
	{
		_wakeEnabled = value;
		UpdateSettings(s => s with { AutoConnect = value });
	}

	public void UpdateSettings(Func<AppSettings, AppSettings> change, bool notify = true)
	{
		lock (_settingsGate)
		{
			var next = change(Current);
			if (next == Current)
			{
				return;
			}

			Current = next;
			_saving = _saving.ContinueWith(_ => Save(next), TaskScheduler.Default);
		}

		if (notify)
		{
			Ui.Post(() => SettingsChanged?.Invoke(this, EventArgs.Empty));
		}
	}

	private Task _saving = Task.CompletedTask;

	private void Save(AppSettings settings)
	{
		try
		{
			_settingsStore.Save(settings);
		}
		catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
		{
			ReportError("Couldn't save the settings.", ex);
		}
	}

	public static string FormatAddress(ulong address)
	{
		var hex = address.ToString("X12", CultureInfo.InvariantCulture);
		return string.Join(':', Enumerable.Range(0, 6).Select(i => hex.Substring(i * 2, 2)));
	}

	public async ValueTask DisposeAsync()
	{
		_exit.Cancel();
		_connect.Cancel();
		_windowsBatteryTimer?.Dispose();
		await Supervisor.DisposeAsync().ConfigureAwait(false);
		try
		{
			await RestoreSoundAsync().WaitAsync(TimeSpan.FromSeconds(15)).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			// Still saved in SoundOff; the next start tries again.
		}

		await _saving.ConfigureAwait(false);
		LowLatency.Dispose();
		_devicesTimer?.Dispose();
		_presence?.Dispose();
		_radio?.Dispose();
		await _tap.DisposeAsync().ConfigureAwait(false);
	}

	private async Task<DeviceIdentity?> PickTargetAsync(CancellationToken ct)
	{
		try
		{
			var paired = await _presence!.GetPairedAsync(ct).ConfigureAwait(true);
			if (Current.LastDeviceAddress is { } last && paired.FirstOrDefault(d => d.Address == last) is { } remembered)
			{
				return remembered;
			}

			// m5ctl remembers its last device in the same folder; share it so both tools agree.
			if (TryReadCliLast(out var cli) && paired.FirstOrDefault(d => d.Address == cli) is { } fromCli)
			{
				return fromCli;
			}

			// The user can rename the headset, so the name is only a hint.
			if (paired.FirstOrDefault(d => d.Name?.Contains("MOMENTUM", StringComparison.OrdinalIgnoreCase) == true) is { } byName)
			{
				return byName;
			}

			var connected = paired.Where(d => d.IsConnected).ToList();
			return connected.Count == 1 ? connected[0] : null;
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			ReportError("Couldn't list the paired devices.", ex);
			return null;
		}
	}

	private static bool TryReadCliLast(out ulong address)
	{
		address = 0;
		try
		{
			var path = System.IO.Path.Combine(ClientPaths.AppData, "last-device.txt");
			if (!System.IO.File.Exists(path))
			{
				return false;
			}

			var text = System.IO.File.ReadAllText(path).Trim().Replace(":", string.Empty, StringComparison.Ordinal);
			return ulong.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out address) && address != 0;
		}
		catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}

	private readonly Lock _devicesGate = new();
	private Task<MultipointTable>? _devices;
	private Timer? _devicesTimer;

	public event EventHandler? DevicesChanged;

	public async Task<MultipointTable?> GetDevicesAsync()
	{
		if (Supervisor.Current is not { } session)
		{
			return null;
		}

		Task<MultipointTable> read;
		lock (_devicesGate)
		{
			if (_devices is null || _devices.IsFaulted || _devices.IsCanceled)
			{
				_devices = MultipointReader.ReadAsync(session, CancellationToken.None);
			}

			read = _devices;
		}

		return await read.ConfigureAwait(true);
	}

	private void WatchDevices(ActiveSession session)
	{
		lock (_devicesGate)
		{
			_devices = null;
			_devicesTimer ??= new Timer(_ => DevicesChanged?.Invoke(this, EventArgs.Empty), null, Timeout.Infinite, Timeout.Infinite);
		}

		session.Pipeline.Unsolicited += (_, frame) =>
		{
			// 14xx = connections; one change arrives as several pushes.
			if (frame.Vendor == Protocol.GaiaVendor.Sennheiser && (frame.Command & 0xFF00) == 0x1400)
			{
				lock (_devicesGate)
				{
					_devices = null;
				}

				_devicesTimer!.Change(300, Timeout.Infinite);
			}
		};
	}

	private async Task ApplyTargetAsync(DeviceIdentity target, bool persist, CancellationToken ct)
	{
		Supervisor.SetTarget(target);
		if (_presence is not null)
		{
			_presence.TargetAddress = target.Address;
			try
			{
				await _presence.WatchTargetAsync(target.Address, ct).ConfigureAwait(true);
			}
			catch (Exception ex) when (ex is not OperationCanceledException)
			{
				ReportError("Couldn't watch for the headset.", ex);
			}
		}

		if (persist && !Simulated && Current.LastDeviceAddress != target.Address)
		{
			UpdateSettings(s => s with { LastDeviceAddress = target.Address });
		}
	}

	private void OnSupervisorState(object? sender, SessionState state)
	{
		lock (_phaseGate)
		{
			// Reached. An Idle on the way to Connecting (switching headsets) is not the answer to Connect.
			if (_requested == SessionPhase.Idle || state.Phase != SessionPhase.Idle)
			{
				_requested = null;
			}
		}

		PhaseChanged?.Invoke(this, EventArgs.Empty);
		if (state.Phase is SessionPhase.Ready or SessionPhase.ReadOnly && Supervisor.Current is { } active && !ReferenceEquals(active, _refreshedSession))
		{
			_refreshedSession = active;
			WatchDevices(active);
			_ = Task.Run(async () =>
			{
				try
				{
					await Settings.RefreshAllAsync(CancellationToken.None).ConfigureAwait(false);
					await LowLatency.OnConnectedAsync(CancellationToken.None).ConfigureAwait(false);
				}
				catch (Exception ex) when (ex is not OperationCanceledException)
				{
					ReportError("Couldn't read the headset.", ex);
				}
			});
		}

		if (state.Phase == SessionPhase.Ready && !Simulated && Supervisor.Target is { } t && Current.LastDeviceAddress != t.Address)
		{
			UpdateSettings(s => s with { LastDeviceAddress = t.Address });
		}
	}

	private Task OnUiThreadAsync(Func<Task> work)
	{
		var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		Ui.Post(async () =>
		{
			try
			{
				await work().ConfigureAwait(true);
				tcs.SetResult();
			}
			catch (Exception ex)
			{
				tcs.SetException(ex);
			}
		});
		return tcs.Task;
	}
}
