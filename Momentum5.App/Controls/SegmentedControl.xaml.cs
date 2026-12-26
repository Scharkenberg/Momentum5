using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Momentum5.App.Controls;

/// <summary>Options is comma separated.</summary>
public sealed partial class SegmentedControl : UserControl
{
	public static readonly DependencyProperty OptionsProperty = DependencyProperty.Register(nameof(Options), typeof(string), typeof(SegmentedControl), new PropertyMetadata(string.Empty, (d, _) => ((SegmentedControl)d).Rebuild()));

	public static readonly DependencyProperty SelectedIndexProperty = DependencyProperty.Register(nameof(SelectedIndex), typeof(int), typeof(SegmentedControl), new PropertyMetadata(-1, (d, _) => ((SegmentedControl)d).Sync()));

	public SegmentedControl()
	{
		InitializeComponent();
		IsTabStop = false;
		KeyDown += OnKeyDown;
	}

	/// <summary>One tab stop for the group; the arrow keys move the selection, as in a radio group.</summary>
	private void OnKeyDown(object sender, KeyRoutedEventArgs e)
	{
		var step = e.Key switch { VirtualKey.Left or VirtualKey.Up => -1, VirtualKey.Right or VirtualKey.Down => 1, _ => 0 };
		var next = SelectedIndex + step;
		if (step != 0 && next >= 0 && next < Host.Children.Count && Host.Children[next] is SegmentButton button)
		{
			e.Handled = true;
			button.Select?.Invoke();
			button.Focus(FocusState.Keyboard);
		}
	}

	public string Options
	{
		get => (string)GetValue(OptionsProperty);
		set => SetValue(OptionsProperty, value);
	}

	public int SelectedIndex
	{
		get => (int)GetValue(SelectedIndexProperty);
		set => SetValue(SelectedIndexProperty, value);
	}

	private void Rebuild()
	{
		Host.Children.Clear();
		Host.ColumnDefinitions.Clear();
		var items = Options.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		for (var i = 0; i < items.Length; i++)
		{
			var index = i;
			Host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
			var button = new SegmentButton
			{
				Content = items[i],
				HorizontalAlignment = HorizontalAlignment.Stretch,
				MinHeight = 32,
				MinWidth = 0,
				Padding = new Thickness(4, 0, 4, 0),
			};
			button.Select = () =>
			{
				SelectedIndex = index;
				Sync();
			};
			button.Click += (_, _) => button.Select();
			Microsoft.UI.Xaml.Automation.AutomationProperties.SetPositionInSet(button, i + 1);
			Microsoft.UI.Xaml.Automation.AutomationProperties.SetSizeOfSet(button, items.Length);
			Grid.SetColumn(button, i);
			Host.Children.Add(button);
		}

		Sync();
	}

	private void Sync()
	{
		for (var i = 0; i < Host.Children.Count; i++)
		{
			if (Host.Children[i] is ToggleButton b)
			{
				b.IsChecked = i == SelectedIndex;
				b.IsTabStop = i == Math.Max(0, SelectedIndex);
			}
		}
	}
}
