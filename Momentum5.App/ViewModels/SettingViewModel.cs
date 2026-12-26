using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Momentum5.Client;
using Momentum5.App.Services;
using Momentum5.Core.Settings;

namespace Momentum5.App.ViewModels;

/// <summary>Setting Value shows and sends the change at once; a change made while one is being sent goes out right after it. A failure brings back the last confirmed value.</summary>
public sealed partial class SettingViewModel<T> : ViewModelBase
{
	private readonly SettingKey<T> _key;
	private readonly ISettingService _service;
	private readonly Action<string>? _error;
	private T _value = default!;
	private T _confirmed = default!;
	private bool _isBusy;
	private bool _isAvailable;
	private bool _isWritable;
	private bool _suppress;
	private string? _warning;
	private bool _pendingApply;
	private bool _hasNext;
	private T _next = default!;
	private CancellationTokenSource? _debounce;

	public SettingViewModel(SettingKey<T> key, ISettingService service, IHeadsetState state, IUiDispatcher ui, Action<string>? error = null)
		: base(state, ui)
	{
		_key = key;
		_service = service;
		_error = error;
		SetCommand = new AsyncRelayCommand<T>(v => ApplyAsync(v!));
		OnStateChanged(state.Current);
	}

	public T Value
	{
		get => _value;
		set
		{
			if (_suppress || EqualityComparer<T>.Default.Equals(_value, value))
			{
				return;
			}

			_value = value;
			OnPropertyChanged();
			_ = ApplyAsync(value);
		}
	}

	/// <summary>Runs before each write the user makes, for settings that need another one changed first.</summary>
	public Func<T, Task>? Before { get; init; }

	public int DebounceMs { get; init; } = SliderDelayMs;

	/// <summary>Long enough to skip the values a drag passes through, too short to notice.</summary>
	public const int SliderDelayMs = 80;

	/// <summary>Slider-friendly view of <see cref="Value"/> for numeric T (int, byte...); writes are debounced.</summary>
	public double NumericValue
	{
		get => Convert.ToDouble(_value, CultureInfo.InvariantCulture);
		set
		{
			var target = (T)Convert.ChangeType(Math.Round(value), typeof(T), CultureInfo.InvariantCulture);
			if (_suppress || EqualityComparer<T>.Default.Equals(_value, target))
			{
				return;
			}

			_value = target;
			OnPropertyChanged();
			OnPropertyChanged(nameof(Value));
			_pendingApply = true;
			_debounce?.Cancel();
			var cts = _debounce = new CancellationTokenSource();
			_ = DebouncedApplyAsync(target, cts.Token);
		}
	}

	public bool IsWritable => _isWritable;

	public bool IsBusy
	{
		get => _isBusy;
		private set => SetProperty(ref _isBusy, value);
	}

	public bool IsAvailable
	{
		get => _isAvailable;
		private set
		{
			if (SetProperty(ref _isAvailable, value))
			{
				OnPropertyChanged(nameof(IsEnabled));
			}
		}
	}

	public bool IsEnabled => _isAvailable && _isWritable;

	public string? Warning
	{
		get => _warning;
		private set => SetProperty(ref _warning, value);
	}

	public IAsyncRelayCommand<T> SetCommand { get; }

	protected override void OnStateChanged(HeadsetSnapshot snapshot)
	{
		_isWritable = snapshot.Session is { Trust: not TrustTier.Unknown };
		IsAvailable = snapshot.TryGet(_key, out var current);
		OnPropertyChanged(nameof(IsEnabled));
		if (IsAvailable && !_isBusy && !_pendingApply)
		{
			_confirmed = current;
			SetSilently(current);
		}
	}

	private async Task DebouncedApplyAsync(T value, CancellationToken ct)
	{
		try
		{
			await Task.Delay(DebounceMs, ct).ConfigureAwait(true);
		}
		catch (OperationCanceledException)
		{
			return;
		}

		await ApplyAsync(value).ConfigureAwait(true);
	}

	private async Task ApplyAsync(T value)
	{
		_pendingApply = false;
		if (!IsEnabled)
		{
			SetSilently(_confirmed);
			return;
		}

		_next = value;
		_hasNext = true;
		if (_isBusy)
		{
			return;
		}

		IsBusy = true;
		try
		{
			while (_hasNext)
			{
				_hasNext = false;
				value = _next;
				if (Before is { } before)
				{
					await before(value).ConfigureAwait(true);
				}

				var result = await _service.SetAsync(_key, value, CancellationToken.None).ConfigureAwait(true);
				_confirmed = result.Actual;
				if (!_hasNext && !_pendingApply)
				{
					SetSilently(result.Actual);
				}

				Warning = result.Verified ? null : "The headset kept its own setting.";
			}
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			_hasNext = false;
			SetSilently(_confirmed);
			AppLog.Write($"{_key.Name}: {ex}");
			_error?.Invoke($"Couldn't change {Words(_key.Name)}. {ErrorText.For(ex)}");
		}
		finally
		{
			IsBusy = false;
			Sync(); // what the headset reported meanwhile
		}
	}

	/// <summary>"AutoOff" as "auto off".</summary>
	private static string Words(string name) => string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) && char.IsLower(name[i - 1]) ? $" {char.ToLowerInvariant(c)}" : i == 0 ? char.ToLowerInvariant(c).ToString() : c.ToString()));

	private void SetSilently(T value)
	{
		_suppress = true;
		try
		{
			if (!EqualityComparer<T>.Default.Equals(_value, value))
			{
				_value = value;
				OnPropertyChanged(nameof(Value));
				OnPropertyChanged(nameof(NumericValue));
			}
		}
		finally
		{
			_suppress = false;
		}
	}
}
