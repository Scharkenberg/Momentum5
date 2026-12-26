using Momentum5.Core.Domain;
using Momentum5.Core.Settings;
using Momentum5.Protocol;
using Momentum5.Protocol.Bindings;

namespace Momentum5.Tests;

public class ProtocolTests
{
	private const string BatteryRx = "FF 03 00 02 04 95 07 03 01 50";

	[Theory]
	[InlineData(GaiaVendor.Sennheiser, (ushort)0x1206, "", "FF 03 00 00 04 95 12 06")]
	[InlineData(GaiaVendor.Sennheiser, (ushort)0x1A02, "32", "FF 03 00 01 04 95 1A 02 32")]
	[InlineData(GaiaVendor.Qualcomm, (ushort)0x0007, "", "FF 03 00 00 00 1D 00 07")]
	public void FramesEncode(GaiaVendor vendor, ushort command, string payload, string expected) =>
		Assert.Equal(Hex.Parse(expected), new GaiaFrame(vendor, command, Hex.Parse(payload)).Encode());

	[Theory]
	[InlineData("12 34 ")] // garbage
	[InlineData("FF 05 00 00 04 95 12 06 ")] // bad version
	[InlineData("FF 03 FF FF 04 95 12 06 ")] // oversize length
	[InlineData("FF 03 00 02 04 95 07 03 01 50 ")] // two frames
	public void DeframerFindsTheFrameAfterJunk(string prefix)
	{
		var bytes = Hex.Parse(prefix + BatteryRx);
		foreach (var chunk in new[] { 1, 5, bytes.Length })
		{
			var d = new GaiaDeframer();
			var last = default(GaiaFrame?);
			for (var i = 0; i < bytes.Length; i += chunk)
			{
				d.Append(bytes.AsSpan(i, Math.Min(chunk, bytes.Length - i)));
				while (d.TryRead(out var f))
				{
					last = f;
				}
			}

			Assert.Equal(0x0703, last!.Value.Command);
			Assert.Equal(Hex.Parse("01 50"), last.Value.Payload.ToArray());
			Assert.Equal(0, d.BufferedBytes);
		}
	}

	[Fact]
	public void CommandWordsAndErrorReplies()
	{
		Assert.Equal(0x1306, GaiaWord.ResponseOf(0x1206));
		Assert.Equal(0x1A83, GaiaWord.NotificationOf(0x1A03));
		Assert.Equal(0x1206, GaiaWord.AsCommand(0x1386));
		Assert.False(GaiaWord.IsSendable(0x1306));

		var error = GaiaProtocolException.FromFrame(new GaiaFrame(GaiaVendor.Sennheiser, 0x1386, new byte[] { 5 }));
		Assert.Equal(GaiaErrorReason.MalformedPayload, error!.KnownReason);
		Assert.Equal(0x1206, error.Command);
	}

	[Fact]
	public void Decodes()
	{
		Check(Keys.Model, "4D 35 41 45 42 54 20 42 6C 61 63 6B 00", "M5AEBT Black");
		Check(Keys.Firmware, "00 06 00 15 00 05", new FirmwareVersion(6, 21, 5));
		Check(Keys.BatteryPercent, "1E", 30);
		Check(Keys.AutoOff, "00 0E 10", AutoOffTimer.Minutes60);
		Check(Keys.AncAntiWind, "01 02 03 00 02 00", (byte)1);
		Check(Keys.AncAdaptive, "01 00 03 01 02 00", true);
		Check(Keys.TransparencyLevel, "64", 100);
		Check(Keys.TouchControlsEnabled, "01", false); // inverted on the wire
		Check(Keys.PromptVolume, "EC", (sbyte)-20);
		Check(Keys.SampleRate, "00 00 BB 80", 48000u);
		Check(Keys.EqConfig, "08 C4 3C 00 00", new EqConfig(8, -6.0, 6.0));
		Check(Keys.EqBandFreq(5), "05 1F 40", 8000);
		Check(Keys.EqBand(0), "01", 0.1);
		Check(Keys.SoundMode, "00 03", SoundMode.Personalization);
		Check(Keys.HiResAudio, "00", true); // inverted on the wire
		Check(Keys.RoomEffect, "01 0F", 15);
		Check(Keys.MicCodec, "FF 00 00 00 00", new MicCodec(255, 0));
		Check(Keys.PersonalGains, "3F 81 47 AE 00 00 00 00 40 38 51 EC 07 06", new PersonalGains(1.01f, 0, 2.88f, 7, 6));
		Check(Keys.PairedInfo(1), "01 02 01 50 69 78 65 6C 00", new PairedDevice(1, 2, true, "Pixel"));

		static void Check<T>(SettingKey<T> key, string hex, T expected) => Assert.Equal(expected, Support.Decode(key, hex));
	}

