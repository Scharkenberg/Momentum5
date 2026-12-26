using Momentum5.Client;
using Momentum5.Core.Settings;
using Momentum5.Core.Transport;
using Momentum5.Protocol;
using Momentum5.Simulation;
using Momentum5.Transport.Rfcomm;

namespace Momentum5.Cli;

internal sealed record CliSettings(bool Json, bool Simulate, string? Address, string Name);

internal sealed class CliSession : IAsyncDisposable
{
	private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);

	private readonly List<IDisposable> _owned;
	private JsonlFrameTap? _tap;

	private CliSession(ConnectionSupervisor supervisor, HeadsetStateStore store, FakeM5? fake, List<IDisposable> owned)
	{
		_owned = owned;
		Supervisor = supervisor;
		Store = store;
		Fake = fake;
		Service = new SettingService(supervisor, store);
	}

	public ConnectionSupervisor Supervisor { get; }

	public HeadsetStateStore Store { get; }

	public SettingService Service { get; }

	public FakeM5? Fake { get; }

	public ActiveSession Active => Supervisor.Current ?? throw new CommandException(1, "The headset session ended.");

	public static async Task<CliSession> OpenAsync(CliSettings settings, CancellationToken ct, bool persistent = false)
	{
		if (ControlPipe.AppRunning(settings.Simulate))
		{
			throw new CommandException(1, "Quit Momentum5 first; this command needs its own connection.");
		}

		var store = new HeadsetStateStore();
		ILinkTransport transport;
		DeviceIdentity target;
		FakeM5? fake = null;
		if (settings.Simulate)
		{
			ClientPaths.UseSimulatorFolder();
			var loopback = new LoopbackTransport();
			fake = new FakeM5();
			fake.Attach(loopback);
			transport = loopback;
			target = new DeviceIdentity(0xA1B2C3D4E5F6, "M5 Simulator", null, true, true);
		}
		else
		{
			transport = new RfcommGaiaTransport();
			target = await DeviceFinder.FindAsync(settings.Address, settings.Name, ct).ConfigureAwait(false)
				?? throw new CommandException(1, "No matching paired device. Use --address (see 'm5ctl list').");
		}

		var owned = new List<IDisposable>();
		var tap = settings.Simulate ? null : new JsonlFrameTap(Path.Combine(JsonlFrameTap.DefaultDirectory, "cli"), keepFiles: 30);
		var options = new SupervisorOptions { Tap = tap };
		if (persistent && !settings.Simulate)
		{
			var radio = new BluetoothRadioMonitor();
			var classic = new ClassicPresence { TargetAddress = target.Address };
			owned.AddRange([radio, classic]);
			options = new SupervisorOptions { Tap = tap, Radio = radio, Presence = classic };
			classic.Start();
			await classic.WatchTargetAsync(target.Address, ct).ConfigureAwait(false);
		}

		var supervisor = new ConnectionSupervisor([transport], store, options);
		new ConnectionLog(settings.Simulate ? "m5ctl-sim" : "m5ctl").Attach(supervisor, store);
		var outcome = new TaskCompletionSource<SessionState>(TaskCreationOptions.RunContinuationsAsynchronously);
		supervisor.StateChanged += (_, state) =>
		{
			if (state.Phase is SessionPhase.Ready or SessionPhase.ReadOnly or SessionPhase.Unsupported || (!persistent && state.Phase is SessionPhase.Backoff or SessionPhase.RadioOff))
			{
				outcome.TrySetResult(state);
			}
		};
		supervisor.SetTarget(target);
		supervisor.Start();

		var session = new CliSession(supervisor, store, fake, owned) { _tap = tap };
		try
		{
			var state = await outcome.Task.WaitAsync(persistent ? Timeout.InfiniteTimeSpan : ConnectTimeout, ct).ConfigureAwait(false);
			if (state.Phase is SessionPhase.Ready or SessionPhase.ReadOnly)
			{
				if (!settings.Simulate)
				{
					DeviceFinder.Remember(target.Address);
				}

				return session;
			}

			throw new CommandException(1, state.Phase == SessionPhase.Unsupported
				? state.Detail ?? "Unsupported device."
				: $"Could not connect: {state.Detail ?? state.Phase.ToString()}");
		}
		catch (TimeoutException)
		{
			await session.DisposeAsync().ConfigureAwait(false);
			throw new CommandException(1, $"Connect timeout ({ConnectTimeout.TotalSeconds:0} s).");
		}
		catch
		{
			await session.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	public async ValueTask DisposeAsync()
	{
		await Supervisor.DisposeAsync().ConfigureAwait(false);
		foreach (var item in _owned)
		{
			item.Dispose();
		}

		if (_tap is not null)
		{
			await _tap.DisposeAsync().ConfigureAwait(false);
		}
	}
}

internal static class DeviceFinder
{
	public static async Task<DeviceIdentity?> FindAsync(string? address, string name, CancellationToken ct)
	{
		using var presence = new ClassicPresence();
		var all = await presence.GetPairedAsync(ct).ConfigureAwait(false);
		if (address is not null)
		{
			if (!ValueText.TryParseAddress(address, out var wanted))
			{
				throw new CommandException(2, $"Invalid --address '{address}'.");
			}

			return all.FirstOrDefault(d => d.Address == wanted);
		}

		var byName = all.Where(d => d.Name?.Contains(name, StringComparison.OrdinalIgnoreCase) == true)
			.OrderByDescending(d => d.IsConnected).FirstOrDefault();
		if (byName is not null)
		{
			return byName;
		}

		if (TryReadLast(out var last) && all.FirstOrDefault(d => d.Address == last) is { } remembered)
		{
			return remembered;
		}

		var connected = all.Where(d => d.IsConnected).ToList();
		return connected.Count == 1 ? connected[0] : null;
	}

	private static string LastPath => Path.Combine(ClientPaths.AppData, "last-device.txt");

	public static void Remember(ulong address)
	{
		try
		{
			Directory.CreateDirectory(ClientPaths.AppData);
			File.WriteAllText(LastPath, ValueText.FormatAddress(address));
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// Best effort only.
		}
	}

	internal static bool TryReadLast(out ulong address)
	{
		address = 0;
		try
		{
			return File.Exists(LastPath) && ValueText.TryParseAddress(File.ReadAllText(LastPath).Trim(), out address);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}
}
