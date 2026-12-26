using Microsoft.UI.Xaml;

namespace Momentum5.App.Services;

public static class UiFn
{
	/// <summary>A Windows contrast theme is on, so only system colours may be used.</summary>
	public static bool HighContrast => new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast;

	public static double Dim(bool enabled) => enabled || HighContrast ? 1.0 : 0.4;

	/// <summary>A slider can't be empty, so it is hidden while the headset has not reported its value.</summary>
	public static Visibility Known(bool available) => available ? Visibility.Visible : Visibility.Collapsed;

	public static Visibility Vis(string? text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
}
