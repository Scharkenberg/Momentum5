using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Momentum5.App.Hotkeys;
using Momentum5.App.Services;
using Momentum5.App.Zones;
using Momentum5.Client;
using Windows.ApplicationModel;

namespace Momentum5.App.ViewModels;

public sealed record ZoneRow(LocationZone Zone)
{
	public string Title => Zone.Name;

	public string EditName => $"Edit {Zone.Name}";

	public string RemoveName => $"Remove {Zone.Name}";

	public string Detail => string.Create(CultureInfo.InvariantCulture, $"{Zone.RadiusMeters:0} m around {Zone.Latitude:0.###} {Zone.Longitude:0.###}\nArriving: {ZoneService.Describe(Zone.Mode, Zone.Preset)}\nLeaving: {ZoneService.Describe(Zone.LeaveMode, Zone.LeavePreset)}");
}

public sealed record HotkeyRow(QuickAction Action, string Label);

public sealed partial class SettingsViewModel : ObservableObject, IDisposable
{
	public const string DevModePhrase = "MOMENTUM5";
	private readonly AppServices _services;
	private bool _loading;

	public SettingsViewModel(AppServices services)
	{
		_services = services;
		UnlockCommand = new RelayCommand(Unlock, () => string.Equals(UnlockText.Trim(), DevModePhrase, StringComparison.Ordinal));
		ResetHotkeysCommand = new RelayCommand(() =>
		{
			Update(s => s with { Hotkeys = new Dictionary<string, string>() });
			LoadHotkeys();
		});
		AddZoneCommand = new RelayCommand(AddZone);
		NewZoneCommand = new RelayCommand(NewZone);
		CancelZoneCommand = new RelayCommand(() =>
		{
			EditingZone = false;
			ZoneMessage = string.Empty;
		});
		RemoveZoneCommand = new RelayCommand<ZoneRow>(RemoveZone);
		UseCurrentLocationCommand = new AsyncRelayCommand(UseCurrentLocationAsync);
		_services.SettingsChanged += OnChanged;
		if (App.Hotkeys is { } h)
		{
			h.StatusChanged += OnHotkeyStatus;
		}

		Load();
		if (Autostart.Available)
		{
			_ = ShowAutostartAsync(Autostart.GetAsync());
		}
	}

	public IRelayCommand UnlockCommand { get; }

	public IRelayCommand NewZoneCommand { get; }

	public IRelayCommand CancelZoneCommand { get; }

	public IRelayCommand ResetHotkeysCommand { get; }

	public IRelayCommand AddZoneCommand { get; }

	public IRelayCommand<ZoneRow> RemoveZoneCommand { get; }

	public IAsyncRelayCommand UseCurrentLocationCommand { get; }

	public ObservableCollection<ZoneRow> Zones { get; } = [];

	public ObservableCollection<string> PresetNames { get; } = [];

	public IReadOnlyList<HotkeyRow> HotkeyRows { get; } =
	(HotkeyRow[])[
		new(QuickAction.Anc, "Noise cancelling"),
		new(QuickAction.Transparency, "Transparency"),
		new(QuickAction.Immersive, "Immersive audio"),
	];

	public string[] HotkeyGestures { get; } = new string[3];

	public string AncGesture
	{
		get => HotkeyGestures[0];
		set => SetGesture(0, value, nameof(AncGesture));
	}

	public string TransparencyGesture
	{
		get => HotkeyGestures[1];
		set => SetGesture(1, value, nameof(TransparencyGesture));
	}

	public string ImmersiveGesture
	{
		get => HotkeyGestures[2];
		set => SetGesture(2, value, nameof(ImmersiveGesture));
	}

	public string AncStatus => Problem(QuickAction.Anc);

	public string TransparencyStatus => Problem(QuickAction.Transparency);

	public string ImmersiveStatus => Problem(QuickAction.Immersive);

	private static string Problem(QuickAction action) =>
		App.Hotkeys?.Status.TryGetValue(action, out var s) == true && s is not ("Registered" or "Disabled") ? s : string.Empty;

