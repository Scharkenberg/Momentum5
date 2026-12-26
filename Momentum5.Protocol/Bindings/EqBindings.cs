using System.Buffers.Binary;
using Momentum5.Core.Domain;
using Momentum5.Core.Settings;

namespace Momentum5.Protocol.Bindings;

public static class EqBindings
{
	private const byte OutOfRange = 0x83;
	private static readonly TimeSpan Grace = TimeSpan.FromSeconds(2);

	private static readonly IPayloadFormat<EqConfig> ConfigFormat =
		PayloadFormat.Create<EqConfig>(DecodeConfig, EncodeConfig);

	private static readonly IPayloadFormat<double> BandFormat =
		PayloadFormat.Create<double>(DecodeBand, EncodeBand);

	private static readonly IPayloadFormat<IReadOnlyList<double>> AllGainsFormat =
		PayloadFormat.Create<IReadOnlyList<double>>(DecodeAllGains, EncodeAllGains);

	private static readonly IPayloadFormat<int> FreqFormat =
		PayloadFormat.Create<int>(DecodeFreq, EncodeFreq);

	// 100F answers [band][type].
	private static readonly IPayloadFormat<int> FilterFormat =
		PayloadFormat.Create<int>(DecodeFilter, EncodeFilter);

	private static readonly IPayloadFormat<SoundMode> SoundModeFormat =
		PayloadFormat.Create<SoundMode>(DecodeSoundMode, EncodeSoundMode);

	private static readonly IPayloadFormat<FloatSet> FloatSetFormat =
		PayloadFormat.Create<FloatSet>(DecodeFloats, EncodeFloats);

	private static readonly IPayloadFormat<PersonalGains> PersonalGainsFormat =
		PayloadFormat.Create<PersonalGains>(DecodePersonalGains, EncodePersonalGains);

	public static IReadOnlyList<ISettingBinding> All { get; } = Build();

	private static List<ISettingBinding> Build() =>
	[
		Bind.Create(
			Keys.EqConfig, SettingGroup.Eq, 0x1000, null, ConfigFormat, samples: [new EqConfig(8, -6.0, 6.0)]),
		Bind.Create(
			Keys.EqBand(0), SettingGroup.Eq, 0x1002, 0x1001, BandFormat, indexed: true, busyGrace: Grace,
			errorMapper: MapBandError, samples: [0.0, 0.1, -6.0, 6.0]),
		Bind.Create(
			Keys.EqAllGains, SettingGroup.Eq, 0x1003, null, AllGainsFormat,
			selector: Bind.ZeroSelector, samples: [new double[8]]),
		Bind.Create(
			Keys.EqBandFreq(0), SettingGroup.Eq, 0x100B, null, FreqFormat, indexed: true,
			errorMapper: MapBandError, samples: [90, 325, 1500, 2500, 4500, 8000, 13000, 16000]),
		Bind.Create(
			Keys.EqBandQ(0), SettingGroup.Eq, 0x100D, null, FreqFormat, indexed: true,
			errorMapper: MapBandError, samples: [2048, 2908]),
		Bind.Create(
			Keys.EqBandFilterType(0), SettingGroup.Eq, 0x100F, null, FilterFormat, indexed: true,
			errorMapper: MapBandError, samples: [14]),
		Bind.Create(Keys.BassBoost, SettingGroup.Eq, 0x1009, 0x1008, Codecs.Bool, samples: [false, true]),
		Bind.Create(
			Keys.SoundMode, SettingGroup.Sound, 0x0804, 0x0803, SoundModeFormat, push: 0x0884,
			busyGrace: Grace, samples: [SoundMode.GraphicEq, SoundMode.Off, SoundMode.SpeechClarity]),
		Bind.Create(
			Keys.PersonalizationState, SettingGroup.Sound, 0x2001, null, Codecs.ByteEnum<PersonalState>(), push: 0x2081,
			samples: [PersonalState.Standby, PersonalState.None, PersonalState.Active]),
		Bind.Create(
			Keys.PersonalThresholds, SettingGroup.Sound, 0x2003, 0x2002, FloatSetFormat,
			samples: [new FloatSet(-61, -25, -62, -26, -63, -27)]),
		Bind.Create(
			Keys.PersonalRatios, SettingGroup.Sound, 0x2005, 0x2004, FloatSetFormat,
			samples: [new FloatSet(1.3f, 1.2f, 1, 1, 1, 1)]),
		Bind.Create(
			Keys.PersonalGains, SettingGroup.Sound, 0x2007, 0x2006, PersonalGainsFormat,
			samples: [new PersonalGains(1, 0, 3, 7, 6)]),
	];

	private static Exception? MapBandError(byte reason, int index) =>
		reason == OutOfRange ? new EqBandOutOfRangeException(index) : null;

	private static bool DecodeConfig(ReadOnlySpan<byte> payload, int index, out EqConfig value)
	{
		if (payload.Length >= 3)
		{
			value = new EqConfig(payload[0], unchecked((sbyte)payload[1]) / 10.0, unchecked((sbyte)payload[2]) / 10.0);
			return true;
		}

		value = new EqConfig(0, 0, 0);
		return false;
	}

