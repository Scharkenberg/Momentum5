using Momentum5.Core.Settings;
using Momentum5.Protocol;

namespace Momentum5.Client;

public sealed class SessionContext
{
	private volatile TrustTier _trust;

	public TrustTier Trust
	{
		get => _trust;
		set => _trust = value;
	}
}

public sealed class ActiveSession(CommandPipeline pipeline, NotificationHub hub, SessionInfo info)
{
	public CommandPipeline Pipeline { get; } = pipeline;

	public NotificationHub Hub { get; } = hub;

	public SessionInfo Info { get; } = info;
}

public interface IActiveSessionProvider
{
	ActiveSession? Current { get; }
}
