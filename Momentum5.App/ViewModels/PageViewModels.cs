using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Momentum5.App.Services;
using Momentum5.Client;
using Momentum5.Core.Domain;
using Momentum5.Core.Settings;

namespace Momentum5.App.ViewModels;

public abstract class PageViewModelBase : ViewModelBase
{
	private readonly List<IDisposable> _owned = [];

	protected PageViewModelBase(AppServices services)
		: base(services?.Store ?? throw new ArgumentNullException(nameof(services)), services.Ui) => Services = services;

	protected AppServices Services { get; }

	protected SettingViewModel<T> Make<T>(SettingKey<T> key, Action<string>? error = null, int debounceMs = SettingViewModel<T>.SliderDelayMs, Func<T, Task>? before = null)
	{
		var vm = new SettingViewModel<T>(key, Services.Settings, Services.Store, Services.Ui, error ?? Services.ReportError) { DebounceMs = debounceMs, Before = before };
		_owned.Add(vm);
		return vm;
	}

	protected override void OnStateChanged(HeadsetSnapshot snapshot)
	{
	}

	protected override void OnDisposed()
	{
		foreach (var d in _owned)
		{
			d.Dispose();
		}
	}
}

public sealed partial class SpatialViewModel : PageViewModelBase
{
	private string? _banner;
	private bool _showPosition;
	private bool _streaming;

	public SpatialViewModel(AppServices services)
		: base(services)
	{
		Immersive = Make(Keys.ImmersiveAudio, ShowBanner, before: on => SoundRules.BeforeImmersiveAsync(Services, on));
		Room = Make(Keys.RoomEffect);
		HeadTracking = Make(Keys.HeadTracking);
		Immersive.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(Immersive.Value))
			{
				Banner = null;
				_ = StreamAsync();
			}
		};
		HeadTracking.PropertyChanged += (_, _) => _ = StreamAsync();
	}

	public SettingViewModel<bool> Immersive { get; }

	/// <summary>0..100. The official app has it, but hides it for the M5, so it is only shown in developer mode.</summary>
	public SettingViewModel<int> Room { get; }

	public bool ShowRoom => Services.Current.DevModeUnlocked;

	public string TrackingReason => Services.Store.Current.TryGet(Keys.ImmersiveAudio, out _) ? "Needs immersive audio." : string.Empty;

	public string PositionReason => Services.Store.Current.TryGet(Keys.HeadTracking, out _) ? "Needs head tracking." : string.Empty;

	/// <summary>Shows the live head position; the headset only sends it while this is on.</summary>
	public bool ShowPosition
	{
		get => _showPosition;
		set
		{
			if (SetProperty(ref _showPosition, value))
			{
				_ = StreamAsync();
			}
		}
	}

	private int Yaw => Services.Store.Current.TryGet(Keys.HeadOrientation, out var o) ? o.Yaw : 0;

	public double DialAngle => -Yaw;

	public string PositionText => Yaw switch
	{
		> 10 => "Turned left. The sound is louder in your right ear.",
		< -10 => "Turned right. The sound is louder in your left ear.",
		_ => "Facing the sound. Both ears hear the same.",
	};

	public bool PositionVisible => _streaming;

	protected override void OnStateChanged(HeadsetSnapshot snapshot)
	{
		if (_streaming && Services.Supervisor.Current is null)
		{
			_streaming = false; // the link closed; the position starts again with the next one
			OnPropertyChanged(nameof(PositionVisible));
		}

		OnPropertyChanged(nameof(DialAngle));
		OnPropertyChanged(nameof(TrackingReason));
		OnPropertyChanged(nameof(PositionReason));
		OnPropertyChanged(nameof(PositionText));
	}

	protected override void OnDisposed()
	{
		_showPosition = false;
		_ = StreamAsync();
		base.OnDisposed();
	}

	private bool _onScreen = true;

	/// <summary>The headset stops sending its position while nobody can see it (minimised or in the tray).</summary>
	public bool OnScreen
	{
		get => _onScreen;
		set
		{
			if (value != _onScreen)
			{
				_onScreen = value;
				_ = StreamAsync();
			}
		}
	}

	private async Task StreamAsync()
	{
		var want = _showPosition && _onScreen && Immersive.Value && HeadTracking.Value;
		if (want == _streaming || Services.Supervisor.Current is not { } session)
		{
			return;
		}

		_streaming = want;
		OnPropertyChanged(nameof(PositionVisible));
		try
		{
			await HeadsetActions.StreamOrientationAsync(session, want, CancellationToken.None).ConfigureAwait(true);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			_streaming = false;
			ShowPosition = false;
			OnPropertyChanged(nameof(PositionVisible));
			Services.ReportError("Couldn't show the head position.", ex);
		}
	}

	public SettingViewModel<bool> HeadTracking { get; }

	public string? Banner
	{
		get => _banner;
		private set
		{
			if (SetProperty(ref _banner, value))
			{
				OnPropertyChanged(nameof(HasBanner));
			}
		}
	}

	public bool HasBanner => _banner is not null;

	private void ShowBanner(string message)
	{
		Banner = message;
		Services.ReportError(message);
	}
}

