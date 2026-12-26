using System.Globalization;

namespace Momentum5.Core.Domain;

/// <summary>Bluetooth codec ids of 0800 / 081E.</summary>
public static class AudioCodecs
{
	public static string Name(byte id) => id switch
	{
		0 => "SBC",
		1 => "AAC",
		2 => "aptX",
		3 => "aptX LL",
		4 => "MP3",
		5 => "aptX HD",
		6 => "FastStream",
		7 => "LHDC",
		8 => "aptX Adaptive",
		9 => "aptX Lossless",
		10 => "LC3",
		11 => "USB",
		12 => "aptX Voice",
		13 => "aptX Lite",
		14 => "LC3 Gaming",
		240 => "Call",
		255 => "Nothing playing",
		_ => "Unknown",
	};

	/// <summary>Whether the id is a stream with a sample rate, not a state such as "nothing playing".</summary>
	public static bool IsStream(byte id) => id < 15;

	public static string Rate(uint hz) => hz == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"{hz / 1000.0:0.#} kHz");
}

public sealed record MicCodec(byte Codec, uint SampleRate);

/// <summary>Head position relative to the sound source, in degrees. A positive yaw means turned to the left.</summary>
public sealed record HeadOrientation(short Yaw, short Pitch, short Roll);

public sealed record FloatSet(float A, float B, float C, float D, float E, float F);

public sealed record PersonalGains(float Low, float Mid, float High, byte X, byte Y);
