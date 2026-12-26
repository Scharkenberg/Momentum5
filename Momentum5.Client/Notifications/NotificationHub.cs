using Momentum5.Protocol;

namespace Momentum5.Client;

public sealed class NotificationHub
{
	private readonly CommandPipeline _pipeline;
	private readonly Action<string>? _log;
	private readonly List<RegistrationEntry> _registered = [];

	public NotificationHub(CommandPipeline pipeline, Action<string>? log = null)
	{
		_pipeline = pipeline;
		_log = log;
		_pipeline.Unsolicited += OnUnsolicited;
	}

	public event EventHandler<SettingNotification>? SettingChanged;

	public event EventHandler<UnknownNotification>? UnknownReceived;

	public IReadOnlyList<RegistrationEntry> Registered => _registered;

	public async Task RegisterAsync(CancellationToken ct)
	{
		foreach (var entry in Registration.OfficialColdStart)
		{
			await TryRegisterAsync(entry, ct).ConfigureAwait(false);
		}
	}

	public void Detach()
	{
		_pipeline.Unsolicited -= OnUnsolicited;
		_registered.Clear();
	}

	private async Task TryRegisterAsync(RegistrationEntry entry, CancellationToken ct)
	{
		try
		{
			await _pipeline.ExecuteAsync(
				entry.Vendor, Registration.RegisterCommand, new byte[] { entry.Feature }, null, ct).ConfigureAwait(false);
			_registered.Add(entry);
		}
		catch (GaiaProtocolException ex)
		{
			_log?.Invoke($"Registration {entry.Vendor}:{entry.Feature:X2} rejected: {ex.Message}");
		}
		catch (TimeoutException ex)
		{
			_log?.Invoke($"Registration {entry.Vendor}:{entry.Feature:X2} timed out: {ex.Message}");
		}
	}

	private void OnUnsolicited(object? sender, GaiaFrame frame)
	{
		if (GaiaWord.Kind(frame.Command) != GaiaMessageKind.Notification)
		{
			UnknownReceived?.Invoke(this, new UnknownNotification(frame.Vendor, frame.Command, frame.Payload));
			return;
		}

		foreach (var notification in NotificationMap.Decode(frame))
		{
			switch (notification)
			{
				case SettingNotification setting:
					SettingChanged?.Invoke(this, setting);
					break;
				case UnknownNotification unknown:
					UnknownReceived?.Invoke(this, unknown);
					break;
			}
		}
	}
}
