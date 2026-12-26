using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Momentum5.App.Services;

namespace Momentum5.App.Controls;

public sealed partial class RestartRow : UserControl
{
	public RestartRow()
	{
		InitializeComponent();
		Loaded += (_, _) =>
		{
			App.Services.RestartNeededChanged += OnChanged;
			App.Services.Supervisor.StateChanged += OnSession;
			Update();
		};
		Unloaded += (_, _) =>
		{
			App.Services.RestartNeededChanged -= OnChanged;
			App.Services.Supervisor.StateChanged -= OnSession;
		};
	}

	private void OnChanged(object? sender, EventArgs e) => Update();

	private void OnSession(object? sender, Momentum5.Client.SessionState e) => App.Services.Ui.Post(Update);

	private void Update() => Visibility = App.Services.RestartNeeded ? Visibility.Visible : Visibility.Collapsed;

	private async void Restart_Click(object sender, RoutedEventArgs e)
	{
		if (await Confirm.AskAsync(this, "Restart the headset?", "Sound stops for a few seconds while it restarts.", "Restart"))
		{
			await App.Services.RestartHeadsetAsync();
		}
	}
}
