using System.Text.Json.Serialization;
using Momentum5.Core.Domain;

namespace Momentum5.Client;

public enum AppTheme
{
	System,
	Light,
	Dark,
}

public sealed record NotificationFlags(bool Connected = false, bool Disconnected = false, bool BatteryLow = false, bool FirmwareChanged = false, bool Charging = false);

/// <summary>Modes are "Adaptive", "Custom", "Transparency", "Off", "Anc" (old), or null for no change. The Leave values apply when the place is left.</summary>
public sealed record LocationZone(
	string Name, double Latitude, double Longitude, double RadiusMeters, string? Preset = null, string? Mode = null,
	string? LeavePreset = null, string? LeaveMode = null, bool Notify = true);

/// <summary>A copy of the headset's personal profile.</summary>
public sealed record PersonalProfile(DateTimeOffset Saved, FloatSet Thresholds, FloatSet Ratios, PersonalGains Gains);

public sealed record LastSeenAt(DateTimeOffset Time, double? Latitude, double? Longitude);

/// <summary>X to Height are DIPs from the work area of the saved monitor; the Abs values are pixels, for when that monitor is gone.</summary>
public sealed record WindowPlacement(
	double X,
	double Y,
	double Width,
	double Height,
	bool Maximized,
	string? MonitorId,
	string? MonitorPnp,
	int AbsLeft,
	int AbsTop,
	int AbsWidth,
	int AbsHeight);

public sealed record AppSettings
{
	public const int CurrentSchemaVersion = 2;

	public int SchemaVersion { get; init; } = CurrentSchemaVersion;

	public ulong? LastDeviceAddress { get; init; }

	public bool AutoConnect { get; init; } = true;

	/// <summary>Headsets whose Windows audio was switched off by Disconnect. It outlives the app, so it is switched on again at exit, or at the next start.</summary>
	public IReadOnlyList<ulong> SoundOff { get; init; } = [];

	public AppTheme Theme { get; init; } = AppTheme.System;

	public bool DevModeUnlocked { get; init; }

	public bool AnonymizeDiagnostics { get; init; } = true;

	public bool CloseToTray { get; init; }

	public bool CompactMode { get; init; }

	public bool TrayFlyout { get; init; } = true;

	/// <summary>The M5 reads anti-wind Auto back as Max, so which of the two was chosen is remembered here.</summary>
	public bool AntiWindAuto { get; init; }

	public WindowPlacement? Window { get; init; }

	public WindowPlacement? CompactWindow { get; init; }

	public NotificationFlags Notifications { get; init; } = new();

	/// <summary>Modes are "Adaptive", "Custom", "Transparency", "Off", "Anc" (old), or null for no change.</summary>
	public bool ZonesEnabled { get; init; }

	public IReadOnlyList<LocationZone> Zones { get; init; } = [];

	public IReadOnlyList<string> HiddenPresets { get; init; } = [];

	public IReadOnlyList<string> PresetOrder { get; init; } = [];

	public IReadOnlyList<PersonalProfile> PersonalProfiles { get; init; } = [];

	public LastSeenAt? LastSeen { get; init; }

	/// <summary>Firmware 6.21.5 is suspected of draining the battery in this mode.</summary>
	public bool LowLatencyAllowed { get; init; }

	/// <summary>Set while low latency is on, so an interrupted run can still be undone.</summary>
	public LowLatencyRestore? LowLatencyRestore { get; init; }

	public string? LowLatencyFirmwareSeen { get; init; }

	/// <summary>Action id → gesture, e.g. "toggleAnc" → "Ctrl+Alt+N".</summary>
	public IReadOnlyDictionary<string, string> Hotkeys { get; init; } = new Dictionary<string, string>();
}

public sealed record EqPreset(string Name, double[] Gains, bool Bass, SoundMode Mode);

internal sealed record PresetFile(int SchemaVersion, List<EqPreset> Presets);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(PresetFile))]
internal sealed partial class ClientJsonContext : JsonSerializerContext
{
}