	private static bool EncodeConfig(EqConfig value, int index, out byte[] payload, out string? error)
	{
		payload = [(byte)value.Bands, unchecked((byte)(sbyte)Math.Round(value.MinDb * 10)), unchecked((byte)(sbyte)Math.Round(value.MaxDb * 10)), 0, 0];
		error = null;
		return true;
	}

	private static bool DecodeBand(ReadOnlySpan<byte> payload, int index, out double value)
	{
		if (payload.Length == 1)
		{
			value = unchecked((sbyte)payload[0]) / 10.0;
			return true;
		}

		value = 0;
		return false;
	}

	private static bool EncodeBand(double value, int index, out byte[] payload, out string? error)
	{
		var tenths = Math.Round(value * 10, MidpointRounding.AwayFromZero);
		if (tenths is < sbyte.MinValue or > sbyte.MaxValue)
		{
			payload = [];
			error = "EQ gain out of range.";
			return false;
		}

		payload = [unchecked((byte)(sbyte)tenths)];
		error = null;
		return true;
	}

	private static bool DecodeAllGains(ReadOnlySpan<byte> payload, int index, out IReadOnlyList<double> value)
	{
		if (payload.Length == 0)
		{
			value = [];
			return false;
		}

		var gains = new double[payload.Length];
		for (var i = 0; i < gains.Length; i++)
		{
			gains[i] = unchecked((sbyte)payload[i]) / 10.0;
		}

		value = gains;
		return true;
	}

	private static bool EncodeAllGains(IReadOnlyList<double> value, int index, out byte[] payload, out string? error)
	{
		payload = new byte[value.Count];
		for (var i = 0; i < payload.Length; i++)
		{
			var tenths = Math.Round(value[i] * 10, MidpointRounding.AwayFromZero);
			if (tenths is < sbyte.MinValue or > sbyte.MaxValue)
			{
				payload = [];
				error = "EQ gain out of range.";
				return false;
			}

			payload[i] = unchecked((byte)(sbyte)tenths);
		}

		error = null;
		return true;
	}

	private static bool DecodeFreq(ReadOnlySpan<byte> payload, int index, out int value)
	{
		if (payload.Length == 3 && payload[0] == index)
		{
			value = (payload[1] << 8) | payload[2];
			return true;
		}

		value = 0;
		return false;
	}

	private static bool EncodeFreq(int value, int index, out byte[] payload, out string? error)
	{
		if (value is < 0 or > ushort.MaxValue)
		{
			payload = [];
			error = "Frequency out of range.";
			return false;
		}

		payload = [(byte)index, (byte)(value >> 8), (byte)(value & 0xFF)];
		error = null;
		return true;
	}

	private static bool DecodeFilter(ReadOnlySpan<byte> payload, int index, out int value)
	{
		value = payload.Length == 2 ? payload[1] : 0;
		return payload.Length == 2 && payload[0] == index;
	}

	private static bool EncodeFilter(int value, int index, out byte[] payload, out string? error)
	{
		payload = [(byte)index, (byte)value];
		error = null;
		return true;
	}

	private static bool DecodeSoundMode(ReadOnlySpan<byte> payload, int index, out SoundMode value)
	{
		if (payload.Length == 2 && payload[0] == 0 && Enum.IsDefined((SoundMode)payload[1]))
		{
			value = (SoundMode)payload[1];
			return true;
		}

		value = SoundMode.Off;
		return false;
	}

	private static bool EncodeSoundMode(SoundMode value, int index, out byte[] payload, out string? error)
	{
		payload = [0x00, (byte)value];
		error = null;
		return true;
	}

	private static bool DecodeFloats(ReadOnlySpan<byte> payload, int index, out FloatSet value)
	{
		value = payload.Length == 24
			? new FloatSet(Single(payload, 0), Single(payload, 1), Single(payload, 2), Single(payload, 3), Single(payload, 4), Single(payload, 5))
			: new FloatSet(0, 0, 0, 0, 0, 0);
		return payload.Length == 24;
	}

	private static bool EncodeFloats(FloatSet value, int index, out byte[] payload, out string? error)
	{
		payload = Singles([value.A, value.B, value.C, value.D, value.E, value.F], 0);
		error = null;
		return true;
	}

	private static bool DecodePersonalGains(ReadOnlySpan<byte> payload, int index, out PersonalGains value)
	{
		value = payload.Length == 14
			? new PersonalGains(Single(payload, 0), Single(payload, 1), Single(payload, 2), payload[12], payload[13])
			: new PersonalGains(0, 0, 0, 0, 0);
		return payload.Length == 14;
	}

	private static bool EncodePersonalGains(PersonalGains value, int index, out byte[] payload, out string? error)
	{
		payload = Singles([value.Low, value.Mid, value.High], 2);
		payload[12] = value.X;
		payload[13] = value.Y;
		error = null;
		return true;
	}

	private static float Single(ReadOnlySpan<byte> payload, int i) => BinaryPrimitives.ReadSingleBigEndian(payload[(i * 4)..]);

	private static byte[] Singles(ReadOnlySpan<float> values, int extra)
	{
		var bytes = new byte[(values.Length * 4) + extra];
		for (var i = 0; i < values.Length; i++)
		{
			BinaryPrimitives.WriteSingleBigEndian(bytes.AsSpan(i * 4), values[i]);
		}

		return bytes;
	}
}
