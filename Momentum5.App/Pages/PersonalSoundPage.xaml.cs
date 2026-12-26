using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Momentum5.App.Services;
using Momentum5.App.ViewModels;

namespace Momentum5.App.Pages;

public sealed partial class PersonalSoundPage : Page
{
	public PersonalSoundPage()
	{
		Vm = new PersonalSoundViewModel(App.Services);
		InitializeComponent();
		Unloaded += (_, _) => Vm.Dispose();
	}

	public PersonalSoundViewModel Vm { get; }

	private async void Restore_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: SavedProfileRow row }
			&& await Confirm.AskAsync(this, "Restore this profile?", "It replaces the personal profile on the headset. Save a copy of the current one first if you want to keep it.", "Restore"))
		{
			await Vm.RestoreAsync(row);
		}
	}

	private async void Delete_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: SavedProfileRow row } && await Confirm.AskAsync(this, "Delete this copy?", "The profile on the headset stays as it is.", "Delete"))
		{
			Vm.Delete(row);
		}
	}
}