	[Fact]
	public void Encodes()
	{
		Check(Keys.AutoOff, AutoOffTimer.Minutes60, "000E10");
		Check(Keys.AncAntiWind, (byte)2, "0102");
		Check(Keys.AncAdaptive, true, "0301");
		Check(Keys.AncLevel, 50, "32");
		Check(Keys.TouchControlsEnabled, true, "00");
		Check(Keys.PromptVolume, (sbyte)-7, "F9");
		Check(Keys.EqBand(3), -6.0, "03C4");
		Check(Keys.SoundMode, SoundMode.SpeechClarity, "0002");
		Check(Keys.LocalName, "AB", "4142");

		static void Check<T>(SettingKey<T> key, T value, string hex) => Assert.Equal(Hex.Parse(hex), Support.Set(key, value));
	}

	[Fact]
	public void OutOfRangeValuesAreNotEncoded()
	{
		Assert.False(Support.TrySet(Keys.LocalName, "Seventeen bytes!!!"));
		Assert.False(Support.TrySet(Keys.LocalName, "a\0b"));
		Assert.False(Support.TrySet(Keys.AncAntiWind, (byte)3));
		Assert.False(Support.TrySet(Keys.AncComfort, true)); // never written
		Assert.False(Support.TrySet(Keys.EqBand(0), 20.0));
	}

	[Fact]
	public void EveryBindingRoundTripsItsSamples()
	{
		foreach (var b in GaiaCatalog.Bindings)
		{
			Assert.NotEmpty(b.SampleValues);
			var index = b.Indexed ? 3 : -1;
			foreach (var sample in b.SampleValues)
			{
				if (b.GetCmd is not null || b.PushCmd is not null)
				{
					Assert.True(b.TryEncodeResponse(sample, index, out var response), $"{b.Name}: encode response");
					Assert.True(b.TryDecodeResponse(response, index, out var back), $"{b.Name}: decode response");
					Assert.True(Support.Same(sample, back), $"{b.Name}: response {sample} != {back}");
				}

				if (b.SetCmd is not null)
				{
					Assert.True(b.TryEncodeSet(sample, index, out var set, out var error), $"{b.Name}: encode set ({error})");
					Assert.True(b.TryDecodeSet(set, out var decodedIndex, out var decoded), $"{b.Name}: decode set");
					Assert.Equal(index, decodedIndex);
					Assert.True(Support.Same(sample, decoded), $"{b.Name}: set {sample} != {decoded}");
				}
			}
		}
	}

	[Fact]
	public void Pushes()
	{
		var anc = NotificationMap.Decode(new GaiaFrame(GaiaVendor.Sennheiser, 0x1A81, Hex.Parse("01 01 03 01 02 00")));
		Assert.Equal(3, anc.Count);
		var battery = Assert.IsType<SettingNotification>(Assert.Single(NotificationMap.Decode(new GaiaFrame(GaiaVendor.Sennheiser, 0x0683, Hex.Parse("46")))));
		Assert.Equal(70, battery.Value);
		Assert.IsType<UnknownNotification>(Assert.Single(NotificationMap.Decode(new GaiaFrame(GaiaVendor.Sennheiser, 0x0683, Hex.Parse("FF")))));
		Assert.Equal(Hex.Parse("FF 03 00 01 04 95 00 07 03"), Registration.Frame(GaiaVendor.Sennheiser, 3).Encode());
	}
}
