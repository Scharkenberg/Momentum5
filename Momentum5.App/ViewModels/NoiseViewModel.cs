using System;
using System.Threading.Tasks;
using Momentum5.App.Services;
using Momentum5.Core.Settings;

namespace Momentum5.App.ViewModels;

/// <summary>Noise control as the official app models it: Adaptive / Custom / Off, one ANC to transparency slider, anti-wind, phone-call transparency.</summary>
public sealed partial class NoiseViewModel : ViewModelBase
{
	private readonly AppServices _services;
	private bool _busy;
	private NoiseMode? _wantMode;
	private int? _wantWind;
	private byte _lastCalls = 2;

	public NoiseViewModel(AppServices services)
		: base(services?.Store ?? throw new ArgumentNullException(nameof(services)), services.Ui)
	{
		_services = services;
		Level = new SettingViewModel<int>(Keys.AncLevel, services.Settings, services.Store, services.Ui, services.ReportError);
		AutoPause = new SettingViewModel<bool>(Keys.TransparencyAutoPause, services.Settings, services.Store, services.Ui, services.ReportError);
		PhoneCalls = new SettingViewModel<byte>(Keys.PhoneCallTransparency, services.Settings, services.Store, services.Ui, services.ReportError);
		Level.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(Level.IsEnabled))
			{
				OnPropertyChanged(nameof(LevelEnabled));
			}
			else if (e.PropertyName is nameof(Level.Value) or nameof(Level.NumericValue))
			{
				OnPropertyChanged(nameof(AncText));
				OnPropertyChanged(nameof(TransparencyText));
			}
		};
		PhoneCalls.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(PhoneCalls.Value) && PhoneCalls.Value > 0)
			{
				_lastCalls = PhoneCalls.Value;
			}

			OnPropertyChanged(nameof(CallsOn));
			OnPropertyChanged(nameof(CallsLevelEnabled));
		};
	}

	public SettingViewModel<int> Level { get; }

	public SettingViewModel<bool> AutoPause { get; }

	public SettingViewModel<byte> PhoneCalls { get; }

	public bool ModeEnabled => NoiseControl.IsAvailable(_services.Store.Current);

	/// <summary>What was picked, until the headset has it.</summary>
	private int ModeIndex => _wantMode is { } want ? (int)want : NoiseControl.TryGetMode(_services.Store.Current, out var m) ? (int)m : -1;

	/// <summary>Display order of the official app: Adaptive, Custom, Off.</summary>
	public int UiModeIndex
	{
		get => ModeIndex switch { 1 => 0, 2 => 1, 0 => 2, _ => -1 };
		set
		{
			NoiseMode? mode = value switch { 0 => NoiseMode.Adaptive, 1 => NoiseMode.Custom, 2 => NoiseMode.Off, _ => null };
			if (mode is { } m && (int)m != ModeIndex)
			{
				_wantMode = m;
				_ = SendAsync();
			}
		}
	}

	public bool LevelEnabled => Level.IsEnabled && ModeIndex == (int)NoiseMode.Custom;

	public string AncText => $"ANC {100 - Math.Clamp(Level.Value, 0, 100)}%";

	public string TransparencyText => $"{Math.Clamp(Level.Value, 0, 100)}% Transparency";

	private int WindIndex => _wantWind ?? NoiseControl.GetWindIndex(_services, _services.Store.Current);

	private bool WindAvailable => NoiseControl.IsAvailable(_services.Store.Current) && _services.Store.Current.TryGet(Keys.AncAntiWind, out _);

	/// <summary>Anti-wind only acts with Custom ANC; the official app greys it out in Adaptive.</summary>
	public bool WindOnEnabled => WindAvailable && ModeIndex == (int)NoiseMode.Custom;

	public string WindHint => WindAvailable && ModeIndex != (int)NoiseMode.Custom ? "Only in Custom." : string.Empty;

	public bool WindOn
	{
		get => WindIndex > 0;
		set
		{
			if (value != WindOn)
			{
				_wantWind = value ? (_services.Current.AntiWindAuto ? 1 : 2) : 0;
				_ = SendAsync();
			}
		}
	}

	/// <summary>0 = Auto, 1 = Max.</summary>
	public int WindChoiceIndex
	{
		get => _wantWind is > 0 and var want ? want - 1 : _services.Current.AntiWindAuto ? 0 : 1;
		set
		{
			if (value is 0 or 1 && WindOn && value != WindChoiceIndex)
			{
				_wantWind = value + 1;
				_ = SendAsync();
			}
		}
	}

	public bool WindChoiceEnabled => WindOnEnabled && WindOn;

	public bool CallsOn
	{
		get => PhoneCalls.Value > 0;
		set
		{
			if (value != CallsOn)
			{
				PhoneCalls.Value = value ? (_lastCalls > 0 ? _lastCalls : (byte)2) : (byte)0;
			}
		}
	}

	public bool CallsLevelEnabled => PhoneCalls.IsEnabled && CallsOn;

	protected override void OnStateChanged(HeadsetSnapshot snapshot) => Raise();

	protected override void OnDisposed()
	{
		Level.Dispose();
		AutoPause.Dispose();
		PhoneCalls.Dispose();
	}

	private async Task SendAsync()
	{
		Raise();
		if (_busy)
		{
			return;
		}

		_busy = true;
		try
		{
			while (_wantMode is not null || _wantWind is not null)
			{
				var (mode, wind) = (_wantMode, _wantWind);
				if (mode is { } m)
				{
					await NoiseControl.SetModeAsync(_services, m).ConfigureAwait(true);
				}

				if (wind is { } w)
				{
					await NoiseControl.SetWindAsync(_services, w).ConfigureAwait(true);
				}

				_wantMode = _wantMode == mode ? null : _wantMode;
				_wantWind = _wantWind == wind ? null : _wantWind;
			}
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			_wantMode = null;
			_wantWind = null;
			_services.ReportError("Couldn't change noise control.", ex);
		}
		finally
		{
			_busy = false;
			Raise();
		}
	}

	private void Raise()
	{
		OnPropertyChanged(nameof(UiModeIndex));
		OnPropertyChanged(nameof(ModeEnabled));
		OnPropertyChanged(nameof(LevelEnabled));
		OnPropertyChanged(nameof(WindOn));
		OnPropertyChanged(nameof(WindOnEnabled));
		OnPropertyChanged(nameof(WindHint));
		OnPropertyChanged(nameof(WindChoiceIndex));
		OnPropertyChanged(nameof(WindChoiceEnabled));
		OnPropertyChanged(nameof(CallsOn));
		OnPropertyChanged(nameof(CallsLevelEnabled));
	}
}