public sealed record InfoRow(string Label, string Value);

public sealed partial class DeviceViewModel : PageViewModelBase
{
	public const int MaxNameBytes = 16;
	private string _nameInput = string.Empty;
	private string _message = string.Empty;
	private bool _busy;

	public DeviceViewModel(AppServices services)
		: base(services)
	{
		_nameInput = CurrentName;
		services.SettingsChanged += OnSettingsChanged;
		RenameCommand = new AsyncRelayCommand(RenameAsync, () => CanRename);
		RefreshCommand = new AsyncRelayCommand(RefreshDeviceAsync);
		Rebuild();
	}

	public ObservableCollection<InfoRow> Info { get; } = [];

	private void OnSettingsChanged(object? sender, EventArgs e) => Rebuild();

	protected override void OnDisposed()
	{
		Services.SettingsChanged -= OnSettingsChanged;
		base.OnDisposed();
	}

	public IAsyncRelayCommand RenameCommand { get; }

	public IAsyncRelayCommand RefreshCommand { get; }

	public string CurrentName => Services.Store.Current.TryGet(Keys.LocalName, out var n) ? n : string.Empty;

	public string NameInput
	{
		get => _nameInput;
		set
		{
			if (SetProperty(ref _nameInput, value ?? string.Empty))
			{
				OnPropertyChanged(nameof(ByteCountText));
				OnPropertyChanged(nameof(CanRename));
				RenameCommand.NotifyCanExecuteChanged();
			}
		}
	}

	public int ByteCount => Encoding.UTF8.GetByteCount(_nameInput);

	/// <summary>Only when the name is too long; letters with accents count double.</summary>
	public string ByteCountText => ByteCount > MaxNameBytes ? $"Too long by {ByteCount - MaxNameBytes}." : string.Empty;

	public bool CanRename => !_busy && Services.Store.Current.Session is { Trust: not TrustTier.Unknown }
		&& ByteCount is > 0 and <= MaxNameBytes && _nameInput != CurrentName && Services.Store.Current.TryGet(Keys.LocalName, out _);

	public string Message
	{
		get => _message;
		private set => SetProperty(ref _message, value);
	}

	private async Task RefreshDeviceAsync()
	{
		try
		{
			await Services.Settings.RefreshAsync(SettingGroup.Identity, CancellationToken.None).ConfigureAwait(true);
			await Services.Settings.RefreshAsync(SettingGroup.Device, CancellationToken.None).ConfigureAwait(true);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			Message = $"Couldn't refresh. {ErrorText.For(ex)}";
		}
	}

	protected override void OnStateChanged(HeadsetSnapshot snapshot)
	{
		if (_nameInput.Length == 0 && CurrentName.Length > 0)
		{
			NameInput = CurrentName;
		}

		Rebuild();
		OnPropertyChanged(nameof(CurrentName));
		OnPropertyChanged(nameof(CanRename));
		RenameCommand.NotifyCanExecuteChanged();
	}

	private void Rebuild()
	{
		var s = Services.Store.Current;
		var session = s.Session;
		string Hex(SettingKey<byte[]> k) => s.TryGet(k, out var b) && b.Length > 0 ? Convert.ToHexString(b) : "Unknown";
		var rows = new List<InfoRow>
		{
			new("Model", session?.Model ?? "Unknown"),
			new("Firmware", session?.Firmware ?? "Unknown"),
			new("Hardware revision", Hex(Keys.HwRevision)),
			new("Serial", session?.Serial is { Length: > 0 } sn ? sn : "Unknown"),
			new("Name on headset", CurrentName is { Length: > 0 } n ? n : "Unknown"),
		};
		Info.Clear();
		foreach (var r in rows)
		{
			Info.Add(r);
		}
	}

	public async Task RenameAsync()
	{
		if (!CanRename)
		{
			return;
		}

		_busy = true;
		RenameCommand.NotifyCanExecuteChanged();
		try
		{
			var r = await Services.Settings.SetAsync(Keys.LocalName, _nameInput, CancellationToken.None).ConfigureAwait(true);
			Message = r.Verified ? $"Renamed to {r.Actual}." : $"The headset kept the name {r.Actual}.";
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			Message = $"Couldn't rename it. {ErrorText.For(ex)}";
		}
		finally
		{
			_busy = false;
			OnPropertyChanged(nameof(CanRename));
			RenameCommand.NotifyCanExecuteChanged();
		}
	}
}

public sealed record SlotItem(string Title, string Detail, MultipointDevice Device, bool IsOwn)
{
	public MultipointDevice? Replaces { get; init; }

	public string LinkText => Device.IsConnected ? "Disconnect" : Replaces is null ? "Connect" : "Switch";

	public string LinkName => Replaces is null || Device.IsConnected ? $"{LinkText} {Title}" : $"Switch to {Title}";

	public string ForgetName => $"Forget {Title}";

	/// <summary>This PC can't drop or forget itself from here.</summary>
	public bool CanChange => !IsOwn && OwnKnown;

