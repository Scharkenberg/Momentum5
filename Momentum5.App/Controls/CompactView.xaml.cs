using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Momentum5.App.Pages;
using Momentum5.App.ViewModels;

namespace Momentum5.App.Controls;

public sealed partial class CompactView : UserControl
{
	public const double PreferredWidth = 360;

	private static readonly Dictionary<string, Type> Pages = new()
	{
		["Sound"] = typeof(SoundPage),
		["Connections"] = typeof(ConnectionPage),
		["DeviceSettings"] = typeof(DeviceSettingsPage),
		["Settings"] = typeof(SettingsPage),
	};

	public CompactView()
	{
		Vm = new DashboardViewModel(App.Services);
		InitializeComponent();
		App.Services.ErrorRaised += OnError;
		HomeHost.SizeChanged += (_, _) => LayoutChanged?.Invoke(this, EventArgs.Empty);
	}

	public DashboardViewModel Vm { get; }

	public bool ShowOpenFull
	{
		get => OpenFullButton.Visibility == Visibility.Visible;
		set => OpenFullButton.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
	}

	public double HomeContentHeight => HomeHost.ActualHeight + HomeHost.Margin.Top + HomeHost.Margin.Bottom;

	public bool IsHome => HomeScroll.Visibility == Visibility.Visible;

	public event EventHandler? LayoutChanged;

	public event EventHandler? OpenFullRequested;

	public void Shutdown()
	{
		App.Services.ErrorRaised -= OnError;
		Vm.Dispose();
	}

	/// <summary>The full window's error bar is hidden while this view is shown.</summary>
	private void OnError(string message)
	{
		ErrorBar.Message = message;
		ErrorBar.IsOpen = true;
	}

	public Type CurrentPage => IsHome ? typeof(DashboardPage) : PageFrame.CurrentSourcePageType;

	public void Open(Type page)
	{
		var root = Shell.PageMap.Root(page);
		Home_OpenRequested(this, Pages.FirstOrDefault(p => p.Value == root).Key ?? "Home");
		if (!IsHome && PageFrame.CurrentSourcePageType != page)
		{
			PageFrame.Navigate(page, null, new SuppressNavigationTransitionInfo());
		}
	}

	public void CloseError() => ErrorBar.IsOpen = false;

	public bool GoBack() => PageFrame.Visibility == Visibility.Visible && Shell.PageMap.GoBack(PageFrame);

	public void Refresh() => _ = Vm.LoadConnectionsAsync();

	private void Rail_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		// SelectedIndex="0" fires this during InitializeComponent, before the named elements are assigned.
		if (HomeScroll is null || PageFrame is null || Rail.SelectedItem is not ListViewItem { Tag: string tag })
		{
			return;
		}

		ErrorBar.IsOpen = false;
		if (tag == "Home")
		{
			PageFrame.Visibility = Visibility.Collapsed;
			HomeScroll.Visibility = Visibility.Visible;
		}
		else if (Pages.TryGetValue(tag, out var page))
		{
			HomeScroll.Visibility = Visibility.Collapsed;
			PageFrame.Visibility = Visibility.Visible;
			PageFrame.Navigate(page, null, new SuppressNavigationTransitionInfo());
		}
	}

	/// <summary>Clicking the selected section again returns to its first page.</summary>
	private void Rail_ItemClick(object sender, ItemClickEventArgs e)
	{
		if (PageFrame.Visibility == Visibility.Visible && Rail.SelectedItem is ListViewItem { Tag: string tag } item
			&& ReferenceEquals(e.ClickedItem, item.Content) && Pages.TryGetValue(tag, out var page) && PageFrame.CurrentSourcePageType != page)
		{
			PageFrame.Navigate(page, null, new SuppressNavigationTransitionInfo());
		}
	}

	private void Home_OpenRequested(object? sender, string tag)
	{
		foreach (var item in Rail.Items)
		{
			if (item is ListViewItem { Tag: string t } && t == tag)
			{
				Rail.SelectedItem = item;
			}
		}
	}

	private void OpenFull_Click(object sender, RoutedEventArgs e) => OpenFullRequested?.Invoke(this, EventArgs.Empty);
}
