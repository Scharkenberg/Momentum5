using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Momentum5.App.Shell;
using Momentum5.Client;

namespace Momentum5.App.Controls;

/// <summary>In the compact window and the tray panel, which have no Back button, a page below another gets one here.</summary>
public sealed partial class PageHeader : UserControl
{
	private readonly TextBlock _title = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
	private readonly TextBlock _offline = new() { Text = "Not connected", Visibility = Visibility.Collapsed };
	private readonly Button _back = new() { Visibility = Visibility.Collapsed, Content = new FontIcon { Glyph = "\uE72B" } };

	public PageHeader()
	{
		IsTabStop = false;
		_title.Style = (Style)Application.Current.Resources["PageTitleStyle"];
		_back.Style = (Style)Application.Current.Resources["IconButtonStyle"];
		AutomationProperties.SetHeadingLevel(_title, AutomationHeadingLevel.Level1);
		AutomationProperties.SetName(_back, "Back");
		ToolTipService.SetToolTip(_back, "Back");
		_back.Click += (_, _) => PageMap.GoBack(FindPage()?.Frame);
		var row = new Grid { ColumnSpacing = 8 };
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		row.ColumnDefinitions.Add(new ColumnDefinition());
		Grid.SetColumn(_title, 1);
		row.Children.Add(_back);
		row.Children.Add(_title);
		_offline.Style = (Style)Application.Current.Resources["CaptionStyle"];
		Content = new StackPanel { Children = { row, _offline } };
		Loaded += (_, _) =>
		{
			var show = PageMap.HasParent(FindPage()?.GetType()) && Find<CompactView>() is not null;
			_back.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
			row.ColumnSpacing = show ? 8 : 0;
			if (NeedsHeadset)
			{
				App.Services.PhaseChanged -= OnPhase;
				App.Services.PhaseChanged += OnPhase;
				ShowState();
			}
		};
		Unloaded += (_, _) => App.Services.PhaseChanged -= OnPhase;
	}

	/// <summary>Says "Not connected" under the title, so greyed-out controls have a reason.</summary>
	public bool NeedsHeadset { get; set; }

	private void OnPhase(object? sender, EventArgs e) => App.Services.Ui.Post(ShowState);

	private void ShowState() => _offline.Visibility = App.Services.IsConnected ? Visibility.Collapsed : Visibility.Visible;

	public string Text
	{
		get => _title.Text;
		set => _title.Text = value;
	}

	private Page? FindPage() => Find<Page>();

	private T? Find<T>()
		where T : class
	{
		DependencyObject? at = this;
		while (at is not null and not T)
		{
			at = VisualTreeHelper.GetParent(at);
		}

		return at as T;
	}
}
