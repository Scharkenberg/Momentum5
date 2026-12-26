using Momentum5.Protocol;

namespace Momentum5.Client;

public interface IFrameTap
{
	void Record(FrameDirection direction, string transportId, GaiaFrame frame);
}

public sealed class NullFrameTap : IFrameTap
{
	private NullFrameTap()
	{
	}

	public static NullFrameTap Instance { get; } = new();

	public void Record(FrameDirection direction, string transportId, GaiaFrame frame)
	{
	}
}
