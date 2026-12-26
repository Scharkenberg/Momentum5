using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Momentum5.App.Services;
using Momentum5.Client;
using Momentum5.Core.Domain;
using Momentum5.Core.Settings;

namespace Momentum5.App.ViewModels;

public sealed record PresetItem(EqPreset Preset, bool BuiltIn)
{
	public string Name => Preset.Name;

	public string Summary => (BuiltIn, Preset.Bass) switch { (true, true) => "Bass boost", (false, true) => "Yours, bass boost", (false, false) => "Yours", _ => string.Empty };

	/// <summary>What a screen reader says for the row.</summary>
	public override string ToString() => Summary.Length > 0 ? $"{Name}, {Summary}" : Name;

	/// <summary>The equalizer curve as a small line, +6 dB at the top and -6 dB at the bottom of 24 pixels.</summary>
	public Microsoft.UI.Xaml.Media.PointCollection Curve
	{
		get
		{
			var points = new Microsoft.UI.Xaml.Media.PointCollection();
			for (var i = 0; i < Preset.Gains.Length; i++)
			{
				points.Add(new Windows.Foundation.Point(1 + (70.0 * i / Math.Max(1, Preset.Gains.Length - 1)), 12 - (Math.Clamp(Preset.Gains[i], -6, 6) * 11 / 6)));
			}

			return points;
		}
	}
}

public sealed partial class PresetsViewModel : ObservableObject
{
	/// <summary>
	/// Rock to Jazz are the official app's MOMENTUM 4 curves (5 bands) spread over the M5's 8 bands: the M5's own values are not readable from the app.
	/// </summary>
	public static IReadOnlyList<EqPreset> BuiltIns { get; } =
	(EqPreset[])[
		new("Flat", new double[8], false, SoundMode.GraphicEq),
		new("Rock", [0.7, 2.1, 2, 1.6, 0.1, -2, -2, -2], false, SoundMode.GraphicEq),
		new("Pop", [-0.9, -1.9, 1.2, 2.2, 1.5, 0, 0, 0], false, SoundMode.GraphicEq),
		new("Dance", [3, 1.2, -0.1, 1.1, 2.1, 3, 3, 3], false, SoundMode.GraphicEq),
		new("Hip-Hop", [2.5, 0.8, -0.8, -0.2, -0.6, -1.5, -1.5, -1.5], false, SoundMode.GraphicEq),
		new("Classical", [-1.8, -1.2, 1.7, 3, 3.7, 4, 4, 4], false, SoundMode.GraphicEq),
		new("Movie", [0, 0.5, 2, 2, 0.3, -2, -2, -2], false, SoundMode.GraphicEq),
		new("Jazz", [-2, 0.5, 2.2, 2.2, 1.3, 0, 0, 0], false, SoundMode.GraphicEq),
		new("Bass+", [4, 3.5, 2, 0.5, 0, 0, 0, 0], true, SoundMode.GraphicEq),
		new("Vocal", [-1.5, -1, 0, 1.5, 3, 2, 0.5, -0.5], false, SoundMode.GraphicEq),
		new("Quieter", [.. Enumerable.Repeat(-4.5, 8)], false, SoundMode.GraphicEq),
	];

	private readonly AppServices _services;
	private readonly PresetStore _store;
	private PresetItem? _selected;
	private string _nameInput = string.Empty;
	private string _message = string.Empty;
	private bool _busy;

	public PresetsViewModel(AppServices services)
	{
		_services = services;
		_store = new PresetStore(null, services.ReportError);
		ApplyCommand = new AsyncRelayCommand(ApplySelectedAsync, () => _selected is not null && !_busy);
		SaveCurrentCommand = new RelayCommand(SaveCurrent, () => _nameInput.Trim().Length > 0);
		RestoreCommand = new RelayCommand(RestoreBuiltIns, () => _services.Current.HiddenPresets.Count > 0);
		UpCommand = new RelayCommand(() => Move(-1), () => _selected is not null && Items.IndexOf(_selected) > 0);
		DownCommand = new RelayCommand(() => Move(1), () => _selected is not null && Items.IndexOf(_selected) < Items.Count - 1);
		Reload();
	}

	public ObservableCollection<PresetItem> Items { get; } = [];

	public IAsyncRelayCommand ApplyCommand { get; }

