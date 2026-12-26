using System.Globalization;
using System.Runtime.InteropServices;

namespace Momentum5.Transport.Rfcomm;

/// <summary>The battery level Windows gets over the hands-free profile. After a disconnect it keeps the last value.</summary>
public static partial class WindowsBattery
{
	private const string HandsFree = @"BTHENUM\{0000111E-0000-1000-8000-00805F9B34FB}";
	private const uint Present = 0x100;
	private const uint ByEnumerator = 0x1;
	private static readonly DevPropKey BatteryLevel = new(new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), 2);

	public static int? Read(ulong address)
	{
		if (CM_Get_Device_ID_List_SizeW(out var length, "BTHENUM", ByEnumerator | Present) != 0)
		{
			return null;
		}

		var ids = new char[length];
		if (CM_Get_Device_ID_ListW("BTHENUM", ids, length, ByEnumerator | Present) != 0)
		{
			return null;
		}

		var mac = address.ToString("X12", CultureInfo.InvariantCulture);
		var node = new string(ids).Split('\0').FirstOrDefault(id =>
			id.StartsWith(HandsFree, StringComparison.OrdinalIgnoreCase) && id.Contains(mac, StringComparison.OrdinalIgnoreCase));
		uint size = 1;
		return node is not null
			&& CM_Locate_DevNodeW(out var device, node, 0) == 0
			&& CM_Get_DevNode_PropertyW(device, BatteryLevel, out _, out var percent, ref size, 0) == 0
			&& percent <= 100 ? percent : null;
	}

	[StructLayout(LayoutKind.Sequential)]
	private readonly struct DevPropKey(Guid category, uint id)
	{
		public readonly Guid Category = category;
		public readonly uint Id = id;
	}

	[LibraryImport("cfgmgr32.dll", StringMarshalling = StringMarshalling.Utf16)]
	private static partial int CM_Get_Device_ID_List_SizeW(out uint length, string filter, uint flags);

	[LibraryImport("cfgmgr32.dll", StringMarshalling = StringMarshalling.Utf16)]
	private static partial int CM_Get_Device_ID_ListW(string filter, [Out] char[] buffer, uint length, uint flags);

	[LibraryImport("cfgmgr32.dll", StringMarshalling = StringMarshalling.Utf16)]
	private static partial int CM_Locate_DevNodeW(out uint device, string id, uint flags);

	[LibraryImport("cfgmgr32.dll")]
	private static partial int CM_Get_DevNode_PropertyW(uint device, in DevPropKey key, out uint type, out byte value, ref uint size, uint flags);
}