	private void HotkeyStatusChanged()
	{
		OnPropertyChanged(nameof(AncStatus));
		OnPropertyChanged(nameof(TransparencyStatus));
		OnPropertyChanged(nameof(ImmersiveStatus));
	}

	public string AboutText => $"Momentum5 {typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3)}{(_services.Simulated ? ", simulator" : string.Empty)}";

	[ObservableProperty]
	public partial int ThemeIndex { get; set; }

	public bool CanAutostart => Autostart.Available;

	[ObservableProperty]
	public partial bool StartWithWindows { get; set; }

	[ObservableProperty]
	public partial string StartWarning { get; set; } = string.Empty;

	partial void OnStartWithWindowsChanged(bool value) => Write(() => _ = ShowAutostartAsync(Autostart.SetAsync(value)));

	private async Task ShowAutostartAsync(Task<StartupTaskState> change)
	{
		var state = await change;
		_loading = true;
		StartWithWindows = state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
		_loading = false;
		StartWarning = state is StartupTaskState.DisabledByUser ? "Turned off in Task Manager. Turn it on there, under Startup apps." : string.Empty;
	}

	[ObservableProperty]
	public partial bool CloseToTray { get; set; }

	[ObservableProperty]
	public partial bool CompactMode { get; set; }

	[ObservableProperty]
	public partial bool TrayFlyout { get; set; }

	[ObservableProperty]
	public partial bool NotifyConnected { get; set; }

	[ObservableProperty]
	public partial bool NotifyDisconnected { get; set; }

	[ObservableProperty]
	public partial bool NotifyBatteryLow { get; set; }

	[ObservableProperty]
	public partial bool NotifyReadOnly { get; set; }

	[ObservableProperty]
	public partial bool NotifyCharging { get; set; }

	[ObservableProperty]
	public partial bool DevModeUnlocked { get; set; }

	[ObservableProperty]
	public partial string UnlockText { get; set; } = string.Empty;

	[ObservableProperty]
	public partial bool DevAsking { get; set; }

	partial void OnDevModeUnlockedChanged(bool value) => OnPropertyChanged(nameof(DevSwitch));

	[ObservableProperty]
	public partial bool ZonesEnabled { get; set; }

