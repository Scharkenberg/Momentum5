using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Momentum5.App.Services;
using Momentum5.App.ViewModels;
using Momentum5.Client;
using Momentum5.Core.Settings;

namespace Momentum5.App.Controls;

public sealed partial class PresetBox : UserControl
{
	private readonly ComboBox _box = new() { HorizontalAlignment = HorizontalAlignment.Stretch, DisplayMemberPath = string.Empty };
	private readonly PresetsViewModel _presets = new(App.Services);
	private readonly UiCoalescer _refresh;
	private EqPreset? _next;
	private bool _applying;
	private bool _syncing;

	public PresetBox()
	{
		Content = _box;
		HorizontalContentAlignment = HorizontalAlignment.Stretch;
		Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_box, "Preset");
		_refresh = new UiCoalescer(App.Services.Ui, Sync);
		Fill();

		_box.SelectionChanged += async (_, _) =>
		{
			if (!_syncing && _box.SelectedIndex is >= 0 and var i && i < _presets.Items.Count)
			{
				await ApplyAsync(_presets.Items[i].Preset);
			}
		};
		Loaded += (_, _) =>
		{
			App.Services.Store.Changed -= OnState;
			App.Services.Store.Changed += OnState;
			PresetsViewModel.ListChanged -= OnList;
			PresetsViewModel.ListChanged += OnList;
			OnList(this, EventArgs.Empty);
		};
		Unloaded += (_, _) =>
		{
			App.Services.Store.Changed -= OnState;
			PresetsViewModel.ListChanged -= OnList;
		};
	}

	/// <summary>The box keeps showing the choice while it is sent; a newer choice goes out right after.</summary>
	private async Task ApplyAsync(EqPreset preset)
	{
		_next = preset;
		if (_applying)
		{
			return;
		}

		_applying = true;
		while (_next is { } next)
		{
			_next = null;
			await _presets.ApplyAsync(next);
		}

		_applying = false;
		Sync(); // a failed change leaves the headset as it was
	}

	private void Fill()
	{
		_syncing = true;
		_box.Items.Clear();
		foreach (var item in _presets.Items)
		{
			_box.Items.Add(item.Name);
		}

		_syncing = false;
	}

	private void OnList(object? sender, EventArgs e)
	{
		_presets.Reload();
		Fill();
		Sync();
	}

	private void OnState(object? sender, HeadsetSnapshot snapshot) => _refresh.Request();

	private void Sync()
	{
		if (_applying)
		{
			return;
		}

		var snapshot = App.Services.Store.Current;
		IsEnabled = snapshot.Session is { Trust: not TrustTier.Unknown } && snapshot.TryGet(Keys.EqConfig, out _);
		var index = -1;
		var known = snapshot.TryGet(Keys.EqAllGains, out var gains);
		if (known && gains is not null)
		{
			var bass = snapshot.TryGet(Keys.BassBoost, out var b) && b;
			var match = _presets.Items.FirstOrDefault(p => p.Preset.Bass == bass && p.Preset.Gains.Length == gains.Count
				&& p.Preset.Gains.Zip(gains).All(g => Math.Abs(g.First - g.Second) < 0.05));
			index = match is null ? -1 : _presets.Items.IndexOf(match);
		}

		_syncing = true;
		var count = _presets.Items.Count;
		if (index < 0 && _box.Items.Count == count)
		{
			_box.Items.Add("Custom");
		}

		_box.SelectedIndex = !known ? -1 : index < 0 ? count : index;
		if (index >= 0 && _box.Items.Count > count)
		{
			_box.Items.RemoveAt(count);
		}

		_syncing = false;
	}
}
