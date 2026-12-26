using Momentum5.Core.Settings;
using Momentum5.Core.Transport;
using Momentum5.Protocol;

namespace Momentum5.Client;

public enum SessionPhase
{
	Idle,
	Connecting,
	Backoff,
	Ready,
	ReadOnly,
	Unsupported,
	RadioOff,
}

public sealed record SessionState(SessionPhase Phase, int Attempt = 0, string? Detail = null);

public sealed record SupervisorOptions
{
	public static IReadOnlyList<TimeSpan> DefaultLadder { get; } =
		[TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60), TimeSpan.FromMinutes(5)];

	public TimeProvider? Time { get; init; }

	public IFrameTap? Tap { get; init; }

	public SafetyGate? Gate { get; init; }

	public IRadioMonitor? Radio { get; init; }

	public IDevicePresence? Presence { get; init; }

	public IReadOnlyList<TimeSpan> Ladder { get; init; } = DefaultLadder;

	public double JitterFraction { get; init; } = 0.2;

	public Action<string>? Log { get; init; }
}

/// <summary>Connects, waits for the link to drop, and tries again with growing pauses. The headset, the radio or Connect cut a pause short.</summary>
public sealed class ConnectionSupervisor : IActiveSessionProvider, IAsyncDisposable
{
	/// <summary>Headset signals this soon after an attempt are echoes of the attempt itself.</summary>
	private static readonly TimeSpan MinWakeGap = TimeSpan.FromSeconds(10);

	private readonly IReadOnlyList<ILinkTransport> _transports;
	private readonly HeadsetStateStore _store;
	private readonly SupervisorOptions _options;
	private readonly TimeProvider _time;
	private readonly SafetyGate _gate;
	private readonly CancellationTokenSource _cts = new();
	private readonly Lock _lock = new();
	private DeviceIdentity? _target;
	private SessionState _state = new(SessionPhase.Idle);
	private ActiveSession? _current;
	private CancellationTokenSource? _attempt;
	private TaskCompletionSource _wake = NewWake();
	private int _pendingWake;
	private volatile bool _paused;
	private volatile bool _wasReady;
	private Task? _loop;
	private bool _targetConnected;
	private DateTimeOffset _attemptEnded = DateTimeOffset.MinValue;

	public ConnectionSupervisor(IReadOnlyList<ILinkTransport> transports, HeadsetStateStore store, SupervisorOptions? options = null)
	{
		_transports = transports;
		_store = store;
		_options = options ?? new SupervisorOptions();
		_time = _options.Time ?? TimeProvider.System;
		_gate = _options.Gate ?? new SafetyGate();
		if (_options.Radio is { } radio)
		{
			radio.Changed += OnRadioChanged;
		}

		if (_options.Presence is { } presence)
		{
			presence.Changed += OnPresenceChanged;
		}
	}

	public event EventHandler<SessionState>? StateChanged;

	public event EventHandler<ActiveSession>? SessionReady;

	public SessionState State => Volatile.Read(ref _state);

	public ActiveSession? Current => Volatile.Read(ref _current);

	public DeviceIdentity? Target => Volatile.Read(ref _target);

	public void SetTarget(DeviceIdentity target)
	{
		Volatile.Write(ref _target, target);
		Connect();
	}

	public void Start()
	{
		lock (_lock)
		{
			_loop ??= Task.Run(() => RunAsync(_cts.Token));
		}
	}

	public void Connect()
	{
		_paused = false;
		Wake();
	}

	public void PauseUntilWake()
	{
		_paused = true;
		lock (_lock)
		{
			_ = _attempt?.CancelAsync();
		}
	}

	public async ValueTask DisposeAsync()
	{
		if (_options.Radio is { } radio)
		{
			radio.Changed -= OnRadioChanged;
		}

		if (_options.Presence is { } presence)
		{
			presence.Changed -= OnPresenceChanged;
		}

		await _cts.CancelAsync().ConfigureAwait(false);
		Task? loop;
		lock (_lock)
		{
			loop = _loop;
		}

		if (loop is not null)
		{
			try
			{
				await loop.ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
			}
		}

		_cts.Dispose();
	}

	private static TaskCompletionSource NewWake() => new(TaskCreationOptions.RunContinuationsAsynchronously);

	private void Wake()
	{
		if (State.Phase is SessionPhase.Ready or SessionPhase.ReadOnly)
		{
			return;
		}

		Volatile.Write(ref _pendingWake, 1);
		Interlocked.Exchange(ref _wake, NewWake()).TrySetResult();
	}

	private void OnRadioChanged(object? sender, bool on)
	{
		if (on)
		{
			Wake();
		}
	}

	private void OnPresenceChanged(object? sender, DeviceIdentity device)
	{
		if (Target is not { } target || target.Address != device.Address)
		{
			return;
		}

		var was = _targetConnected;
		_targetConnected = device.IsConnected;
		if (device.IsConnected && !was)
		{
			WakeForHeadset();
		}
	}

	private void WakeForHeadset()
	{
		if (State.Phase != SessionPhase.Connecting && _time.GetUtcNow() - _attemptEnded >= MinWakeGap)
		{
			Wake();
		}
	}

	private void Publish(SessionState state)
	{
		Volatile.Write(ref _state, state);
		StateChanged?.Invoke(this, state);
	}

