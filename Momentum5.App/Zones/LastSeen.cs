using System;
using System.Threading.Tasks;
using Momentum5.App.Services;
using Momentum5.Client;

namespace Momentum5.App.Zones;

/// <summary>Remembers when the headset was last connected, and where if places are turned on (the PC's version of "find headphones").</summary>
public sealed partial class LastSeen : IDisposable
{
	private readonly AppServices _services;
	private readonly ZoneService _zones;
	private bool _connected;

	public LastSeen(AppServices services, ZoneService zones)
	{
		_services = services;
		_zones = zones;
		services.Supervisor.StateChanged += OnState;
	}

	private void OnState(object? sender, SessionState state) => _services.Ui.Post(() =>
	{
		var connected = state.Phase is SessionPhase.Ready or SessionPhase.ReadOnly;
		if (connected != _connected)
		{
			_connected = connected;
			_ = RecordAsync();
		}
	});

	private async Task RecordAsync()
	{
		_services.UpdateSettings(s => s with { LastSeen = new LastSeenAt(DateTimeOffset.UtcNow, null, null) });
		if (_services.Current.ZonesEnabled && await _zones.CurrentPositionAsync().ConfigureAwait(true) is { } p)
		{
			_services.UpdateSettings(s => s with { LastSeen = s.LastSeen! with { Latitude = p.Latitude, Longitude = p.Longitude } });
		}
	}

	public void Dispose() => _services.Supervisor.StateChanged -= OnState;
}
