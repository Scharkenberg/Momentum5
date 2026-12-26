using System.Globalization;
using Momentum5.Core.Settings;

namespace Momentum5.Client;

/// <summary>Connection state and battery changes, so a battery problem can be traced later.</summary>
public sealed class ConnectionLog(string source, string? directory = null)
{
	private string _battery = string.Empty;

	public void Attach(ConnectionSupervisor supervisor, HeadsetStateStore store)
	{
		supervisor.StateChanged += (_, s) => Write($"state {s.Phase} attempt={s.Attempt} {s.Detail}");
		store.Changed += (_, snapshot) => OnSnapshot(snapshot);
	}

	private void OnSnapshot(HeadsetSnapshot s)
	{
		if (!s.TryGet(Keys.BatteryPercent, out var percent))
		{
			_battery = string.Empty;
			return;
		}

		var charging = s.TryGet(Keys.ChargingState, out var c) ? c.ToString() : "?";
		var autoOff = s.TryGet(Keys.AutoOff, out var a) ? a.ToString() : "?";
		var line = string.Create(CultureInfo.InvariantCulture, $"battery {percent}% charging={charging} autoOff={autoOff}");
		if (line != _battery)
		{
			_battery = line;
			Write(line);
		}
	}

	private void Write(string message) =>
		LogFile.Append("connection.log", string.Create(CultureInfo.InvariantCulture, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} [{source}] {message.TrimEnd()}"), directory);
}
