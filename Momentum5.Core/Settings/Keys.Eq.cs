using Momentum5.Core.Domain;

namespace Momentum5.Core.Settings;

public static partial class Keys
{
	public static readonly SettingKey<EqConfig> EqConfig = new(nameof(EqConfig));
	public static readonly SettingKey<IReadOnlyList<double>> EqAllGains = new(nameof(EqAllGains));
	public static readonly SettingKey<bool> BassBoost = new(nameof(BassBoost));
	public static readonly SettingKey<SoundMode> SoundMode = new(nameof(SoundMode));
	public static readonly SettingKey<PersonalState> PersonalizationState = new(nameof(PersonalizationState));

	/// <summary>Compressor thresholds in dB: lower and upper for each of the three ranges.</summary>
	public static readonly SettingKey<FloatSet> PersonalThresholds = new(nameof(PersonalThresholds));

	/// <summary>Compressor and gate ratio for each of the three ranges.</summary>
	public static readonly SettingKey<FloatSet> PersonalRatios = new(nameof(PersonalRatios));

	/// <summary>Gain in dB per range, plus the position picked on the official app's fine-tuning grid.</summary>
	public static readonly SettingKey<PersonalGains> PersonalGains = new(nameof(PersonalGains));

	public static SettingKey<double> EqBand(int index) => new(nameof(EqBand), index);

	public static SettingKey<int> EqBandFreq(int index) => new(nameof(EqBandFreq), index);

	/// <summary>In 1/4096, so 2048 = 0.5. Read only.</summary>
	public static SettingKey<int> EqBandQ(int index) => new(nameof(EqBandQ), index);

	/// <summary>The M5 reports 14 for every band, meaning unknown. Read only.</summary>
	public static SettingKey<int> EqBandFilterType(int index) => new(nameof(EqBandFilterType), index);
}