	/// <summary>False when the headset didn't say which entry is this PC; then nothing may be changed.</summary>
	public bool OwnKnown { get; init; } = true;
}

public sealed partial class MultipointViewModel : PageViewModelBase
{
	private string _message = string.Empty;
	private string _summary = string.Empty;
	private string _trace = string.Empty;
	private bool _busy;

	public MultipointViewModel(AppServices services)
		: base(services)
	{
		Enabled = Make(Keys.Multipoint);
		Enabled.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(Enabled.IsBusy) && !Enabled.IsBusy)
			{
				_ = RefreshAsync();
			}
		};
		RefreshCommand = new AsyncRelayCommand(RefreshAsync);
	}

	public SettingViewModel<bool> Enabled { get; }

	public Task ToggleAsync(SlotItem item) => SendAsync(item, async s =>
	{
		if (item.Device.IsConnected)
		{
			Message = $"Disconnecting {item.Title}...";
			await HeadsetActions.DisconnectAsync(s, item.Device.Address, CancellationToken.None).ConfigureAwait(true);
			return null;
		}

		if (item.Replaces is { } other)
		{
			Message = $"Switching to {item.Title}...";
			return await HeadsetActions.SwitchAsync(s, other.Address, item.Device.Address, CancellationToken.None).ConfigureAwait(true) switch
			{
				SwitchOutcome.Switched => null,
				SwitchOutcome.Back => $"{item.Title} didn't answer. {other.Name} is connected again.",
				_ => $"{item.Title} didn't answer, and {other.Name} didn't come back.",
			};
		}

		Message = $"Connecting {item.Title}...";
		return await HeadsetActions.ConnectAsync(s, item.Device.Address, CancellationToken.None).ConfigureAwait(true)
			? null
			: $"{item.Title} didn't answer. Check that its Bluetooth is on and that it is nearby.";
	});

	public Task ForgetAsync(SlotItem item) => SendAsync(item, async s =>
	{
		Message = $"Forgetting {item.Title}...";
		await HeadsetActions.ForgetAsync(s, item.Device, CancellationToken.None).ConfigureAwait(true);
		return null;
	});

	private async Task SendAsync(SlotItem item, Func<ActiveSession, Task<string?>> send)
	{
		if (_busy || !item.CanChange || Services.Supervisor.Current is not { } session)
		{
			return;
		}

		string? failure = null;
		_busy = true;
		try
		{
			failure = await send(session).ConfigureAwait(true);
			Message = failure ?? "Updating the list...";
			await Task.Delay(1500).ConfigureAwait(true); // the list lags behind the radio
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			failure = $"{item.Title}: {ErrorText.For(ex)}";
		}
		finally
		{
			_busy = false;
		}

		await RefreshAsync().ConfigureAwait(true);
		Message = failure ?? Message;
	}

	public ObservableCollection<SlotItem> Slots { get; } = [];

	public IAsyncRelayCommand RefreshCommand { get; }

	public string Message
	{
		get => _message;
		private set => SetProperty(ref _message, value);
	}

	public string Summary
	{
		get => _summary;
		private set => SetProperty(ref _summary, value);
	}

	public string Trace
	{
		get => _trace;
		private set => SetProperty(ref _trace, value);
	}

	public async Task RefreshAsync()
	{
		if (_busy)
		{
			return;
		}

		_busy = true;
		try
		{
			var session = Services.Supervisor.Current;
			if (session is null)
			{
				Message = "Not connected to the headset.";
				return;
			}

			var table = await MultipointReader.ReadAsync(session, CancellationToken.None).ConfigureAwait(true);
			Trace = table.Trace;
			Slots.Clear();
			var ownKnown = table.Devices.Any(d => d.Address == table.Current);
			var full = table.Devices.Count(d => d.IsConnected) >= table.MaxConnections;
			var other = full ? table.Devices.FirstOrDefault(d => d.IsConnected && d.Address != table.Current) : null;
			foreach (var d in table.Devices.OrderByDescending(x => x.IsConnected))
			{
				var own = table.Current is { } c && c == d.Address;
				var name = d.Name.Length > 0 ? d.Name : "Unnamed device";
				var state = d.IsConnected ? "Connected" : "Paired";
				Slots.Add(new SlotItem(own && name != "This PC" ? $"{name} (this PC)" : name, Services.Current.DevModeUnlocked || d.Name.Length == 0 ? $"{state}, {AppServices.FormatAddress(d.Address)}" : state, d, own) { OwnKnown = ownKnown, Replaces = other });
			}

			Summary = table.MaxConnections is { } m ? $"Up to {m} at once, {table.Devices.Count} paired" : table.Devices.Count == 1 ? "1 paired" : $"{table.Devices.Count} paired";
			Message = table.Devices.Count == 0 ? "The headset returned no devices."
				: ownKnown ? string.Empty
				: "The headset didn't say which of these is this PC, so they can't be changed now. Try Refresh.";
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			Message = "The headset didn't send its list. Try Refresh.";
		}
		finally
		{
			_busy = false;
		}
	}
}
