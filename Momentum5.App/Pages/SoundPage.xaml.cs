using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Momentum5.App.ViewModels;

namespace Momentum5.App.Pages;

public sealed partial class SoundPage : Page
{
	public SoundPage()
	{
		Vm = new SoundViewModel(App.Services);
		Spatial = new SpatialViewModel(App.Services);
		InitializeComponent();
		Loaded += (_, _) => XamlRoot.Changed += OnRoot;
		Unloaded += (_, _) =>
		{
			if (XamlRoot is { } root)
			{
				root.Changed -= OnRoot;
			}

			Vm.Dispose();
			Spatial.Dispose();
		};
	}

	private void OnRoot(XamlRoot sender, XamlRootChangedEventArgs args) => Spatial.OnScreen = sender.IsHostVisible;

	public SoundViewModel Vm { get; }

	public SpatialViewModel Spatial { get; }

	private void Check_Click(object sender, RoutedEventArgs e) => Frame.Navigate(typeof(SoundCheckPage));

	private void Personal_Click(object sender, RoutedEventArgs e) => Frame.Navigate(typeof(PersonalSoundPage));

	private void Presets_Click(object sender, RoutedEventArgs e) => Frame.Navigate(typeof(SoundPresetsPage));
}
