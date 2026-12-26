using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Momentum5.App.Services;
using Momentum5.App.ViewModels;

namespace Momentum5.App.Pages;

public sealed partial class ConnectionPage : Page
{
	public ConnectionPage()
	{
		Vm = new ConnectionViewModel(App.Services);
		Multi = new MultipointViewModel(App.Services);
		InitializeComponent();
		Unloaded += (_, _) =>
		{
			Vm.Dispose();
			Multi.Dispose();
		};
		_ = Multi.RefreshAsync();
	}

	public ConnectionViewModel Vm { get; }

	public MultipointViewModel Multi { get; }

	public Visibility DevMode { get; } = App.Services.Current.DevModeUnlocked ? Visibility.Visible : Visibility.Collapsed;

	private async void Forget_Click(object sender, RoutedEventArgs e)
	{
		if (await Confirm.AskAsync(this, "Forget this headset?", "The app stops connecting to it. Windows keeps the pairing.", "Forget"))
		{
			Vm.ForgetCommand.Execute(null);
		}
	}

	private async void Link_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: SlotItem item })
		{
			await Multi.ToggleAsync(item);
		}
	}

	private async void ForgetDevice_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: SlotItem item }
			&& await Confirm.AskAsync(this, $"Forget {item.Title}?", "The headset disconnects it and removes the pairing. To use it again, pair it again.", "Forget"))
		{
			await Multi.ForgetAsync(item);
		}
	}

	public Microsoft.UI.Xaml.Visibility Not(bool value) => value ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;
}
