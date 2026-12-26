using Momentum5.Client;
using Momentum5.Core.Domain;
using Momentum5.Core.Settings;
using Momentum5.Protocol;

namespace Momentum5.Tests;

public class SafetyTests
{
	[Theory]
	[InlineData(6, 21, 5, TrustTier.Verified)]
	[InlineData(6, 21, 6, TrustTier.Compatible)]
	[InlineData(6, 21, 40, TrustTier.Compatible)]
	[InlineData(6, 22, 0, TrustTier.Unknown)]
	[InlineData(6, 21, 4, TrustTier.Unknown)]
	[InlineData(7, 21, 5, TrustTier.Unknown)]
	public void FirmwareTiers(int major, int minor, int patch, TrustTier expected)
	{
		var d = M5Profile.Evaluate("M5AEBT Black", new FirmwareVersion(major, minor, patch));
		Assert.True(d.Supported);
		Assert.Equal(expected, d.Trust);
	}

	[Theory]
	[InlineData("M5AEBT Black", true)]
	[InlineData("M5AEBT", true)]
	[InlineData("M4AEBT", false)]
	[InlineData("m5aebt", false)]
	[InlineData("", false)]
	public void ModelGate(string model, bool supported) =>
		Assert.Equal(supported, M5Profile.Evaluate(model, new FirmwareVersion(6, 21, 5)).Supported);

	[Fact]
	public void AllowsFollowsSafetyAndTrust()
	{
		var read = Support.Of(Keys.Model);
		var write = Support.Of(Keys.AncLevel);
		var gated = Support.Of(Keys.LowLatency);
		Assert.True(M5Profile.Allows(read, TrustTier.Unknown));
		Assert.False(M5Profile.Allows(write, TrustTier.Unknown));
		Assert.True(M5Profile.Allows(write, TrustTier.Unknown, devMode: true));
		Assert.True(M5Profile.Allows(write, TrustTier.Compatible));
		Assert.False(M5Profile.Allows(gated, TrustTier.Compatible));
		Assert.True(M5Profile.Allows(gated, TrustTier.Compatible, devMode: true));
		Assert.True(M5Profile.Allows(gated, TrustTier.Verified));
	}

	[Theory]
	[InlineData(GaiaVendor.Sennheiser, 0x0607)]
	[InlineData(GaiaVendor.Sennheiser, 0x0613)]
	[InlineData(GaiaVendor.Sennheiser, 0x0685)]
	[InlineData(GaiaVendor.Sennheiser, 0x0200)]
	[InlineData(GaiaVendor.Sennheiser, 0x0201)]
	[InlineData(GaiaVendor.Sennheiser, 0x1604)]
	[InlineData(GaiaVendor.Qualcomm, 0x0009)]
	[InlineData(GaiaVendor.Qualcomm, 0x000A)]
	[InlineData(GaiaVendor.Qualcomm, 0x000D)]
	[InlineData(GaiaVendor.Qualcomm, 0x0803)]
	[InlineData(GaiaVendor.Qualcomm, 0x0804)]
	[InlineData(GaiaVendor.Qualcomm, 0x0601)]
	public void BlockedCommandsAreBlocked(GaiaVendor vendor, int command) =>
		Assert.Equal(SafetyClass.Blocked, GaiaCatalog.SafetyOf(vendor, (ushort)command));

	[Theory]
	[InlineData(GaiaVendor.Sennheiser, 0x1206, SafetyClass.Read)]
	[InlineData(GaiaVendor.Sennheiser, 0x1A00, SafetyClass.Write)]
	[InlineData(GaiaVendor.Sennheiser, 0x1A01, SafetyClass.Read)]
	[InlineData(GaiaVendor.Sennheiser, 0x0817, SafetyClass.Gated)]
	[InlineData(GaiaVendor.Sennheiser, 0x1402, SafetyClass.Gated)]
	[InlineData(GaiaVendor.Sennheiser, 0x1403, SafetyClass.Dangerous)]
	[InlineData(GaiaVendor.Sennheiser, 0x0040, SafetyClass.Dangerous)]
	[InlineData(GaiaVendor.Qualcomm, 0x0C00, SafetyClass.Dangerous)]
	[InlineData(GaiaVendor.Sennheiser, 0x0813, SafetyClass.Unknown)]
	[InlineData(GaiaVendor.Sennheiser, 0x7E00, SafetyClass.Unknown)]
	public void SafetyClassification(GaiaVendor vendor, int command, SafetyClass expected) =>
		Assert.Equal(expected, GaiaCatalog.SafetyOf(vendor, (ushort)command));

	[Theory]
	[InlineData(0x0817)] // low latency
	[InlineData(0x0040)] // factory reset
	public void SuspendedCommandsStayDeniedEvenInDevMode(int command) =>
		Assert.NotNull(new SafetyGate(developer: () => true).Refuse(GaiaVendor.Sennheiser, (ushort)command, false, TrustTier.Verified, [1]));
}
