using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Momentum5.App.Services;
using Momentum5.App.ViewModels;

namespace Momentum5.App.Pages;

public sealed partial class DevicePage : Page
{
	public DevicePage()
	{
		Vm = new DeviceViewModel(App.Services);
		InitializeComponent();
		Unloaded += (_, _) => Vm.Dispose();
	}

	public DeviceViewModel Vm { get; }

	private async void Rename_Click(object sender, RoutedEventArgs e)
	{
		if (await Confirm.AskAsync(this, "Rename the headset?", $"{Vm.CurrentName} becomes {Vm.NameInput}. Other devices show the new name after they reconnect.", "Rename", harmless: true))
		{
			await Vm.RenameAsync();
		}
	}
}
