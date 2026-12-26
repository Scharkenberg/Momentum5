using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Momentum5.App.ViewModels;

namespace Momentum5.App.Pages;

public sealed partial class SettingsPage : Page
{
	public SettingsPage()
	{
		Vm = new SettingsViewModel(App.Services);
		InitializeComponent();
		Unloaded += (_, _) => Vm.Dispose();
	}

	public SettingsViewModel Vm { get; }

	public Visibility Unlocked(bool unlocked) => unlocked ? Visibility.Visible : Visibility.Collapsed;

	private void Diagnostics_Click(object sender, RoutedEventArgs e) => Frame.Navigate(typeof(DiagnosticsPage));

	private void Advanced_Click(object sender, RoutedEventArgs e) => Frame.Navigate(typeof(AdvancedPage));

	private void Places_Click(object sender, RoutedEventArgs e) => Frame.Navigate(typeof(PlacesPage));
}