	[ObservableProperty]
	public partial string NewZoneName { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string NewZoneLatitude { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string NewZoneLongitude { get; set; } = string.Empty;

	[ObservableProperty]
	public partial double NewZoneRadius { get; set; } = 200;

	[ObservableProperty]
	public partial int NewZoneModeIndex { get; set; }

	[ObservableProperty]
	public partial string? NewZonePreset { get; set; }

	[ObservableProperty]
	public partial int NewZoneLeaveModeIndex { get; set; }

	[ObservableProperty]
	public partial string? NewZoneLeavePreset { get; set; }

	[ObservableProperty]
	public partial bool NewZoneNotify { get; set; } = true;

	[ObservableProperty]
	public partial bool EditingZone { get; set; }

	private LocationZone? _editing;

	public string ZoneFormTitle => _editing is null ? "New place" : "Edit place";

	private const string KeepPreset = "Keep";

	private static readonly string?[] ZoneModes = [null, "Adaptive", "Custom", "Transparency", "Off"];

	[ObservableProperty]
	public partial string ZoneMessage { get; set; } = string.Empty;

	partial void OnThemeIndexChanged(int value) => Update(s => s with { Theme = (AppTheme)Math.Clamp(value, 0, 2) });

	partial void OnCloseToTrayChanged(bool value) => Update(s => s with { CloseToTray = value });

	partial void OnCompactModeChanged(bool value) => Update(s => s with { CompactMode = value });

	partial void OnTrayFlyoutChanged(bool value) => Update(s => s with { TrayFlyout = value });

	partial void OnNotifyConnectedChanged(bool value) => Update(s => s with { Notifications = s.Notifications with { Connected = value } });

	partial void OnNotifyDisconnectedChanged(bool value) => Update(s => s with { Notifications = s.Notifications with { Disconnected = value } });

	partial void OnNotifyBatteryLowChanged(bool value) => Update(s => s with { Notifications = s.Notifications with { BatteryLow = value } });

	partial void OnNotifyReadOnlyChanged(bool value) => Update(s => s with { Notifications = s.Notifications with { FirmwareChanged = value } });

	partial void OnNotifyChargingChanged(bool value) => Update(s => s with { Notifications = s.Notifications with { Charging = value } });

	partial void OnZonesEnabledChanged(bool value) => Update(s => s with { ZonesEnabled = value });

	partial void OnUnlockTextChanged(string value) => UnlockCommand.NotifyCanExecuteChanged();

	private void Write(Action action)
	{
		if (!_loading)
		{
			action();
		}
	}

	private void Update(Func<AppSettings, AppSettings> change) => Write(() => _services.UpdateSettings(change));

	public bool DevSwitch
	{
		get => DevModeUnlocked || DevAsking;
		set
		{
			if (value == DevSwitch)
			{
				return;
			}

			DevAsking = value;
			if (!value)
			{
				UnlockText = string.Empty;
				Update(s => s with { DevModeUnlocked = false });
			}

			OnPropertyChanged(nameof(DevSwitch));
		}
	}

	private void Unlock()
	{
		if (string.Equals(UnlockText.Trim(), DevModePhrase, StringComparison.Ordinal))
		{
			DevAsking = false;
			Update(s => s with { DevModeUnlocked = true });
			UnlockText = string.Empty;
		}
	}

	private void SetGesture(int index, string value, string property)
	{
		if (HotkeyGestures[index] != value)
		{
			HotkeyGestures[index] = value ?? string.Empty;
			OnPropertyChanged(property);
			ApplyHotkeys();
		}
	}

	private void LoadHotkeys()
	{
		for (var i = 0; i < HotkeyRows.Count; i++)
		{
			HotkeyGestures[i] = HotkeyService.GestureFor(_services, HotkeyRows[i].Action);
		}

		OnPropertyChanged(nameof(AncGesture));
		OnPropertyChanged(nameof(TransparencyGesture));
		OnPropertyChanged(nameof(ImmersiveGesture));
		HotkeyStatusChanged();
	}

	private void ApplyHotkeys()
	{
		var dict = new Dictionary<string, string>();
		for (var i = 0; i < HotkeyRows.Count; i++)
		{
			dict[QuickActions.Id(HotkeyRows[i].Action)] = HotkeyGestures[i].Trim();
		}

		_services.UpdateSettings(s => s with { Hotkeys = dict });
	}

	private void OnHotkeyStatus(object? sender, EventArgs e) => _services.Ui.Post(HotkeyStatusChanged);

	private void OnChanged(object? sender, EventArgs e) => Load();

	private void Load()
	{
		_loading = true;
		try
		{
			var s = _services.Current;
			ThemeIndex = (int)s.Theme;
			CloseToTray = s.CloseToTray;
			CompactMode = s.CompactMode;
			TrayFlyout = s.TrayFlyout;
			NotifyConnected = s.Notifications.Connected;
			NotifyDisconnected = s.Notifications.Disconnected;
			NotifyBatteryLow = s.Notifications.BatteryLow;
			NotifyReadOnly = s.Notifications.FirmwareChanged;
			NotifyCharging = s.Notifications.Charging;
			DevModeUnlocked = s.DevModeUnlocked;
			ZonesEnabled = s.ZonesEnabled;
			Zones.Clear();
			foreach (var z in s.Zones)
			{
				Zones.Add(new ZoneRow(z));
			}

			if (PresetNames.Count == 0)
			{
				PresetNames.Add(KeepPreset);
				foreach (var p in new PresetsViewModel(_services).Items)
				{
					PresetNames.Add(p.Name);
				}

				NewZonePreset = NewZoneLeavePreset = KeepPreset;
			}

			LoadHotkeys();
		}
		finally
		{
			_loading = false;
		}
	}

	private void AddZone()
	{
		if (string.IsNullOrWhiteSpace(NewZoneName)
			|| !TryDegrees(NewZoneLatitude, out var lat) || lat is < -90 or > 90
			|| !TryDegrees(NewZoneLongitude, out var lon) || lon is < -180 or > 180
			|| NewZoneRadius is < 20 or > 50_000)
		{
			ZoneMessage = "Enter a name, a latitude, a longitude and a radius from 20 to 50000 metres.";
			return;
		}

		var zone = new LocationZone(
			NewZoneName.Trim(), lat, lon, NewZoneRadius, Preset(NewZonePreset), ZoneModes[Math.Max(0, NewZoneModeIndex)],
			Preset(NewZoneLeavePreset), ZoneModes[Math.Max(0, NewZoneLeaveModeIndex)], NewZoneNotify);
		_services.UpdateSettings(s => s with { Zones = (LocationZone[])[.. s.Zones.Where(z => z != _editing && !string.Equals(z.Name, zone.Name, StringComparison.OrdinalIgnoreCase)), zone] });
		ZoneMessage = $"Saved {zone.Name}.";
		EditingZone = false;

		static bool TryDegrees(string text, out double value) =>
			double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

		static string? Preset(string? name) => string.IsNullOrEmpty(name) || name == KeepPreset ? null : name;
	}

	private void NewZone()
	{
		_editing = null;
		NewZoneName = NewZoneLatitude = NewZoneLongitude = ZoneMessage = string.Empty;
		NewZoneRadius = 200;
		NewZoneModeIndex = NewZoneLeaveModeIndex = 0;
		NewZonePreset = NewZoneLeavePreset = KeepPreset;
		NewZoneNotify = true;
		OnPropertyChanged(nameof(ZoneFormTitle));
		EditingZone = true;
	}

	public void EditZone(ZoneRow row)
	{
		var z = _editing = row.Zone;
		ZoneMessage = string.Empty;
		OnPropertyChanged(nameof(ZoneFormTitle));
		EditingZone = true;
		NewZoneName = z.Name;
		NewZoneLatitude = z.Latitude.ToString("0.#####", CultureInfo.InvariantCulture);
		NewZoneLongitude = z.Longitude.ToString("0.#####", CultureInfo.InvariantCulture);
		NewZoneRadius = z.RadiusMeters;
		NewZoneModeIndex = Mode(z.Mode);
		NewZoneLeaveModeIndex = Mode(z.LeaveMode);
		NewZonePreset = Known(z.Preset);
		NewZoneLeavePreset = Known(z.LeavePreset);
		NewZoneNotify = z.Notify;

		static int Mode(string? mode) => Math.Max(0, Array.IndexOf(ZoneModes, mode == "Anc" ? "Adaptive" : mode));
		string Known(string? name) => name is not null && PresetNames.Contains(name) ? name : KeepPreset;
	}

	private void RemoveZone(ZoneRow? row)
	{
		if (row is not null)
		{
			_services.UpdateSettings(s => s with { Zones = (LocationZone[])[.. s.Zones.Where(z => z != row.Zone)] });
		}
	}

	private async Task UseCurrentLocationAsync()
	{
		if (App.Zones is null)
		{
			ZoneMessage = "Location isn't available.";
			return;
		}

		if (await App.Zones.CurrentPositionAsync() is { } p)
		{
			NewZoneLatitude = p.Latitude.ToString("0.#####", CultureInfo.InvariantCulture);
			NewZoneLongitude = p.Longitude.ToString("0.#####", CultureInfo.InvariantCulture);
			ZoneMessage = string.Empty;
		}
		else
		{
			ZoneMessage = "No location. In Windows Settings, allow desktop apps to use location.";
		}
	}

	public void Dispose()
	{
		_services.SettingsChanged -= OnChanged;
		if (App.Hotkeys is { } h)
		{
			h.StatusChanged -= OnHotkeyStatus;
		}
	}
}
