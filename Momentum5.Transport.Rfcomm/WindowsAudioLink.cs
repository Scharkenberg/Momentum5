using System.Runtime.InteropServices;

namespace Momentum5.Transport.Rfcomm;

/// <summary>
/// Windows has no public "disconnect" call for a classic Bluetooth device. The documented way to drop the audio link is to disable its
/// profiles (A2DP, HFP, HSP, AVRCP) with <c>BluetoothSetServiceState</c>; enabling them again reconnects it. Checked on the headset on 2026-12-25.
/// </summary>
public static class WindowsAudioLink
{
	private static readonly Guid[] Services =
	[
		new("0000110B-0000-1000-8000-00805F9B34FB"), // A2DP sink
		new("0000111E-0000-1000-8000-00805F9B34FB"), // Hands-free
		new("00001108-0000-1000-8000-00805F9B34FB"), // Headset
		new("0000110E-0000-1000-8000-00805F9B34FB"), // AVRCP
		new("0000110C-0000-1000-8000-00805F9B34FB"), // AVRCP target
	];

	/// <summary>Windows takes 3 to 4 s per profile, so they run side by side. False when Windows refused; <paramref name="detail"/> lists the Win32 codes.</summary>
	public static bool SetEnabled(ulong address, bool enabled, out string detail)
	{
		var info = Find(address, out var lookup);
		if (lookup != 0)
		{
			detail = $"BluetoothGetDeviceInfo failed (error {lookup}); the device is not known to Windows.";
			return false;
		}

		var installed = Installed(info) ?? [];
		var todo = Services.Where(s => installed.Contains(s) != enabled).ToArray();
		var codes = new uint[todo.Length];
		Parallel.For(0, todo.Length, i =>
		{
			var (device, service) = (info, todo[i]);
			codes[i] = BluetoothSetServiceState(IntPtr.Zero, ref device, ref service, enabled ? 1u : 0u);
		});
		detail = string.Join(' ', todo.Select((s, i) => $"{ShortId(s)}={codes[i]}"));
		return codes.All(c => c is 0 or AlreadySo or NotOffered) && (!enabled || installed.Contains(Services[0]) || codes[Array.IndexOf(todo, Services[0])] != NotOffered);
	}

	/// <summary>True when Windows uses the device for music (A2DP), or can't tell. Reads only; doesn't contact the device.</summary>
	public static bool IsEnabled(ulong address)
	{
		var info = Find(address, out var lookup);
		return lookup != 0 || Installed(info)?.Contains(Services[0]) != false;
	}

	private const uint AlreadySo = 87;
	private const uint NotOffered = 1060;

	private static BluetoothDeviceInfo Find(ulong address, out uint error)
	{
		var info = new BluetoothDeviceInfo { Size = (uint)Marshal.SizeOf<BluetoothDeviceInfo>(), Address = address, Name = string.Empty };
		error = BluetoothGetDeviceInfo(IntPtr.Zero, ref info);
		return info;
	}

	private static Guid[]? Installed(BluetoothDeviceInfo info)
	{
		var found = new Guid[64];
		var count = (uint)found.Length;
		return BluetoothEnumerateInstalledServices(IntPtr.Zero, ref info, ref count, found) == 0 ? found[..(int)Math.Min(count, 64)] : null;
	}

	private static string ShortId(Guid g) => g.ToString("N").Substring(4, 4).ToUpperInvariant();

	[DllImport("bthprops.cpl", SetLastError = true)]
	private static extern uint BluetoothGetDeviceInfo(IntPtr hRadio, ref BluetoothDeviceInfo info);

	[DllImport("bthprops.cpl", SetLastError = true)]
	private static extern uint BluetoothEnumerateInstalledServices(IntPtr hRadio, ref BluetoothDeviceInfo info, ref uint count, [Out] Guid[] services);

	[DllImport("bthprops.cpl", SetLastError = true)]
	private static extern uint BluetoothSetServiceState(IntPtr hRadio, ref BluetoothDeviceInfo info, ref Guid service, uint flags);

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct BluetoothDeviceInfo
	{
		public uint Size;
		public ulong Address;
		public uint ClassOfDevice;
		public int Connected;
		public int Remembered;
		public int Authenticated;
		public SystemTime LastSeen;
		public SystemTime LastUsed;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)]
		public string Name;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct SystemTime
	{
		public ushort Year;
		public ushort Month;
		public ushort DayOfWeek;
		public ushort Day;
		public ushort Hour;
		public ushort Minute;
		public ushort Second;
		public ushort Milliseconds;
	}
}
