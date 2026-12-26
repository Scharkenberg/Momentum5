using Momentum5.Core.Domain;

namespace Momentum5.Core.Settings;

public static partial class Keys
{
	public static readonly SettingKey<bool> ImmersiveAudio = new(nameof(ImmersiveAudio));
	public static readonly SettingKey<bool> HeadTracking = new(nameof(HeadTracking));

	/// <summary>Room simulation of immersive audio, 0 (off) .. 100. In the official app's code, but not shown for the M5.</summary>
	public static readonly SettingKey<int> RoomEffect = new(nameof(RoomEffect));

	/// <summary>Push only, while the orientation stream runs (3608 / 3609).</summary>
	public static readonly SettingKey<HeadOrientation> HeadOrientation = new(nameof(HeadOrientation));
	public static readonly SettingKey<bool> WearDetection = new(nameof(WearDetection));
	public static readonly SettingKey<byte> PhysicalState = new(nameof(PhysicalState));
	public static readonly SettingKey<bool> AutoAnswer = new(nameof(AutoAnswer));
	public static readonly SettingKey<bool> SmartPause = new(nameof(SmartPause));
	public static readonly SettingKey<bool> ComfortCall = new(nameof(ComfortCall));

	/// <summary>True = touch controls on. Raw command 1606 is "locked" (1 = locked), so the binding inverts it.</summary>
	public static readonly SettingKey<bool> TouchControlsEnabled = new(nameof(TouchControlsEnabled));

	public static readonly SettingKey<PromptMode> PromptMode = new(nameof(PromptMode));

	/// <summary>0 (off) .. 4.</summary>
	public static readonly SettingKey<byte> PhoneCallTransparency = new(nameof(PhoneCallTransparency));

	/// <summary>Voice prompt volume, dB, about -20 .. +6.</summary>
	public static readonly SettingKey<sbyte> PromptVolume = new(nameof(PromptVolume));

	public static readonly SettingKey<PromptLanguage> PromptLanguage = new(nameof(PromptLanguage));

	/// <summary>Hi-Res 24 bit / 96 kHz. The wire value is inverted (0 = on). Takes effect after a restart.</summary>
	public static readonly SettingKey<bool> HiResAudio = new(nameof(HiResAudio));

	/// <summary>aptX Lossless 16 bit / 44.1 kHz. Takes effect after a restart.</summary>
	public static readonly SettingKey<bool> LosslessAudio = new(nameof(LosslessAudio));

	public static readonly SettingKey<bool> Multipoint = new(nameof(Multipoint));
	public static readonly SettingKey<bool> LowLatency = new(nameof(LowLatency));
	public static readonly SettingKey<byte> Codec = new(nameof(Codec));
	public static readonly SettingKey<uint> SampleRate = new(nameof(SampleRate));
	public static readonly SettingKey<MicCodec> MicCodec = new(nameof(MicCodec));
}