	private async Task RunAsync(CancellationToken ct)
	{
		var attempt = 0;
		while (!ct.IsCancellationRequested)
		{
			var round = CancellationTokenSource.CreateLinkedTokenSource(ct);
			lock (_lock)
			{
				_attempt = round;
			}

			try
			{
				attempt = await RunRoundAsync(attempt, round.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				attempt = 0;
			}
			finally
			{
				lock (_lock)
				{
					_attempt = null;
				}

				round.Dispose();
			}
		}
	}

	private async Task<int> RunRoundAsync(int attempt, CancellationToken ct)
	{
		Volatile.Write(ref _pendingWake, 0);
		if (_paused)
		{
			Publish(new SessionState(SessionPhase.Idle, Detail: "Connects when the headset wakes."));
			if (_paused)
			{
				await WaitWakeAsync(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
				_paused = false;
			}

			return 0;
		}

		if (Target is null)
		{
			Publish(new SessionState(SessionPhase.Idle, Detail: "No target device."));
			await WaitWakeAsync(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
			return attempt;
		}

		if (_options.Radio is { } radio && !await radio.IsOnAsync(ct).ConfigureAwait(false))
		{
			Publish(new SessionState(SessionPhase.RadioOff, Detail: "Bluetooth is off."));
			await WaitWakeAsync(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
			return attempt;
		}

		Publish(new SessionState(SessionPhase.Connecting, attempt));
		_wasReady = false;
		string? failure = null;
		try
		{
			await RunSessionAsync(Target, ct).ConfigureAwait(false);
		}
		catch (UnsupportedDeviceException ex)
		{
			Publish(new SessionState(SessionPhase.Unsupported, Detail: ex.Message));
			await WaitWakeAsync(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
			return attempt;
		}
		catch (Exception ex) when (ex is LinkException or TimeoutException or GaiaProtocolException or SafetyDeniedException
			or GaiaDecodeException or InvalidOperationException or IOException)
		{
			failure = ex.Message;
			_options.Log?.Invoke($"Session failed: {ex.Message}");
		}
		finally
		{
			_attemptEnded = _time.GetUtcNow();
		}

		ct.ThrowIfCancellationRequested();
		if (_wasReady)
		{
			attempt = 0;
		}

		var delay = NextDelay(attempt);
		Publish(new SessionState(SessionPhase.Backoff, attempt, failure ?? "Link lost."));
		return await WaitWakeAsync(delay, ct).ConfigureAwait(false) ? 0 : attempt + 1;
	}

	private TimeSpan NextDelay(int attempt)
	{
		var ladder = _options.Ladder;
		var baseDelay = ladder[Math.Min(attempt, ladder.Count - 1)];
#pragma warning disable CA5394 // jitter only spreads reconnect attempts
		var r = Random.Shared.NextDouble();
#pragma warning restore CA5394
		var factor = 1 + (_options.JitterFraction * ((2 * r) - 1));
		return TimeSpan.FromTicks((long)(baseDelay.Ticks * factor));
	}

	/// <summary>False when the delay ran out.</summary>
	private async Task<bool> WaitWakeAsync(TimeSpan delay, CancellationToken ct)
	{
		var wake = Volatile.Read(ref _wake);
		if (Interlocked.Exchange(ref _pendingWake, 0) != 0)
		{
			return true;
		}

		using var timerCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		var timer = delay == Timeout.InfiniteTimeSpan
			? Task.Delay(Timeout.InfiniteTimeSpan, timerCts.Token)
			: Task.Delay(delay, _time, timerCts.Token);
		await Task.WhenAny(wake.Task, timer).ConfigureAwait(false);
		await timerCts.CancelAsync().ConfigureAwait(false);
		Volatile.Write(ref _pendingWake, 0);
		ct.ThrowIfCancellationRequested();
		return wake.Task.IsCompleted;
	}

	private async Task<(ILinkConnection Connection, ILinkTransport Transport)> ConnectAnyAsync(DeviceIdentity target, CancellationToken ct)
	{
		LinkException? last = null;
		foreach (var transport in _transports)
		{
			try
			{
				return (await transport.ConnectAsync(target, ct).ConfigureAwait(false), transport);
			}
			catch (LinkException ex)
			{
				last = ex;
				_options.Log?.Invoke($"{transport.Id}: {ex.Message}");
			}
		}

		if (last is null)
		{
			throw new InvalidOperationException("No transports configured.");
		}

		throw last;
	}

	private async Task RunSessionAsync(DeviceIdentity target, CancellationToken ct)
	{
		var (connection, transport) = await ConnectAnyAsync(target, ct).ConfigureAwait(false);
		var link = new GaiaLink(connection, transport.Framing, _options.Tap);
		CommandPipeline? pipeline = null;
		NotificationHub? hub = null;
		IDisposable? subscription = null;
		try
		{
			var context = new SessionContext();
			pipeline = new CommandPipeline(link, _gate, context, _time, _options.Log);
			hub = new NotificationHub(pipeline, _options.Log);
			subscription = _store.Attach(hub);

			var info = await new Handshake(pipeline, hub, context, _gate.Developer, _options.Log)
				.RunAsync(transport.Id, ct).ConfigureAwait(false);
			_store.SetSession(info);
			var session = new ActiveSession(pipeline, hub, info);
			Volatile.Write(ref _current, session);
			_wasReady = true;
			Publish(info.Trust == TrustTier.Unknown
				? new SessionState(SessionPhase.ReadOnly, Detail: "Firmware not verified: read-only.")
				: new SessionState(SessionPhase.Ready));
			SessionReady?.Invoke(this, session);

			await link.Closed.WaitAsync(ct).ConfigureAwait(false);
		}
		finally
		{
			Volatile.Write(ref _current, null);
			subscription?.Dispose();
			hub?.Detach();
			_store.Reset();
			if (pipeline is not null)
			{
				await pipeline.DisposeAsync().ConfigureAwait(false);
			}

			await link.DisposeAsync().ConfigureAwait(false);
		}
	}
}
