using System;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Momentum5.App.ViewModels;
using Windows.ApplicationModel.DataTransfer;

namespace Momentum5.App.Pages;

public sealed partial class AdvancedPage : Page
{
	public AdvancedPage()
	{
		InitializeComponent();
		Unloaded += (_, _) => Vm.Dispose();
	}

	public AdvancedViewModel Vm { get; } = new(App.Services);

	private void CopyLog_Click(object sender, RoutedEventArgs e)
	{
		var package = new DataPackage();
		package.SetText(string.Join(Environment.NewLine, Vm.Log.Reverse()));
		Clipboard.SetContent(package);
	}
}
