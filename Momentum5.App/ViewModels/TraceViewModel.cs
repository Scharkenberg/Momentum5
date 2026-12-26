using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Momentum5.App.Services;
using Momentum5.Client;
using Momentum5.Protocol;

namespace Momentum5.App.ViewModels;

public sealed partial class TraceViewModel : ObservableObject, IDisposable
{
	private readonly InMemoryTap _tap;
	private readonly DispatcherQueueTimer _timer;
	private readonly UiCoalescer _recorded;
	private long _lastSequence = -1;
	private long _lastVersion = -1;

	public TraceViewModel(AppServices services)
	{
		_tap = services.Trace;
		ClearCommand = new RelayCommand(Clear);
		_timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
		_timer.Interval = TimeSpan.FromMilliseconds(400);
		_timer.IsRepeating = false;
		_timer.Tick += (_, _) => Pump();
		_recorded = new UiCoalescer(services.Ui, StartTimer);
		_tap.Recorded += _recorded.Request;
		Rebuild();
	}

	[ObservableProperty]
	public partial ObservableCollection<TraceEntry> Rows { get; private set; } = [];

	public IRelayCommand ClearCommand { get; }

	[ObservableProperty]
	public partial bool IsPaused { get; set; }

	/// <summary>0 = both, 1 = TX, 2 = RX.</summary>
	[ObservableProperty]
	public partial int DirectionIndex { get; set; }

	[ObservableProperty]
	public partial string CommandFilter { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string CountText { get; set; } = string.Empty;

	partial void OnDirectionIndexChanged(int value) => Rebuild();

	partial void OnCommandFilterChanged(string value) => Rebuild();

	private bool Matches(TraceEntry e)
	{
		if (DirectionIndex == 1 && e.Direction != FrameDirection.Tx)
		{
			return false;
		}

		if (DirectionIndex == 2 && e.Direction != FrameDirection.Rx)
		{
			return false;
		}

		var f = CommandFilter.Trim();
		return f.Length == 0 || e.Command.Contains(f, StringComparison.OrdinalIgnoreCase) || e.Text.Contains(f, StringComparison.OrdinalIgnoreCase);
	}

	private void Rebuild()
	{
		var all = _tap.Snapshot();
		_lastVersion = _tap.Version;
		_lastSequence = all.Length > 0 ? all[^1].Sequence : -1;
		Rows = [.. all.Where(Matches)];
		Count(all.Length);
	}

	private bool _disposed;

	private void StartTimer()
	{
		if (!_disposed && !_timer.IsRunning)
		{
			_timer.Start();
		}
	}

	partial void OnIsPausedChanged(bool value) => Pump();

	private void Pump()
	{
		var version = _tap.Version;
		if (IsPaused || version == _lastVersion)
		{
			return;
		}

		_lastVersion = version;
		var all = _tap.Snapshot();
		foreach (var e in all.Where(e => e.Sequence > _lastSequence && Matches(e)))
		{
			Rows.Add(e);
		}

		_lastSequence = all.Length > 0 ? all[^1].Sequence : -1;
		while (Rows.Count > _tap.Capacity)
		{
			Rows.RemoveAt(0);
		}

		Count(all.Length);
	}

	private void Count(int captured) => CountText = $"{Rows.Count} shown of {captured} captured";

	private void Clear()
	{
		_tap.Clear();
		Rebuild();
	}

	public static string ToHexBlock(IEnumerable<TraceEntry> entries) =>
		string.Join(Environment.NewLine, entries.Select(e => $"{(e.Direction == FrameDirection.Tx ? "TX" : "RX")} {e.Hex}"));

	public static string ToLineBlock(IEnumerable<TraceEntry> entries) =>
		string.Join(Environment.NewLine, entries.Select(e => e.Line));

	public void Dispose()
	{
		_disposed = true;
		_tap.Recorded -= _recorded.Request;
		_timer.Stop();
	}
}
