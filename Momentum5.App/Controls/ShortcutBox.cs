using System;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI.Core;

namespace Momentum5.App.Controls;

public sealed partial class ShortcutBox : UserControl
{
	public static readonly DependencyProperty GestureProperty = DependencyProperty.Register(
		nameof(Gesture), typeof(string), typeof(ShortcutBox), new PropertyMetadata(string.Empty, (d, _) => ((ShortcutBox)d).ShowGesture()));

	private readonly TextBox _box = new() { IsReadOnly = true, PlaceholderText = "None", HorizontalAlignment = HorizontalAlignment.Stretch };

	public ShortcutBox()
	{
		IsTabStop = false;
		Content = _box;
		ToolTipService.SetToolTip(_box, "Press Win or Alt, or Ctrl and Shift, with a key. Backspace clears.");
		AutomationProperties.SetHelpText(_box, "Press the keys to set this shortcut. Backspace clears it.");
		_box.PreviewKeyDown += OnKey;
		_box.GotFocus += (_, _) =>
		{
			// The current shortcuts would otherwise fire instead of being recorded.
			App.Hotkeys?.Suspend();
			_box.PlaceholderText = "Press keys";
		};
		_box.LostFocus += (_, _) => Leave();
		Unloaded += (_, _) => Leave();
	}

	public string Gesture
	{
		get => (string)GetValue(GestureProperty);
		set => SetValue(GestureProperty, value);
	}

	public string Label
	{
		get => AutomationProperties.GetName(_box);
		set => AutomationProperties.SetName(_box, value);
	}

	private void Leave()
	{
		_box.PlaceholderText = "None";
		ShowGesture();
		App.Hotkeys?.Resume();
	}

	private void ShowGesture() => _box.Text = Gesture;

	private void OnKey(object sender, KeyRoutedEventArgs e)
	{
		var modifiers = $"{Held("Ctrl", VirtualKey.Control)}{Held("Win", VirtualKey.LeftWindows, VirtualKey.RightWindows)}{Held("Alt", VirtualKey.Menu)}{Held("Shift", VirtualKey.Shift)}";
		if (modifiers.Length == 0)
		{
			if (e.Key is VirtualKey.Back or VirtualKey.Delete)
			{
				Gesture = string.Empty;
				e.Handled = true;
			}

			return;
		}

		if (e.Key == VirtualKey.Tab)
		{
			return;
		}

		e.Handled = true;
		var key = e.Key switch
		{
			>= VirtualKey.A and <= VirtualKey.Z => ((char)e.Key).ToString(),
			>= VirtualKey.Number0 and <= VirtualKey.Number9 => ((char)e.Key).ToString(),
			>= VirtualKey.F1 and <= VirtualKey.F24 => $"F{e.Key - VirtualKey.F1 + 1}",
			_ => null,
		};
		// A plain Ctrl+C or Shift+A would take that key away from every other app.
		var plain = modifiers is "Ctrl+" or "Shift+" && key?.Length == 1;
		if (key is null || plain || (modifiers == "Alt+" && key == "F4"))
		{
			_box.Text = modifiers;
		}
		else
		{
			Gesture = modifiers + key;
			ShowGesture();
		}
	}

	private static string Held(string name, params ReadOnlySpan<VirtualKey> keys)
	{
		foreach (var key in keys)
		{
			if (InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down))
			{
				return name + "+";
			}
		}

		return string.Empty;
	}
}
