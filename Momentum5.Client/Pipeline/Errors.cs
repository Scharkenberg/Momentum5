namespace Momentum5.Client;

public sealed class SafetyDeniedException(string reason) : Exception(reason);

public sealed class UnsupportedDeviceException(string model) : Exception($"Unsupported device '{model}'.")
{
	public string Model { get; } = model;
}

public sealed class NotConnectedException() : InvalidOperationException("No active headset session.");

public sealed class GaiaDecodeException(string setting, string payloadHex)
	: Exception($"Could not decode {setting} from payload [{payloadHex}].")
{
	public string Setting { get; } = setting;
}
