using System;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Momentum5.App.Services;

public static class Confirm
{
	public static async Task<bool> AskAsync(FrameworkElement owner, string title, string text, string action, bool harmless = false)
	{
		var dialog = new ContentDialog
		{
			XamlRoot = owner.XamlRoot,
			RequestedTheme = owner.ActualTheme,
			Title = title,
			Content = text,
			PrimaryButtonText = action,
			CloseButtonText = "Cancel",
			DefaultButton = harmless ? ContentDialogButton.Primary : ContentDialogButton.Close,
		};
		return await dialog.ShowAsync() == ContentDialogResult.Primary;
	}
}
