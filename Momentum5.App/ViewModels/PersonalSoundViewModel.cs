using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Momentum5.App.Services;
using Momentum5.Client;
using Momentum5.Core.Domain;
using Momentum5.Core.Settings;

namespace Momentum5.App.ViewModels;

public sealed record SavedProfileRow(PersonalProfile Profile)
{
	public string Title => Profile.Saved.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

	public string DeleteName => $"Delete the copy of {Title}";
}

public sealed partial class PersonalSoundViewModel : PageViewModelBase
{
	private string _message = string.Empty;

	public PersonalSoundViewModel(AppServices services)
		: base(services)
	{
		Mode = Make(Keys.SoundMode, before: m => SoundRules.BeforeModeAsync(Services, m));
		SaveCommand = new RelayCommand(Save, () => TryRead(out _));
		OnStateChanged(services.Store.Current);
		LoadSaved();
	}

	public SettingViewModel<SoundMode> Mode { get; }

	public ObservableCollection<InfoRow> Values { get; } = [];

	public ObservableCollection<SavedProfileRow> Saved { get; } = [];

	public IRelayCommand SaveCommand { get; }

	public bool HasProfile => Services.Store.Current.TryGet(Keys.PersonalizationState, out var s) && s is not (PersonalState.None or PersonalState.Calibrating);

	public bool CanSwitch => Mode.IsEnabled && HasProfile;

	public bool IsActive
	{
		get => Mode.IsAvailable && Mode.Value == SoundMode.Personalization;
		set
		{
			if (value != IsActive)
			{
				Mode.Value = value ? SoundMode.Personalization : SoundMode.Off;
			}
		}
	}

	public string EmptyText => HasProfile ? string.Empty : "The headset has no personal profile. Make one with the hearing test in the phone app.";

	public string Message
	{
		get => _message;
		private set => SetProperty(ref _message, value);
	}

	protected override void OnStateChanged(HeadsetSnapshot snapshot)
	{
		if (Mode is null)
		{
			return;
		}

		Values.Clear();
		if (HasProfile && TryRead(out var p))
		{
			Values.Add(Row("Low", p.Gains.Low, p.Ratios.A, p.Thresholds.A));
			Values.Add(Row("Middle", p.Gains.Mid, p.Ratios.C, p.Thresholds.C));
			Values.Add(Row("High", p.Gains.High, p.Ratios.E, p.Thresholds.E));
		}

		foreach (var name in new[] { nameof(HasProfile), nameof(CanSwitch), nameof(IsActive), nameof(EmptyText) })
		{
			OnPropertyChanged(name);
		}

		SaveCommand.NotifyCanExecuteChanged();

		static InfoRow Row(string label, float gain, float ratio, float threshold) =>
			new(label, string.Create(CultureInfo.InvariantCulture, $"{gain:+0.0;-0.0;0} dB{(ratio > 1.005f ? string.Create(CultureInfo.InvariantCulture, $", {ratio:0.0#}:1 above {threshold:0} dB") : string.Empty)}"));
	}

	private bool TryRead(out PersonalProfile profile)
	{
		var s = Services.Store.Current;
		if (s.TryGet(Keys.PersonalThresholds, out var t) && s.TryGet(Keys.PersonalRatios, out var r) && s.TryGet(Keys.PersonalGains, out var g))
		{
			profile = new PersonalProfile(DateTimeOffset.UtcNow, t, r, g);
			return true;
		}

		profile = null!;
		return false;
	}

	private void Save()
	{
		if (TryRead(out var p))
		{
			Services.UpdateSettings(s => s with { PersonalProfiles = (PersonalProfile[])[p, .. s.PersonalProfiles] });
			LoadSaved();
			Message = "Saved on this PC.";
		}
	}

	public void Delete(SavedProfileRow row)
	{
		Services.UpdateSettings(s => s with { PersonalProfiles = (PersonalProfile[])[.. s.PersonalProfiles.Where(p => p != row.Profile)] });
		LoadSaved();
		Message = string.Empty;
	}

	public async Task RestoreAsync(SavedProfileRow row)
	{
		try
		{
			var s = Services.Settings;
			var ct = CancellationToken.None;
			var thresholds = await s.SetAsync(Keys.PersonalThresholds, row.Profile.Thresholds, ct).ConfigureAwait(true);
			var ratios = await s.SetAsync(Keys.PersonalRatios, row.Profile.Ratios, ct).ConfigureAwait(true);
			var gains = await s.SetAsync(Keys.PersonalGains, row.Profile.Gains, ct).ConfigureAwait(true);
			await s.RefreshAsync(SettingGroup.Sound, ct).ConfigureAwait(true);
			Message = thresholds.Verified && ratios.Verified && gains.Verified ? "Restored." : "The headset kept different values.";
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			Message = $"Not restored: {ex.Message}";
		}
	}

	private void LoadSaved()
	{
		Saved.Clear();
		foreach (var p in Services.Current.PersonalProfiles)
		{
			Saved.Add(new SavedProfileRow(p));
		}
	}
}
