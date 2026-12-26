using Momentum5.Core.Settings;

namespace Momentum5.Protocol.Bindings;

/// <summary>Read only. GET 1601 takes [button][pattern]: right = 0, left = 1, patterns count from 1. Not yet tried on the headset.</summary>
public static class MmiBindings
{
	public static IReadOnlyList<(byte Value, string Name)> Patterns { get; } =
	[
		(1, "Tap"), (2, "Double tap"), (3, "Triple tap"), (4, "Long press"),
		(15, "Swipe forward"), (16, "Swipe back"), (17, "Swipe up"), (18, "Swipe down"),
	];

	private static readonly byte[] ButtonZero = [0x00];

	public static IReadOnlyList<ISettingBinding> All { get; } = Build();

	private static List<ISettingBinding> Build() =>
	[
		Bind.Create(
			Keys.MmiConfig(1), SettingGroup.Device, 0x1601, null, PayloadFormat.Of(Codecs.RawBytes),
			selector: ButtonZero, indexed: true,
			samples: [Convert.FromHexString("000101"), Convert.FromHexString("000201")]),

		Bind.Create(Keys.MmiIsDefault, SettingGroup.Device, 0x1605, null, Codecs.RawBytes, samples: [Convert.FromHexString("01")]),
	];
}
