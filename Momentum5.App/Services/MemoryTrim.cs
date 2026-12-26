using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.UI.Windowing;

namespace Momentum5.App.Services;

internal static partial class MemoryTrim
{
	public static async void WhenHidden(AppWindow window)
	{
		await Task.Delay(3000);
		if (window.IsVisible)
		{
			return;
		}

		GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
		GC.WaitForPendingFinalizers();
		SetProcessWorkingSetSize(GetCurrentProcess(), -1, -1);
	}

	[LibraryImport("kernel32.dll")]
	private static partial nint GetCurrentProcess();

	[LibraryImport("kernel32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool SetProcessWorkingSetSize(nint process, nint minimum, nint maximum);
}
