using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Momentum5.App.Services;
using Momentum5.Client;
using Momentum5.Core.Domain;
using Momentum5.Core.Settings;

namespace Momentum5.App.ViewModels;

public sealed partial class LowLatencyViewModel : PageViewModelBase
{
	private const int ShownEntries = 60;

	private readonly LowLatencyMode _mode;
	private readonly UiCoalescer _refresh;
	private bool _busy;
	private bool? _wanted;
	private double _delay = 200;

	public LowLatencyViewModel(AppServices services)
		: base(services)
	{
		_mode = services.LowLatency;
		_refresh = new UiCoalescer(services.Ui, RefreshLog);
		_mode.Log.Changed += OnLog;
		services.SettingsChanged += OnChanged;
		RefreshLog();
	}

	public bool Allowed => _mode.Allowed;

	public bool IsOn
	{
		get => _wanted ?? _mode.IsOn;
		set
		{
			if (value != IsOn)
			{
				_wanted = value;
				_ = RunAsync(() => _mode.SetAsync(value, CancellationToken.None));
			}
		}
	}

	public bool CanAllow => !_busy;

	public bool CanSwitch => !_busy && _mode.Allowed && Services.Store.Current.TryGet(Keys.LowLatency, out _);

	public ObservableCollection<InfoRow> Facts { get; } = [];

	public ObservableCollection<string> Lines { get; } = [];

	public bool HasLog => Lines.Count > 0;

	public double Delay
	{
		get => _delay;
		set
		{
			if (SetProperty(ref _delay, value))
			{
				OnPropertyChanged(nameof(DelayText));
			}
		}
	}

	public string DelayText => string.Create(CultureInfo.CurrentCulture, $"{_delay:0} ms");

	public Task AllowAsync(bool allow) => RunAsync(() => _mode.AllowAsync(allow, CancellationToken.None));

	public void SaveDelay() => _mode.SaveDelay(_delay);

	public string AllText() => string.Join(Environment.NewLine, _mode.Log.Entries.Select(e => e.Line));

	protected override void OnStateChanged(HeadsetSnapshot snapshot) => RefreshState();

	protected override void OnDisposed()
	{
		_mode.Log.Changed -= OnLog;
		Services.SettingsChanged -= OnChanged;
		base.OnDisposed();
	}

	private void OnLog(object? sender, EventArgs e) => _refresh.Request();

	private void OnChanged(object? sender, EventArgs e) => RefreshState();

	private async Task RunAsync(Func<Task> work)
	{
		_busy = true;
		RefreshState();
		try
		{
			await work().ConfigureAwait(true);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			Services.ReportError("Couldn't change low latency.", ex);
		}
		finally
		{
			_busy = false;
			_wanted = null;
			RefreshState();
		}
	}

	private void RefreshState()
	{
		foreach (var name in new[] { nameof(Allowed), nameof(IsOn), nameof(CanAllow), nameof(CanSwitch) })
		{
			OnPropertyChanged(name);
		}

		var s = Services.Store.Current;
		var log = _mode.Log;
		var rows = new List<InfoRow>
		{
			new("Headset says", s.TryGet(Keys.LowLatency, out var on) ? on ? "On" : "Off" : _mode.Allowed ? "No answer" : "Not asked"),
			new("Firmware", s.Session?.Firmware is { Length: > 0 } f ? f == LowLatencyMode.TriedFirmware ? $"{f}, tried before" : f : "Unknown"),
			new("Codec in use", s.TryGet(Keys.Codec, out var c) ? AudioCodecs.Name(c) : "Unknown"),
			new("Battery use", Compare(log.DrainPerHour, "0.0", "% per hour")),
			new("Delay", Compare(log.LastDelay, "0", "ms")),
		};
		for (var i = 0; i < rows.Count; i++)
		{
			if (i >= Facts.Count)
			{
				Facts.Add(rows[i]);
			}
			else if (Facts[i] != rows[i])
			{
				Facts[i] = rows[i];
			}
		}
	}

	private static string Compare(Func<bool, double?> measure, string format, string unit)
	{
		var (off, on) = (measure(false), measure(true));
		string One(double v) => $"{v.ToString(format, CultureInfo.CurrentCulture)} {unit}";
		return (off, on) switch
		{
			(null, null) => "Not measured",
			({ } a, null) => $"{One(a)} when off",
			(null, { } b) => $"{One(b)} when on",
			({ } a, { } b) => $"{One(a)} when off, {One(b)} when on",
		};
	}

	private void RefreshLog()
	{
		Lines.Clear();
		foreach (var entry in _mode.Log.Entries.TakeLast(ShownEntries).Reverse())
		{
			Lines.Add(entry.Line);
		}

		OnPropertyChanged(nameof(HasLog));
		RefreshState();
	}
}
