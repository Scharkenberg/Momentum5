using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Momentum5.App.Services;
using Momentum5.Client;

namespace Momentum5.App.ViewModels;

public enum StatusKind
{
	Neutral,
	Good,
	Warning,
	Error,
}

public sealed partial class ConnectionStatusViewModel : ObservableObject, IDisposable
{
	private readonly AppServices _services;
	private readonly UiCoalescer _refresh;
	private bool _disposed;
	private SessionPhase _phase = (SessionPhase)(-1);
	private string _text = "Not connected";
	private string? _detail;
	private string _chipText = "Not connected";
	private string _phaseText = "Not connected";
	private string _subText = string.Empty;
	private StatusKind _kind;

	public ConnectionStatusViewModel(AppServices services)
	{
		_services = services;
		services.PhaseChanged += OnPhase;
		services.Store.Changed += OnStore;
		services.SettingsChanged += OnSettings;
		_refresh = new UiCoalescer(services.Ui, Refresh);
		Refresh();
	}

	public string Text
	{
		get => _text;
		private set => SetProperty(ref _text, value);
	}

	public string ChipText
	{
		get => _chipText;
		private set => SetProperty(ref _chipText, value);
	}

	public string SubText
	{
		get => _subText;
		private set => SetProperty(ref _subText, value);
	}

	public string PhaseText
	{
		get => _phaseText;
		private set => SetProperty(ref _phaseText, value);
	}

	public string? Detail
	{
		get => _detail;
		private set => SetProperty(ref _detail, value);
	}

	public StatusKind Kind
	{
		get => _kind;
		private set => SetProperty(ref _kind, value);
	}

	public SessionPhase Phase => _phase;

	public void Dispose()
	{
		_disposed = true;
		_services.PhaseChanged -= OnPhase;
		_services.Store.Changed -= OnStore;
		_services.SettingsChanged -= OnSettings;
	}

	private void OnStore(object? sender, Momentum5.Core.Settings.HeadsetSnapshot snapshot) => _refresh.Request();

	private void OnSettings(object? sender, EventArgs e) => Refresh();

	private void OnPhase(object? sender, EventArgs e) => _refresh.Request();

	private void Refresh()
	{
		if (_disposed)
		{
			return;
		}

		var phase = _services.Phase;
		var state = _services.Supervisor.State;
		var info = _services.Supervisor.Current?.Info ?? _services.Store.Current.Session;
		var model = info?.Model ?? "headset";
		(Text, Kind) = phase switch
		{
			SessionPhase.Idle => ("Not connected", StatusKind.Neutral),
			SessionPhase.Connecting => ("Connecting…", StatusKind.Warning),
			SessionPhase.Backoff => ("Reconnecting…", StatusKind.Warning),
			SessionPhase.Ready => ("Connected", StatusKind.Good),
			SessionPhase.ReadOnly => ("Read only", StatusKind.Warning),
			SessionPhase.Unsupported => ("Unsupported device", StatusKind.Error),
			SessionPhase.RadioOff => ("Bluetooth is off", StatusKind.Error),
			_ => ("Unknown", StatusKind.Neutral),
		};
		Detail = state.Phase != phase || (phase == SessionPhase.Idle && !_services.WakesUp) ? null : state.Detail;
		PhaseText = phase is SessionPhase.Ready ? "Connected" : Text;
		SubText = phase is SessionPhase.Ready or SessionPhase.ReadOnly ? Text : Detail ?? string.Empty;
		var name = _services.Store.Current.TryGet(Momentum5.Core.Settings.Keys.LocalName, out var local) && local.Length > 0 ? local : info?.Model;
		ChipText = phase is SessionPhase.Ready or SessionPhase.ReadOnly && !string.IsNullOrEmpty(name) ? name : Text;
		if (phase != _phase)
		{
			_phase = phase;
			OnPropertyChanged(nameof(Phase));
		}
	}
}
