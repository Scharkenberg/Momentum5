using Momentum5.Core.Settings;
using Momentum5.Protocol;
using Momentum5.Protocol.Bindings;

namespace Momentum5.Client;

public sealed partial class SettingService
{
	/// <summary>Never read by a refresh: the official app never asks an M5 for them. Explicit GETs still work (see <see cref="LowLatencyMode"/>).</summary>
	private static readonly string[] OnDemandOnly = [Keys.TransparencyLevel.Name, Keys.LowLatency.Name];

	public async ValueTask RefreshAsync(SettingGroup group, CancellationToken ct)
	{
		var session = Active();
		var done = new HashSet<(GaiaVendor, ushort, string)>();
		foreach (var binding in GaiaCatalog.ByGroup(group))
		{
			if (binding.GetCmd is not { } get || binding.Indexed || OnDemandOnly.Contains(binding.Name))
			{
				continue;
			}

			if (!done.Add((binding.Vendor, GaiaWord.AsCommand(get), Convert.ToHexString(binding.BuildGetPayload(-1)))))
			{
				continue;
			}

			await TryFetchAsync(session, binding, -1, ct).ConfigureAwait(false);
		}

		if (group == SettingGroup.Eq)
		{
			await RefreshBandFrequenciesAsync(session, ct).ConfigureAwait(false);
		}
	}

	public async ValueTask RefreshAllAsync(CancellationToken ct)
	{
		foreach (var group in Enum.GetValues<SettingGroup>())
		{
			await RefreshAsync(group, ct).ConfigureAwait(false);
		}
	}

	/// <summary>Writes the bands that change and reads the table back. On a failure the written bands get their old gains again.</summary>
	public async ValueTask<SetResult<IReadOnlyList<double>>> SetEqAsync(IReadOnlyList<double> gains, CancellationToken ct)
	{
		var session = Active();
		var table = Require(Keys.EqAllGains);
		var priorFrame = await FetchAsync(session, table, -1, ct).ConfigureAwait(false);
		if (!table.Format.TryDecode(priorFrame.Payload.Span, -1, out var before))
		{
			throw new GaiaDecodeException(Keys.EqAllGains.Name, GaiaFormatter.Hex(priorFrame.Payload.Span));
		}

		if (gains.Count != before.Count)
		{
			throw new ArgumentException($"Expected {before.Count} gains, got {gains.Count}.", nameof(gains));
		}

		var bandBinding = Require(Keys.EqBand(0));
		var written = 0;
		try
		{
			for (; written < gains.Count; written++)
			{
				if (Same(gains[written], before[written]))
				{
					continue;
				}

				await WriteBandAsync(session, bandBinding, written, gains[written], ct).ConfigureAwait(false);
			}
		}
		catch
		{
			for (var i = 0; i < written; i++)
			{
				if (Same(gains[i], before[i]))
				{
					continue;
				}

				try
				{
					await WriteBandAsync(session, bandBinding, i, before[i], CancellationToken.None).ConfigureAwait(false);
				}
				catch (Exception ex) when (ex is GaiaProtocolException or TimeoutException or Momentum5.Core.Transport.LinkException)
				{
					log?.Invoke($"EQ rollback of band {i} failed: {ex.Message}");
				}
			}

			await TryFetchAsync(session, table, -1, CancellationToken.None).ConfigureAwait(false);
			throw;
		}

		var readback = await FetchAsync(session, table, -1, ct).ConfigureAwait(false);
		if (!table.Format.TryDecode(readback.Payload.Span, -1, out var actual))
		{
			throw new GaiaDecodeException(Keys.EqAllGains.Name, GaiaFormatter.Hex(readback.Payload.Span));
		}

		var verified = actual.Count == gains.Count;
		for (var i = 0; verified && i < gains.Count; i++)
		{
			verified = Same(actual[i], gains[i]);
		}

		return new SetResult<IReadOnlyList<double>>(verified, actual);
	}

	private async ValueTask WriteBandAsync(ActiveSession session, SettingBinding<double> binding, int band, double gain, CancellationToken ct)
	{
		if (!binding.TryEncodeSet(gain, band, out var payload, out var failure))
		{
			throw new ArgumentException(failure, nameof(gain));
		}

		await SendSetAsync(session, binding, band, payload, ct).ConfigureAwait(false);
		store.Apply(binding.Name, band, gain);
	}

	private static bool Same(double a, double b) => Math.Abs(a - b) < 0.05;

	/// <summary>
	/// The noise settings influence each other, so all of them are read again after a write. The writer doesn't wait for it,
	/// and writes in quick succession share one read.
	/// </summary>
	private void RefreshCoupledSoon()
	{
		var mine = Interlocked.Increment(ref _coupledWrites);
		_ = Task.Run(async () =>
		{
			await Task.Delay(200).ConfigureAwait(false);
			try
			{
				foreach (var group in new[] { SettingGroup.Anc, SettingGroup.Transparency })
				{
					if (Interlocked.Read(ref _coupledWrites) != mine)
					{
						return; // a newer write reads them
					}

					await RefreshAsync(group, CancellationToken.None).ConfigureAwait(false);
				}
			}
			catch (Exception ex)
			{
				log?.Invoke($"Noise settings not read again: {ex.Message}");
			}
		});
	}

	private long _coupledWrites;

	private async Task RefreshBandFrequenciesAsync(ActiveSession session, CancellationToken ct)
	{
		var config = store.Current.Get(Keys.EqConfig);
		var freq = GaiaCatalog.Registry.ByName(Keys.EqBandFreq(0).Name);
		if (config is null || freq is null)
		{
			return;
		}

		for (var band = 0; band < config.Bands; band++)
		{
			if (!store.Current.TryGet(Keys.EqBandFreq(band), out _))
			{
				await TryFetchAsync(session, freq, band, ct).ConfigureAwait(false);
			}
		}
	}

	private async Task TryFetchAsync(ActiveSession session, ISettingBinding binding, int index, CancellationToken ct)
	{
		try
		{
			await FetchAsync(session, binding, index, ct).ConfigureAwait(false);
		}
		catch (GaiaProtocolException ex)
		{
			log?.Invoke($"{binding.Name}: headset rejected GET ({ex.Message}).");
			store.Remove(binding.Name, binding.Indexed ? index : -1);
		}
		catch (TimeoutException ex)
		{
			log?.Invoke($"{binding.Name}: {ex.Message}");
		}
		catch (EqBandOutOfRangeException ex)
		{
			log?.Invoke(ex.Message);
		}
	}
}
