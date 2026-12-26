namespace Momentum5.Core.Settings;

public static partial class Keys
{
	/// <summary>Raw bytes; the format isn't decoded.</summary>
	public static SettingKey<byte[]> MmiConfig(int index) => new(nameof(MmiConfig), index);

	/// <summary>Raw bytes; a bool on the MOMENTUM 4, not verified on the M5.</summary>
	public static readonly SettingKey<byte[]> MmiIsDefault = new(nameof(MmiIsDefault));
}
