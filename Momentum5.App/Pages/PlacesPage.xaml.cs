using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Momentum5.App.Services;
using Momentum5.App.ViewModels;

namespace Momentum5.App.Pages;

public sealed partial class PlacesPage : Page
{
	public PlacesPage()
	{
		Vm = new SettingsViewModel(App.Services);
		InitializeComponent();
		Unloaded += (_, _) => Vm.Dispose();
	}

	public SettingsViewModel Vm { get; }

	public Visibility Not(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

	private void Edit_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: ZoneRow row })
		{
			Vm.EditZone(row);
		}
	}

	private async void Remove_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: ZoneRow row } && await Confirm.AskAsync(this, $"Remove {row.Title}?", "Its location and sound settings are deleted.", "Remove"))
		{
			Vm.RemoveZoneCommand.Execute(row);
		}
	}
}