	public IRelayCommand SaveCurrentCommand { get; }

	public bool HasSelection => _selected is not null;

	public bool CanRename => _selected is { BuiltIn: false };

	public string DeleteText => _selected is { BuiltIn: true } ? "Hide" : "Delete";

	public IRelayCommand RestoreCommand { get; }

	public IRelayCommand UpCommand { get; }

	public IRelayCommand DownCommand { get; }

	public PresetItem? Selected
	{
		get => _selected;
		set
		{
			if (SetProperty(ref _selected, value))
			{
				OnPropertyChanged(nameof(HasSelection));
				OnPropertyChanged(nameof(CanRename));
				OnPropertyChanged(nameof(DeleteText));
				ApplyCommand.NotifyCanExecuteChanged();
				UpCommand.NotifyCanExecuteChanged();
				DownCommand.NotifyCanExecuteChanged();
			}
		}
	}

	public string NameInput
	{
		get => _nameInput;
		set
		{
			if (SetProperty(ref _nameInput, value))
			{
				SaveCurrentCommand.NotifyCanExecuteChanged();
			}
		}
	}

	public string Message
	{
		get => _message;
		private set => SetProperty(ref _message, value);
	}

	public string ExportJson(bool all = false) =>
		PresetCodec.Serialize(!all && _selected is { } s ? (EqPreset[])[s.Preset] : UserPresets());

	public int Import(string json)
	{
		try
		{
			var parsed = PresetCodec.Parse(json);
			var user = UserPresets().ToList();
			foreach (var p in parsed)
			{
				user.Add(p with { Name = UniqueName(p.Name, user.Select(x => x.Name)) });
			}

			_store.Save(user);
			Changed();
			Message = parsed.Count == 1 ? "Imported 1 preset." : $"Imported {parsed.Count} presets.";
			return parsed.Count;
		}
		catch (FormatException ex)
		{
			Message = ex.Message;
			return 0;
		}
	}

	public async Task ApplyAsync(EqPreset preset)
	{
		var snapshot = _services.Store.Current;
		if (snapshot.Session is null || snapshot.Session.Trust == TrustTier.Unknown)
		{
			Message = "Connect a supported headset first.";
			return;
		}

		if (!snapshot.TryGet(Keys.EqConfig, out var cfg))
		{
			Message = "The headset is still loading. Try again in a moment.";
			return;
		}

		if (preset.Gains.Length != cfg.Bands)
		{
			preset = preset with { Gains = PresetCodec.Fit(preset.Gains, cfg.Bands, i => snapshot.TryGet(Keys.EqBandFreq(i), out var hz) ? hz : 0) };
		}

		var gains = preset.Gains.Select(g => Math.Round(Math.Clamp(g, cfg.MinDb, cfg.MaxDb), 1)).ToArray();
		_busy = true;
		ApplyCommand.NotifyCanExecuteChanged();
		try
		{
			var mode = preset.Mode == SoundMode.Personalization ? SoundMode.GraphicEq : preset.Mode;
			var s = _services.Settings;
			var modeOk = (snapshot.TryGet(Keys.SoundMode, out var modeNow) && modeNow == mode) || (await s.SetAsync(Keys.SoundMode, mode, CancellationToken.None).ConfigureAwait(true)).Verified;
			var eq = await s.SetEqAsync(gains, CancellationToken.None).ConfigureAwait(true);
			var bassOk = (snapshot.TryGet(Keys.BassBoost, out var bassNow) && bassNow == preset.Bass) || (await s.SetAsync(Keys.BassBoost, preset.Bass, CancellationToken.None).ConfigureAwait(true)).Verified;
			Message = modeOk && eq.Verified && bassOk
				? $"Applied {preset.Name}."
				: $"Applied {preset.Name}, but the headset kept some of its own values.";
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			Message = $"Couldn't apply {preset.Name}. {ErrorText.For(ex)}";
			_services.ReportError($"Couldn't apply {preset.Name}.", ex);
		}
		finally
		{
			_busy = false;
			ApplyCommand.NotifyCanExecuteChanged();
		}
	}

	private Task ApplySelectedAsync() => _selected is null ? Task.CompletedTask : ApplyAsync(_selected.Preset);

