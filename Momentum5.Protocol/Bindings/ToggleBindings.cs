using System.Buffers.Binary;
using Momentum5.Core.Domain;
using Momentum5.Core.Settings;

namespace Momentum5.Protocol.Bindings;

public static class ToggleBindings
{
	private static readonly IPayloadFormat<int> RoomFormat = PayloadFormat.Create<int>(DecodeRoom, EncodeRoom);
	private static readonly IPayloadFormat<HeadOrientation> OrientationFormat = PayloadFormat.Create<HeadOrientation>(DecodeOrientation, EncodeOrientation);
	private static readonly IPayloadFormat<MicCodec> MicFormat = PayloadFormat.Create<MicCodec>(DecodeMic, EncodeMic);

	public static IReadOnlyList<ISettingBinding> All { get; } = Build();

	private static List<ISettingBinding> Build() =>
	[
		Bind.Create(Keys.ImmersiveAudio, SettingGroup.Spatial, 0x3605, 0x3604, Codecs.Bool, push: 0x3685, samples: [false, true]),
		Bind.Create(Keys.HeadTracking, SettingGroup.Spatial, 0x3603, 0x3602, Codecs.Bool, push: 0x3683, samples: [false, true]),

		// Its push 3681 is left out: it reports 0 at connection and 28 when a stream starts while 3601 stays at the setting (measured 2026-12-24).
		Bind.Create(Keys.RoomEffect, SettingGroup.Spatial, 0x3601, 0x3600, RoomFormat, samples: [15, 0, 28, 100]),
		Bind.Create(Keys.HeadOrientation, SettingGroup.Spatial, null, null, OrientationFormat, push: 0x368D, samples: [new HeadOrientation(0, 0, 0), new HeadOrientation(-35, 4, 1)]),

		Bind.Create(Keys.WearDetection, SettingGroup.Device, 0x0401, 0x0400, Codecs.Bool, samples: [true, false]),
		Bind.Create(Keys.PhysicalState, SettingGroup.Device, 0x0402, null, Codecs.U8, push: 0x0482, samples: [(byte)0]),
		Bind.Create(Keys.SmartPause, SettingGroup.Device, 0x080D, 0x080C, Codecs.Bool, samples: [false, true]),

		// 1606 is "locked" (1 = controls off), so the value is inverted
		Bind.Create(Keys.TouchControlsEnabled, SettingGroup.Device, 0x1607, 0x1606, Codecs.InvertedBool, push: 0x1687, samples: [true, false]),

		Bind.Create(Keys.AutoAnswer, SettingGroup.Calls, 0x080B, 0x080A, Codecs.Bool, samples: [false, true]),
		Bind.Create(Keys.ComfortCall, SettingGroup.Calls, 0x0815, 0x0814, Codecs.Bool, samples: [false, true]),

		// 0805 = phone-call transparency 0..4 (ack 0905, push 0886); GET 0806 follows the M4 table.
		Bind.Create(
			Keys.PhoneCallTransparency, SettingGroup.Calls, 0x0806, 0x0805, Codecs.U8Range(0, 4), push: 0x0886,
			samples: [(byte)0, (byte)2, (byte)4]),

		Bind.Create(
			Keys.PromptMode, SettingGroup.Sound, 0x0802, 0x0801, Codecs.ByteEnum<PromptMode>(), push: 0x0882,
			samples: [PromptMode.Voice, PromptMode.Off, PromptMode.TonesOnly]),
		Bind.Create(Keys.PromptVolume, SettingGroup.Sound, 0x081D, 0x081C, Codecs.I8, push: 0x089D, samples: [(sbyte)-7, (sbyte)-20, (sbyte)6]),
		Bind.Create(Keys.PromptLanguage, SettingGroup.Sound, 0x0807, null, Codecs.ByteEnum<PromptLanguage>(), samples: [PromptLanguage.English]),
		Bind.Create(Keys.HiResAudio, SettingGroup.Sound, 0x0406, 0x0405, Codecs.InvertedBool, push: 0x0486, samples: [true, false]),
		Bind.Create(Keys.LosslessAudio, SettingGroup.Sound, 0x0408, 0x0407, Codecs.Bool, push: 0x0488, samples: [true, false]),
		Bind.Create(
			Keys.LowLatency, SettingGroup.Sound, 0x0818, 0x0817, Codecs.Bool, push: 0x0898, safety: SafetyClass.Gated,
			samples: [false, true]),
		Bind.Create(Keys.Codec, SettingGroup.Sound, 0x0800, null, Codecs.U8, push: 0x0880, samples: [(byte)8, (byte)1, (byte)255]),
		Bind.Create(Keys.SampleRate, SettingGroup.Sound, 0x081A, null, Codecs.U32BE, push: 0x089A, samples: [48000u, 44100u, 16000u, 0u]),
		Bind.Create(Keys.MicCodec, SettingGroup.Sound, 0x081E, null, MicFormat, push: 0x089E, samples: [new MicCodec(255, 0), new MicCodec(12, 32000)]),
		Bind.Create(
			Keys.Multipoint, SettingGroup.Connections, 0x0E10, 0x0E00, Codecs.Bool, push: 0x0E80, vendor: GaiaVendor.Qualcomm,
			samples: [true, false]),
	];

	// [on][level]; the official app sends on = 0 for level 0.
	private static bool DecodeRoom(ReadOnlySpan<byte> payload, int index, out int value)
	{
		value = payload.Length == 2 && payload[0] != 0 ? payload[1] : 0;
		return payload.Length == 2;
	}

	private static bool EncodeRoom(int value, int index, out byte[] payload, out string? error)
	{
		var level = (byte)Math.Clamp(value, 0, 100);
		payload = [(byte)(level > 0 ? 1 : 0), level];
		error = null;
		return true;
	}

	private static bool DecodeOrientation(ReadOnlySpan<byte> payload, int index, out HeadOrientation value)
	{
		value = payload.Length == 6
			? new HeadOrientation(BinaryPrimitives.ReadInt16BigEndian(payload), BinaryPrimitives.ReadInt16BigEndian(payload[2..]), BinaryPrimitives.ReadInt16BigEndian(payload[4..]))
			: new HeadOrientation(0, 0, 0);
		return payload.Length == 6;
	}

	private static bool EncodeOrientation(HeadOrientation value, int index, out byte[] payload, out string? error)
	{
		payload = new byte[6];
		BinaryPrimitives.WriteInt16BigEndian(payload, value.Yaw);
		BinaryPrimitives.WriteInt16BigEndian(payload.AsSpan(2), value.Pitch);
		BinaryPrimitives.WriteInt16BigEndian(payload.AsSpan(4), value.Roll);
		error = null;
		return true;
	}

	private static bool DecodeMic(ReadOnlySpan<byte> payload, int index, out MicCodec value)
	{
		value = payload.Length == 5 ? new MicCodec(payload[0], BinaryPrimitives.ReadUInt32BigEndian(payload[1..])) : new MicCodec(255, 0);
		return payload.Length == 5;
	}

	private static bool EncodeMic(MicCodec value, int index, out byte[] payload, out string? error)
	{
		payload = new byte[5];
		payload[0] = value.Codec;
		BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(1), value.SampleRate);
		error = null;
		return true;
	}
}
