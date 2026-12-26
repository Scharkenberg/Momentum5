using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Momentum5.App.Services;
using Momentum5.Client;
using Momentum5.Core.Domain;
using Momentum5.Core.Settings;

namespace Momentum5.App.ViewModels;

public sealed partial class DeviceSettingsViewModel : PageViewModelBase
{
	private static readonly AutoOffTimer[] Options = [AutoOffTimer.Never, AutoOffTimer.Minutes15, AutoOffTimer.Minutes30, AutoOffTimer.Minutes60];

	public DeviceSettingsViewModel(AppServices services)
		: base(services)
	{
		WearDetection = Make(Keys.WearDetection);
		SmartPause = Make(Keys.SmartPause);
		AutoAnswer = Make(Keys.AutoAnswer);
		AutoOff = Make(Keys.AutoOff);
		ComfortCall = Make(Keys.ComfortCall);
		PromptModeSetting = Make(Keys.PromptMode);
		PromptVolume = Make(Keys.PromptVolume);
		BatteryProtection = Make(Keys.BatteryProtection);
		Touch = Make(Keys.TouchControlsEnabled);
		HiRes = Make(Keys.HiResAudio, before: QualityChanging);
		Lossless = Make(Keys.LosslessAudio, before: QualityChanging);
		Watch(WearDetection, nameof(OnHeadOn), nameof(AutoOffEnabled), nameof(AutoOffBlocked));
		Watch(AutoOff, nameof(AutoOffIndex), nameof(AutoOffNever));
		Watch(PromptModeSetting, nameof(PromptUiIndex), nameof(VolumeEnabled), nameof(LanguageEnabled));
		Watch(Touch, nameof(ControlsOn));
	}

	public SettingViewModel<bool> WearDetection { get; }

	public SettingViewModel<bool> SmartPause { get; }

	public SettingViewModel<bool> AutoAnswer { get; }

	public SettingViewModel<AutoOffTimer> AutoOff { get; }

	public SettingViewModel<bool> ComfortCall { get; }

	public SettingViewModel<PromptMode> PromptModeSetting { get; }

	public SettingViewModel<sbyte> PromptVolume { get; }

	public SettingViewModel<bool> BatteryProtection { get; }

	public SettingViewModel<bool> Touch { get; }

	public SettingViewModel<bool> HiRes { get; }

	public SettingViewModel<bool> Lossless { get; }

	public string LowLatencyText => Services.LowLatency.IsOn ? "On" : Services.LowLatency.Allowed ? "Off" : "Waiting for firmware";

	public bool HasNewFirmware => Services.LowLatency.NewFirmware is not null;

	public string NewFirmwareText => $"Firmware {Services.LowLatency.NewFirmware} is new to this app. Low latency may work now.";

	public string CodecText => Services.Store.Current.TryGet(Keys.Codec, out var c)
		? Join(AudioCodecs.Name(c), AudioCodecs.IsStream(c) && Services.Store.Current.TryGet(Keys.SampleRate, out var hz) ? AudioCodecs.Rate(hz) : string.Empty)
		: "Unknown";

	public string MicText => Services.Store.Current.TryGet(Keys.MicCodec, out var m) && AudioCodecs.IsStream(m.Codec) ? Join(AudioCodecs.Name(m.Codec), AudioCodecs.Rate(m.SampleRate))
		: Services.Store.Current.TryGet(Keys.Codec, out _) ? "Not in use" : "Unknown";

	public string LanguageText => Services.Store.Current.TryGet(Keys.PromptLanguage, out var l) ? l.ToString() : "Unknown";

	private static string Join(string a, string b) => b.Length == 0 ? a : $"{a}, {b}";

	/// <summary>Hi-Res and Lossless can't run in low latency mode, so turning one on leaves it first.</summary>
	private async Task QualityChanging(bool value)
	{
		if (value && Services.LowLatency.IsOn)
		{
			await Services.LowLatency.SetAsync(false, CancellationToken.None, restore: false).ConfigureAwait(true);
		}

		Services.MarkRestartNeeded();
	}

	public static IReadOnlyList<InfoRow> GeneralGestures { get; } =
	(InfoRow[])[
		new("Slide up or down", "Volume"),
		new("Tap twice", "Transparency on or off"),
		new("Spread", "More transparency"),
		new("Pinch", "Less transparency"),
		new("Tap twice, two fingers", "Immersive audio"),
	];

	public static IReadOnlyList<InfoRow> MusicGestures { get; } =
	(InfoRow[])[
		new("Tap", "Play or pause"),
		new("Slide forward", "Next track"),
		new("Slide back", "Previous track"),
		new("Slide and hold", "Fast forward or rewind"),
	];

	public static IReadOnlyList<InfoRow> CallGestures { get; } =
	(InfoRow[])[
		new("Slide forward", "Accept"),
		new("Slide back", "End"),
		new("Hold 2 seconds", "Reject"),
		new("Tap twice", "Hold, or switch calls"),
		new("Press the button", "Mute or unmute"),
	];

	public bool OnHeadOn => WearDetection.Value;

	public bool AutoOffEnabled => AutoOff.IsEnabled && WearDetection.Value;

	/// <summary>The timer is off only because on-head detection is.</summary>
	public bool AutoOffBlocked => AutoOff.IsEnabled && !WearDetection.Value;

	public bool AutoOffNever => AutoOff.IsAvailable && AutoOff.Value == AutoOffTimer.Never;

	public int AutoOffIndex
	{
		get => AutoOff.IsAvailable ? Array.IndexOf(Options, AutoOff.Value) : -1;
		set
		{
			if (value >= 0 && value < Options.Length)
			{
				AutoOff.Value = Options[value];
			}
		}
	}

	/// <summary>Display order of the official app: Tone and voice, Tone only, Off.</summary>
	public int PromptUiIndex
	{
		get => PromptModeSetting.IsAvailable ? 2 - (int)PromptModeSetting.Value : -1;
		set
		{
			if (value is >= 0 and <= 2)
			{
				PromptModeSetting.Value = (PromptMode)(2 - value);
			}
		}
	}

	public bool VolumeEnabled => PromptVolume.IsEnabled && (int)PromptModeSetting.Value != 0;

	public bool LanguageEnabled => (int)PromptModeSetting.Value == 2;

	public bool ControlsOn => Touch.Value;

	public string FirmwareText => Services.Store.Current.Session?.Firmware is { Length: > 0 } f ? f : "Unknown";

	public string FirmwareLine => $"Firmware {FirmwareText}";

	public string NameText => Services.Store.Current.TryGet(Keys.LocalName, out var n) && n.Length > 0 ? n : Services.Supervisor.Target?.Name ?? "No headset";

	protected override void OnStateChanged(HeadsetSnapshot snapshot)
	{
		foreach (var name in new[]
		{
			nameof(OnHeadOn), nameof(AutoOffEnabled), nameof(AutoOffIndex), nameof(AutoOffNever), nameof(PromptUiIndex), nameof(VolumeEnabled),
			nameof(LanguageEnabled), nameof(ControlsOn),
			nameof(FirmwareText), nameof(NameText), nameof(CodecText), nameof(MicText), nameof(LanguageText), nameof(AutoOffBlocked), nameof(LowLatencyText), nameof(HasNewFirmware), nameof(NewFirmwareText), nameof(FirmwareLine),
		})
		{
			OnPropertyChanged(name);
		}
	}

	private void Watch<T>(SettingViewModel<T> vm, params string[] names) =>
		vm.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName is nameof(vm.Value) or nameof(vm.IsEnabled))
			{
				foreach (var n in names)
				{
					OnPropertyChanged(n);
				}
			}
		};
}
