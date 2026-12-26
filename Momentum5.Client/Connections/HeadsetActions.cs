using Momentum5.Protocol;

namespace Momentum5.Client;

public enum SwitchOutcome
{
	Switched,
	Back,
	Lost,
}

public static class HeadsetActions
{
	private const GaiaVendor S = GaiaVendor.Sennheiser;
	private static readonly CommandOptions Slow = new() { Timeout = TimeSpan.FromSeconds(9) };

	/// <summary>
	/// True when the device connected. The acknowledgement comes at once; the outcome follows as push 1491 [mac][state][0], state
	/// 2 = connected, 1 = no answer from the device (after about 8 s).
	/// </summary>
	public static async Task<bool> ConnectAsync(ActiveSession session, ulong address, CancellationToken ct)
	{
		// Without multipoint the new device would replace this PC.
		var multipoint = await session.Pipeline.ExecuteAsync(GaiaVendor.Qualcomm, 0x0E10, Array.Empty<byte>(), Slow, ct).ConfigureAwait(false);
		if (multipoint.Payload.Span is not [1, ..])
		{
			throw new SafetyDeniedException("Turn on multipoint first.");
		}

		return await SendAndWaitAsync(session, 0x140F, address, TimeSpan.FromSeconds(12), ct).ConfigureAwait(false) == 2;
	}

	public static async Task<SwitchOutcome> SwitchAsync(ActiveSession session, ulong from, ulong to, CancellationToken ct)
	{
		await SendAndWaitAsync(session, 0x1410, from, TimeSpan.FromSeconds(3), ct).ConfigureAwait(false);
		try
		{
			if (await ConnectAsync(session, to, ct).ConfigureAwait(false))
			{
				return SwitchOutcome.Switched;
			}
		}
		catch (GaiaProtocolException)
		{
			// refused, for example while the headset is busy
		}

		return await ConnectAsync(session, from, ct).ConfigureAwait(false) ? SwitchOutcome.Back : SwitchOutcome.Lost;
	}

	private static async Task<int?> SendAndWaitAsync(ActiveSession session, ushort command, ulong address, TimeSpan limit, CancellationToken ct)
	{
		var outcome = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
		void OnPush(object? sender, GaiaFrame frame)
		{
			var p = frame.Payload.Span;
			if (frame.Vendor == S && frame.Command == 0x1491 && p.Length >= 7 && MultipointReader.ToAddress(p[..6]) == address)
			{
				outcome.TrySetResult(p[6]);
			}
		}

		session.Pipeline.Unsolicited += OnPush;
		try
		{
			await SendAsync(session, command, address, ct).ConfigureAwait(false);
			return await outcome.Task.WaitAsync(limit, ct).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			return null;
		}
		finally
		{
			session.Pipeline.Unsolicited -= OnPush;
		}
	}

	public static Task DisconnectAsync(ActiveSession session, ulong address, CancellationToken ct) => SendAsync(session, 0x1410, address, ct);

	/// <summary>The official app disconnects a connected device first.</summary>
	public static async Task ForgetAsync(ActiveSession session, MultipointDevice device, CancellationToken ct)
	{
		if (device.IsConnected)
		{
			await DisconnectAsync(session, device.Address, ct).ConfigureAwait(false);
		}

		await SendAsync(session, 0x1412, device.Address, ct).ConfigureAwait(false);
	}

	/// <summary>The link drops, so a missing answer is normal.</summary>
	public static async Task RestartAsync(ActiveSession session, CancellationToken ct)
	{
		try
		{
			await session.Pipeline.ExecuteAsync(S, 0x060F, Array.Empty<byte>(), Slow, ct).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is TimeoutException or Momentum5.Core.Transport.LinkException)
		{
		}
	}

	/// <summary>They cost battery, so only while they are shown.</summary>
	public static async Task StreamOrientationAsync(ActiveSession session, bool on, CancellationToken ct)
	{
		await session.Pipeline.ExecuteAsync(S, on ? (ushort)0x3608 : (ushort)0x3609, Array.Empty<byte>(), Slow, ct).ConfigureAwait(false);
	}

	private static async Task SendAsync(ActiveSession session, ushort command, ulong address, CancellationToken ct)
	{
		await session.Pipeline.ExecuteAsync(S, command, MultipointReader.ToBytes(address), Slow, ct).ConfigureAwait(false);
	}
}
