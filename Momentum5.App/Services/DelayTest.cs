using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Momentum5.App.Services;

/// <summary>
/// One click per second on the default Windows output, and a flash the user shifts until both match. Windows' own start-up time is part of
/// the result, so it is good for comparing two modes, not as an exact number.
/// </summary>
public sealed partial class DelayTest : IDisposable
{
	private const int Rate = 48000;
	private const uint Async = 0x1, NoDefault = 0x2, Memory = 0x4, Loop = 0x8;

	private static readonly byte[] Wave = Build();

	private long _started;

	public bool IsRunning { get; private set; }

	[LibraryImport("winmm.dll", EntryPoint = "PlaySoundW")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool PlaySound(nint sound, nint module, uint flags);

	public bool Start()
	{
		IsRunning = PlaySound(Marshal.UnsafeAddrOfPinnedArrayElement(Wave, 0), 0, Async | NoDefault | Memory | Loop);
		_started = Stopwatch.GetTimestamp();
		return IsRunning;
	}

	public void Stop()
	{
		if (IsRunning)
		{
			IsRunning = false;
			PlaySound(0, 0, 0);
		}
	}

	public bool IsLit(double delay)
	{
		var at = Stopwatch.GetElapsedTime(_started).TotalMilliseconds - delay;
		return IsRunning && at >= 0 && at % 1000 < 80;
	}

	public void Dispose() => Stop();

	/// <summary>A one-second mono wave that starts with a 10 ms click. Pinned, because Windows reads it while it plays.</summary>
	private static byte[] Build()
	{
		var data = GC.AllocateArray<byte>(44 + (Rate * 2), pinned: true);
		var s = data.AsSpan();
		"RIFF"u8.CopyTo(s);
		BitConverter.TryWriteBytes(s[4..], data.Length - 8);
		"WAVEfmt "u8.CopyTo(s[8..]);
		BitConverter.TryWriteBytes(s[16..], 16);
		BitConverter.TryWriteBytes(s[20..], (short)1);
		BitConverter.TryWriteBytes(s[22..], (short)1);
		BitConverter.TryWriteBytes(s[24..], Rate);
		BitConverter.TryWriteBytes(s[28..], Rate * 2);
		BitConverter.TryWriteBytes(s[32..], (short)2);
		BitConverter.TryWriteBytes(s[34..], (short)16);
		"data"u8.CopyTo(s[36..]);
		BitConverter.TryWriteBytes(s[40..], Rate * 2);
		const int length = Rate / 100;
		for (var i = 0; i < length; i++)
		{
			var value = 9000 * Math.Sin(2 * Math.PI * 1500 * i / Rate) * (1 - ((double)i / length));
			BitConverter.TryWriteBytes(s[(44 + (i * 2))..], (short)value);
		}

		return data;
	}
}
