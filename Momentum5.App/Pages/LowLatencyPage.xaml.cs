using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Momentum5.App.Services;
using Momentum5.App.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace Momentum5.App.Pages;

public sealed partial class LowLatencyPage : Page
{
	private readonly DelayTest _test = new();

	public LowLatencyPage()
	{
		Vm = new LowLatencyViewModel(App.Services);
		InitializeComponent();
		Loaded += (_, _) => XamlRoot.Changed += OnRoot;
		Unloaded += (_, _) =>
		{
			if (XamlRoot is { } root)
			{
				root.Changed -= OnRoot;
			}

			StopTest();
			Vm.Dispose();
		};
	}

	private void OnRoot(XamlRoot sender, XamlRootChangedEventArgs args)
	{
		if (!sender.IsHostVisible && _test.IsRunning)
		{
			StopTest();
		}
	}

	public LowLatencyViewModel Vm { get; }

	public Visibility Empty(bool any) => any ? Visibility.Collapsed : Visibility.Visible;

	private async void Allow_Toggled(object sender, RoutedEventArgs e)
	{
		var allow = AllowSwitch.IsOn;
		if (allow == Vm.Allowed)
		{
			return;
		}

		if (allow && !await Confirm.AskAsync(this, "Allow low latency?", "The first try, with firmware 6.21.5, may have drained the battery. You can turn this off again at any time.", "Allow"))
		{
			AllowSwitch.IsOn = false;
			return;
		}

		await Vm.AllowAsync(allow);
	}

	private void Run_Click(object sender, RoutedEventArgs e)
	{
		if (_test.IsRunning)
		{
			StopTest();
		}
		else if (_test.Start())
		{
			CompositionTarget.Rendering += OnFrame;
			RunButton.Content = "Stop";
		}
		else
		{
			App.Services.ReportError("Windows couldn't play the test sound.");
		}
	}

	private void StopTest()
	{
		CompositionTarget.Rendering -= OnFrame;
		_test.Stop();
		Light.Opacity = 0;
		RunButton.Content = "Start";
	}

	private void OnFrame(object? sender, object e) => Light.Opacity = _test.IsLit(Vm.Delay) ? 1 : 0;

	private void SaveDelay_Click(object sender, RoutedEventArgs e) => Vm.SaveDelay();

	private void Copy_Click(object sender, RoutedEventArgs e)
	{
		var data = new DataPackage();
		data.SetText(Vm.AllText());
		Clipboard.SetContent(data);
	}

	private async void Folder_Click(object sender, RoutedEventArgs e) => await Launcher.LaunchFolderPathAsync(App.Services.FrameLogDirectory);
}
