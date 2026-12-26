using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Momentum5.App.Services;
using Momentum5.Client;
using Momentum5.Core.Domain;
using Momentum5.Core.Settings;

namespace Momentum5.App.ViewModels;

/// <summary>Sound Check: plays with the live equalizer while the questions are answered; leaving without saving puts the old sound back.</summary>
public sealed partial class SoundCheckViewModel : PageViewModelBase
{
	private readonly SoundCheckChoice[] _choices = new SoundCheckChoice[SoundCheck.Steps];
	private double[]? _before;
	private SoundMode _modeBefore;
	private double[]? _next;
	private Task _applying = Task.CompletedTask;
	private int _step = -1;
	private bool _saved;
	private string _name = "My sound";
	private string _message = string.Empty;

	public SoundCheckViewModel(AppServices services)
		: base(services)
	{
		StartCommand = new AsyncRelayCommand(StartAsync, () => CanStart);
		BackCommand = new RelayCommand(() => Go(_step - 1), () => _step > 0);
		NextCommand = new RelayCommand(() => Go(_step + 1));
		SaveCommand = new AsyncRelayCommand(SaveAsync);
	}

	public IAsyncRelayCommand StartCommand { get; }

	public IRelayCommand BackCommand { get; }

	public IRelayCommand NextCommand { get; }

	public IAsyncRelayCommand SaveCommand { get; }

	public bool IsIntro => _step < 0;

	public bool IsAsking => _step is >= 0 and < SoundCheck.Steps;

	public bool IsResult => _step == SoundCheck.Steps;

	public string StepText => $"{Math.Clamp(_step + 1, 1, SoundCheck.Steps)} of {SoundCheck.Steps}";

	public string NextText => _step == SoundCheck.Steps - 1 ? "Finish" : "Next";

	/// <summary>0 = A, 1 = B, 2 = no preference.</summary>
	public int ChoiceIndex
	{
		get => IsAsking ? _choices[_step] switch { SoundCheckChoice.A => 0, SoundCheckChoice.B => 1, _ => 2 } : -1;
		set
		{
			if (IsAsking && value is >= 0 and <= 2)
			{
				_choices[_step] = value switch { 0 => SoundCheckChoice.A, 1 => SoundCheckChoice.B, _ => SoundCheckChoice.Neutral };
				Apply(SoundCheck.Gains(_choices, _step));
			}
		}
	}

	public string Name
	{
		get => _name;
		set => SetProperty(ref _name, value ?? string.Empty);
	}

	public string Message
	{
		get => _message;
		private set => SetProperty(ref _message, value);
	}

	private bool CanStart => Services.Store.Current is { Session.Trust: not TrustTier.Unknown } s
		&& s.TryGet(Keys.EqConfig, out var cfg) && cfg.Bands == SoundCheck.Bands && s.TryGet(Keys.EqAllGains, out _);

	protected override void OnStateChanged(HeadsetSnapshot snapshot) => StartCommand?.NotifyCanExecuteChanged();

	private async Task StartAsync()
	{
		var snapshot = Services.Store.Current;
		_before = snapshot.TryGet(Keys.EqAllGains, out var gains) ? [.. gains] : null;
		_modeBefore = snapshot.TryGet(Keys.SoundMode, out var mode) ? mode : SoundMode.GraphicEq;
		Array.Clear(_choices);
		try
		{
			await Services.Settings.SetAsync(Keys.SoundMode, SoundMode.GraphicEq, CancellationToken.None).ConfigureAwait(true);
			Message = string.Empty;
			Go(0);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			Message = ex.Message;
		}
	}

	private void Go(int step)
	{
		_step = step;
		foreach (var name in new[] { nameof(IsIntro), nameof(IsAsking), nameof(IsResult), nameof(StepText), nameof(NextText), nameof(ChoiceIndex) })
		{
			OnPropertyChanged(name);
		}

		BackCommand.NotifyCanExecuteChanged();
		Apply(SoundCheck.Gains(_choices, IsAsking ? step : -1));
	}

	/// <summary>Writes the newest curve; one that is overtaken while the headset is busy is skipped.</summary>
	private void Apply(double[] gains)
	{
		_next = gains;
		if (_applying.IsCompleted)
		{
			_applying = RunAsync();
		}

		async Task RunAsync()
		{
			while (_next is { } wanted)
			{
				_next = null;
				try
				{
					var cfg = Services.Store.Current.Get(Keys.EqConfig);
					await Services.Settings.SetEqAsync((double[])[.. wanted.Select(g => Math.Clamp(g, cfg?.MinDb ?? -6, cfg?.MaxDb ?? 6))], CancellationToken.None).ConfigureAwait(true);
				}
				catch (Exception ex) when (ex is not OperationCanceledException)
				{
					Message = ex.Message;
				}
			}
		}
	}

	private async Task SaveAsync()
	{
		await _applying.ConfigureAwait(true);
		var bass = Services.Store.Current.TryGet(Keys.BassBoost, out var b) && b;
		var name = new PresetsViewModel(Services).Add(new EqPreset(Name.Trim() is { Length: > 0 } n ? n : "My sound", SoundCheck.Gains(_choices, -1), bass, SoundMode.GraphicEq));
		_saved = true;
		Message = $"Saved as {name}.";
	}

	protected override void OnDisposed()
	{
		if (!_saved && _step >= 0 && _before is { } gains)
		{
			_ = RestoreAsync(gains);
		}

		base.OnDisposed();
	}

	private async Task RestoreAsync(double[] gains)
	{
		_next = null;
		await _applying.ConfigureAwait(true);
		try
		{
			await Services.Settings.SetEqAsync(gains, CancellationToken.None).ConfigureAwait(true);
			await SoundRules.BeforeModeAsync(Services, _modeBefore).ConfigureAwait(true);
			await Services.Settings.SetAsync(Keys.SoundMode, _modeBefore, CancellationToken.None).ConfigureAwait(true);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			Services.ReportError("Couldn't bring back the old sound.", ex);
		}
	}
}
