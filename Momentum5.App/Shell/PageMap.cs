using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Momentum5.App.Pages;

namespace Momentum5.App.Shell;

/// <summary>Pages reached from another page, and where Back leads. Shared by the full window, the compact window and the tray panel.</summary>
internal static class PageMap
{
	private static readonly Dictionary<Type, Type> Parents = new()
	{
		[typeof(SoundPresetsPage)] = typeof(SoundPage),
		[typeof(SoundCheckPage)] = typeof(SoundPage),
		[typeof(PersonalSoundPage)] = typeof(SoundPage),
		[typeof(DevicePage)] = typeof(DeviceSettingsPage),
		[typeof(LowLatencyPage)] = typeof(DeviceSettingsPage),
		[typeof(PlacesPage)] = typeof(SettingsPage),
		[typeof(DiagnosticsPage)] = typeof(SettingsPage),
		[typeof(AdvancedPage)] = typeof(SettingsPage),
		[typeof(TracePage)] = typeof(DiagnosticsPage),
		[typeof(AdvertsPage)] = typeof(DiagnosticsPage),
		[typeof(GattLabPage)] = typeof(DiagnosticsPage),
	};

	public static bool HasParent(Type? page) => page is not null && Parents.ContainsKey(page);

	public static Type Root(Type page)
	{
		while (Parents.TryGetValue(page, out var parent))
		{
			page = parent;
		}

		return page;
	}

	public static bool GoBack(Frame? frame)
	{
		if (frame?.CurrentSourcePageType is not { } page || !Parents.TryGetValue(page, out var parent))
		{
			return false;
		}

		frame.Navigate(parent, null, new SuppressNavigationTransitionInfo());
		return true;
	}
}
