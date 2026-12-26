using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Momentum5.App.ViewModels;

namespace Momentum5.App.Pages;

public sealed partial class SoundCheckPage : Page
{
	public SoundCheckPage()
	{
		Vm = new SoundCheckViewModel(App.Services);
		InitializeComponent();
		Unloaded += (_, _) => Vm.Dispose();
	}

	public SoundCheckViewModel Vm { get; }
}
