using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Momentum5.App.ViewModels;

namespace Momentum5.App.Controls;

public sealed partial class HomeView : UserControl
{
	public static readonly DependencyProperty VmProperty = DependencyProperty.Register(nameof(Vm), typeof(DashboardViewModel), typeof(HomeView), new PropertyMetadata(null));

	public HomeView() => InitializeComponent();

	public DashboardViewModel Vm
	{
		get => (DashboardViewModel)GetValue(VmProperty);
		set => SetValue(VmProperty, value);
	}

	public event EventHandler<string>? OpenRequested;

	private void Open_Click(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { Tag: string tag })
		{
			OpenRequested?.Invoke(this, tag);
		}
	}

	private void AutoOff_Close(InfoBar sender, object args) => Vm.DismissAutoOff();

	private void Connect_Click(object sender, RoutedEventArgs e) => App.Services.ToggleConnection();
}
