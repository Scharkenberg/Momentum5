using Momentum5.Core.Settings;
using Momentum5.Protocol;
using Momentum5.Protocol.Bindings;

namespace Momentum5.Client;

public sealed class SafetyGate(Func<bool>? lowLatency = null, Func<bool>? developer = null)
{
	private const ushort LowLatency = 0x0817;

	public bool Developer => developer?.Invoke() == true;

	/// <summary>Why the command may not be sent, or null.</summary>
	/// <param name="probe">A read of a command nobody knows (developer mode only).</param>
	public string? Refuse(GaiaVendor vendor, ushort command, bool probe, TrustTier trust, ReadOnlySpan<byte> payload)
	{
		var cmd = GaiaWord.AsCommand(command);
		if (vendor == GaiaVendor.Sennheiser && cmd == LowLatency)
		{
			// Suspected of a battery drain that survived power cycles on 6.21.5. Turning it off is always allowed.
			return payload is [0] || (lowLatency?.Invoke() == true && (Developer || trust >= TrustTier.Compatible)) ? null : "Low latency isn't allowed in the settings.";
		}

		return GaiaCatalog.SafetyOf(vendor, command) switch
		{
			SafetyClass.Read => null,
			SafetyClass.Write or SafetyClass.Gated => MayWrite(vendor, cmd, trust) ? null : "This firmware isn't recognised, so its settings can't be changed.",
			SafetyClass.Unknown when probe && Developer => null,
			SafetyClass.Unknown => "Unknown commands can only be read, in developer mode.",
			_ => "This command is blocked.",
		};
	}

	private bool MayWrite(GaiaVendor vendor, ushort cmd, TrustTier trust)
	{
		var setters = GaiaCatalog.Lookup(vendor, cmd)?.Bindings.Where(b => b.SetCmd is { } s && GaiaWord.AsCommand(s) == cmd).ToList();
		return setters is { Count: > 0 }
			? setters.Exists(b => M5Profile.Allows(b, trust, Developer))
			: Developer || trust >= (GaiaCatalog.SafetyOf(vendor, cmd) == SafetyClass.Gated ? TrustTier.Verified : TrustTier.Compatible);
	}
}
