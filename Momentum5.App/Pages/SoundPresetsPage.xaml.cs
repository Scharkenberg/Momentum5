using System;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Momentum5.App.Services;
using Momentum5.App.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Momentum5.App.Pages;

public sealed partial class SoundPresetsPage : Page
{
	public SoundPresetsPage()
	{
		Vm = new PresetsViewModel(App.Services);
		InitializeComponent();
	}

	public PresetsViewModel Vm { get; }

	private async void Rename_Click(object sender, RoutedEventArgs e)
	{
		if (Vm.Selected is not { } item)
		{
			return;
		}

		var box = new TextBox { Text = item.Name, MaxLength = 60, SelectionStart = item.Name.Length };
		Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, "New name");
		var dialog = new ContentDialog
		{
			XamlRoot = XamlRoot,
			RequestedTheme = ActualTheme,
			Title = "Rename preset",
			Content = box,
			PrimaryButtonText = "Rename",
			CloseButtonText = "Cancel",
			DefaultButton = ContentDialogButton.Primary,
		};
		if (await dialog.ShowAsync() == ContentDialogResult.Primary)
		{
			Vm.Rename(box.Text);
		}
	}

	private async void Delete_Click(object sender, RoutedEventArgs e)
	{
		// A built-in preset is only hidden, so there is nothing to confirm.
		if (Vm.Selected is { } item && (item.BuiltIn || await Confirm.AskAsync(this, $"Delete {item.Name}?", "You can't undo this.", "Delete")))
		{
			Vm.Delete();
		}
	}

	private static nint WindowHandle() => WindowNative.GetWindowHandle(App.MainShell);

	private async void ExportFile_Click(object sender, RoutedEventArgs e) => await ExportAsync(all: false);

	private async void ExportAll_Click(object sender, RoutedEventArgs e) => await ExportAsync(all: true);

	private async Task ExportAsync(bool all)
	{
		var picker = new FileSavePicker { SuggestedFileName = "momentum5-presets" };
		picker.FileTypeChoices.Add("JSON", [".json"]);
		InitializeWithWindow.Initialize(picker, WindowHandle());
		var file = await picker.PickSaveFileAsync();
		if (file is not null)
		{
			await FileIO.WriteTextAsync(file, Vm.ExportJson(all));
		}
	}

	private async void ImportFile_Click(object sender, RoutedEventArgs e)
	{
		var picker = new FileOpenPicker();
		picker.FileTypeFilter.Add(".json");
		InitializeWithWindow.Initialize(picker, WindowHandle());
		var file = await picker.PickSingleFileAsync();
		if (file is not null)
		{
			Vm.Import(await FileIO.ReadTextAsync(file));
		}
	}

	private void CopyJson_Click(object sender, RoutedEventArgs e)
	{
		var data = new DataPackage();
		data.SetText(Vm.ExportJson());
		Clipboard.SetContent(data);
	}

	private async void PasteJson_Click(object sender, RoutedEventArgs e)
	{
		var content = Clipboard.GetContent();
		if (content.Contains(StandardDataFormats.Text))
		{
			Vm.Import(await content.GetTextAsync());
		}
	}
}
