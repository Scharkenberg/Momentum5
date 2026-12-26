using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.ApplicationModel;

namespace Momentum5.App.Services;

internal static partial class Autostart
{
	private const int NoPackage = 15700;

	public static bool Available
	{
		get
		{
			var length = 0;
			return GetCurrentPackageFullName(ref length, 0) != NoPackage;
		}
	}

	public static async Task<StartupTaskState> GetAsync() => (await StartupTask.GetAsync("Momentum5")).State;

	public static async Task<StartupTaskState> SetAsync(bool on)
	{
		var task = await StartupTask.GetAsync("Momentum5");
		if (on)
		{
			return await task.RequestEnableAsync();
		}

		task.Disable();
		return task.State;
	}

	[LibraryImport("kernel32.dll")]
	private static partial int GetCurrentPackageFullName(ref int length, nint name);
}
