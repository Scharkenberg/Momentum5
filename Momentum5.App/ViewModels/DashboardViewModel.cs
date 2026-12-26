using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Momentum5.App.Services;
using Momentum5.Client;
using Momentum5.Core.Domain;
using Momentum5.Core.Settings;

namespace Momentum5.App.ViewModels;

public sealed partial class DashboardViewModel : ViewModelBase
{
	private readonly AppServices _services;
	private int _batteryPercent;
	private bool _hasBattery;
	private string? _trustMessage;
	private bool _showGuidance;
	private string _headsetName = "No headset";
	private string _connectedText = string.Empty;
	private int _connLoading;

	public DashboardViewModel(AppServices services)
		: base(services?.Store ?? throw new ArgumentNullException(nameof(services)), services.Ui)
	{
		_services = services;
		Noise = new NoiseViewModel(services);
		Immersive = new SettingViewModel<bool>(Keys.ImmersiveAudio, services.Settings, services.Store, services.Ui, services.ReportError) { Before = on => SoundRules.BeforeImmersiveAsync(services, on) };
		BassBoost = new SettingViewModel<bool>(Keys.BassBoost, services.Settings, services.Store, services.Ui, services.ReportError) { Before = on => SoundRules.BeforeBassAsync(services, on) };
		Status = new ConnectionStatusViewModel(services);
		Status.PropertyChanged += (_, _) =>
		{
			OnPropertyChanged(nameof(StateText));
			OnPropertyChanged(nameof(ConnectText));
		};
		services.Supervisor.StateChanged += OnSupervisorState;
		services.DevicesChanged += OnDevices;
		services.WindowsBatteryChanged += OnWindowsBattery;
		OnStateChanged(services.Store.Current);
		if (services.Supervisor.State.Phase is SessionPhase.Ready or SessionPhase.ReadOnly)
		{
			_ = LoadConnectionsAsync();
		}
	}

	public NoiseViewModel Noise { get; }

	public SettingViewModel<bool> Immersive { get; }

	public SettingViewModel<bool> BassBoost { get; }

	public string HeadsetName
	{
		get => _headsetName;
		private set
		{
			SetProperty(ref _headsetName, value);
		}
	}

	public string ConnectedText
	{
		get => _connectedText;
		private set => SetProperty(ref _connectedText, value);
	}

	public ConnectionStatusViewModel Status { get; }

	public bool HasBattery
	{
		get => _hasBattery;
		private set => SetProperty(ref _hasBattery, value);
	}

	public int BatteryPercent
	{
		get => _batteryPercent;
		private set
		{
			if (SetProperty(ref _batteryPercent, value))
			{
				OnPropertyChanged(nameof(BatteryText));
			}
		}
	}

	public string BatteryText => _hasBattery ? $"{_batteryPercent}%" : string.Empty;

	private ChargingState? _charging;

	public bool IsCharging => _charging == ChargingState.Charging;

	public string BatteryLine => _charging switch { ChargingState.Charging => $"{BatteryText}, charging", ChargingState.Full => $"{BatteryText}, full", _ => BatteryText };

	/// <summary>Empty while connected: the battery and the Disconnect button already say so.</summary>
	public string StateText => Status.Phase == SessionPhase.Ready ? string.Empty : Status.PhaseText;

	public string ConnectText => Status.Phase switch { SessionPhase.Ready or SessionPhase.ReadOnly => "Disconnect", SessionPhase.Connecting => "Cancel", _ => "Connect" };

	public bool CanConnect => _services.Supervisor.Target is not null;

	public string? TrustMessage
	{
		get => _trustMessage;
		private set
		{
			if (SetProperty(ref _trustMessage, value))
			{
				OnPropertyChanged(nameof(ShowTrustBanner));
			}
		}
	}

	public bool ShowTrustBanner => _trustMessage is not null;

	private static bool s_autoOffDismissed;

	public void DismissAutoOff() => s_autoOffDismissed = true;

	public bool AutoOffNever => !s_autoOffDismissed && _services.Store.Current.TryGet(Keys.AutoOff, out var off) && off == AutoOffTimer.Never;

	public bool ShowGuidance
	{
		get => _showGuidance;
		private set => SetProperty(ref _showGuidance, value);
	}

	protected override void OnStateChanged(HeadsetSnapshot snapshot)
	{
		var level = snapshot.TryGet(Keys.BatteryPercent, out var battery) ? battery : _services.WindowsBattery;
		HasBattery = level is not null;
		BatteryPercent = level ?? 0;
		_charging = snapshot.TryGet(Keys.ChargingState, out var cs) ? cs : null;
		OnPropertyChanged(nameof(IsCharging));
		OnPropertyChanged(nameof(BatteryLine));

		var session = snapshot.Session;
		HeadsetName = snapshot.TryGet(Keys.LocalName, out var nm) && nm.Length > 0 ? nm : _services.Supervisor.Target?.Name ?? session?.Model ?? "No headset";
		TrustMessage = session?.Trust switch
		{
			TrustTier.Compatible => $"Firmware {session.Firmware} hasn't been tested. Some things may not work.",
			TrustTier.Unknown => $"Unknown firmware {session.Firmware}. Settings can't be changed.",
			_ => null,
		};

		ShowGuidance = _services.Supervisor.Target is null;
		OnPropertyChanged(nameof(AutoOffNever));
		OnPropertyChanged(nameof(CanConnect));
	}

	protected override void OnDisposed()
	{
		_services.Supervisor.StateChanged -= OnSupervisorState;
		_services.DevicesChanged -= OnDevices;
		_services.WindowsBatteryChanged -= OnWindowsBattery;
		Noise.Dispose();
		Immersive.Dispose();
		BassBoost.Dispose();
		Status.Dispose();
	}

	private void OnSupervisorState(object? sender, SessionState state) =>
		Ui.Post(() =>
		{
			OnStateChanged(_services.Store.Current);
			if (state.Phase is SessionPhase.Ready or SessionPhase.ReadOnly)
			{
				_ = LoadConnectionsAsync();
			}
			else if (state.Phase is SessionPhase.Idle or SessionPhase.RadioOff)
			{
				ConnectedText = string.Empty;
			}
		});

	private void OnWindowsBattery(object? sender, EventArgs e) => Ui.Post(() => OnStateChanged(_services.Store.Current));

	private void OnDevices(object? sender, EventArgs e) => Ui.Post(() => _ = LoadConnectionsAsync());

	public async Task LoadConnectionsAsync()
	{
		if (Interlocked.Exchange(ref _connLoading, 1) == 1)
		{
			return;
		}

		try
		{
			if (await _services.GetDevicesAsync().ConfigureAwait(true) is not { } table)
			{
				return;
			}

			var lines = table.Devices.Where(d => d.IsConnected)
				.Select(d => table.Current == d.Address ? "This PC" : d.Name.Length > 0 ? d.Name : AppServices.FormatAddress(d.Address))
				.ToList();
			ConnectedText = lines.Count > 0 ? string.Join('\n', lines) : string.Empty;
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			ConnectedText = string.Empty;
		}
		finally
		{
			Interlocked.Exchange(ref _connLoading, 0);
		}
	}
}