	private void SaveCurrent()
	{
		var snapshot = _services.Store.Current;
		if (!snapshot.TryGet(Keys.EqAllGains, out var gains))
		{
			Message = "Connect the headset first.";
			return;
		}

		var name = _nameInput.Trim();
		if (!ValidName(name, null))
		{
			return;
		}

		var mode = snapshot.TryGet(Keys.SoundMode, out var m) && m != SoundMode.Personalization ? m : SoundMode.GraphicEq;
		var user = UserPresets().ToList();
		user.Add(new EqPreset(name, [.. gains], snapshot.TryGet(Keys.BassBoost, out var bass) && bass, mode));
		_store.Save(user);
		Changed();
		NameInput = string.Empty;
		Message = $"Saved {name}.";
	}

	public void Rename(string text)
	{
		if (_selected is not { BuiltIn: false } item)
		{
			return;
		}

		var name = text.Trim();
		if (!ValidName(name, item.Name))
		{
			return;
		}

		_store.Save(UserPresets().Select(p => p.Name == item.Name ? p with { Name = name } : p));
		Changed();
		Message = $"Renamed to {name}.";
	}

	public void Delete()
	{
		if (_selected is not { } item)
		{
			return;
		}

		if (item.BuiltIn)
		{
			_services.UpdateSettings(s => s with { HiddenPresets = (string[])[.. s.HiddenPresets, item.Name] });
			Changed();
			Message = $"{item.Name} is hidden. Bring it back from More.";
			return;
		}

		_store.Save(UserPresets().Where(p => p.Name != item.Name));
		Changed();
		Message = $"Deleted {item.Name}.";
	}

	private void RestoreBuiltIns()
	{
		_services.UpdateSettings(s => s with { HiddenPresets = [] });
		Changed();
		Message = string.Empty;
	}

	private void Move(int by)
	{
		var from = _selected is null ? -1 : Items.IndexOf(_selected);
		if (from >= 0 && from + by >= 0 && from + by < Items.Count)
		{
			var names = Items.Select(i => i.Name).ToList();
			(names[from], names[from + by]) = (names[from + by], names[from]);
			_services.UpdateSettings(s => s with { PresetOrder = names });
			Changed();
		}
	}

	public string Add(EqPreset preset)
	{
		var user = UserPresets().ToList();
		var name = UniqueName(preset.Name, user.Select(p => p.Name));
		user.Add(preset with { Name = name });
		_store.Save(user);
		Changed();
		return name;
	}

	private bool ValidName(string name, string? allowed)
	{
		if (name.Length is 0 or > 60)
		{
			Message = "Enter a name of up to 60 characters.";
			return false;
		}

		if (!string.Equals(name, allowed, StringComparison.OrdinalIgnoreCase)
			&& Items.Any(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase)))
		{
			Message = $"There is already a preset called {name}.";
			return false;
		}

		return true;
	}

	private static string UniqueName(string name, IEnumerable<string> existing)
	{
		var taken = new HashSet<string>(existing.Concat(BuiltIns.Select(b => b.Name)), StringComparer.OrdinalIgnoreCase);
		if (!taken.Contains(name))
		{
			return name;
		}

		for (var n = 2; ; n++)
		{
			var candidate = $"{name} ({n})";
			if (!taken.Contains(candidate))
			{
				return candidate;
			}
		}
	}

	private IReadOnlyList<EqPreset> UserPresets() => _store.Load();

	/// <summary>The list was changed by any page, so every preset box shows the same presets.</summary>
	public static event EventHandler? ListChanged;

	private void Changed()
	{
		Reload();
		ListChanged?.Invoke(this, EventArgs.Empty);
	}

	public void Reload()
	{
		var keep = _selected?.Name;
		Items.Clear();
		var hidden = _services.Current.HiddenPresets;
		var order = _services.Current.PresetOrder.ToList();
		var all = BuiltIns.Where(p => !hidden.Contains(p.Name)).Select(p => new PresetItem(p, true))
			.Concat(_store.Load().Select(p => new PresetItem(p, false)));
		foreach (var item in all.OrderBy(i => order.IndexOf(i.Name) is >= 0 and var at ? at : int.MaxValue))
		{
			Items.Add(item);
		}

		Selected = Items.FirstOrDefault(i => i.Name == keep);
		RestoreCommand.NotifyCanExecuteChanged();
	}
}
