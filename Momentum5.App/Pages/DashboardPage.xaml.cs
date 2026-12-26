using Microsoft.UI.Xaml.Controls;
using Momentum5.App.ViewModels;

namespace Momentum5.App.Pages;

public sealed partial class DashboardPage : Page
{
	public DashboardPage()
	{
		Vm = new DashboardViewModel(App.Services);
		InitializeComponent();
		Unloaded += (_, _) => Vm.Dispose();
	}

	public DashboardViewModel Vm { get; }

	private void Home_OpenRequested(object? sender, string tag) => (App.MainShell as Shell.ShellWindow)?.NavigateTo(tag);
}
