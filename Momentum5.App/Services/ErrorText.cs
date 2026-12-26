using System;
using Momentum5.Client;
using Momentum5.Protocol;

namespace Momentum5.App.Services;

public static class ErrorText
{
	public static string For(Exception ex) => ex switch
	{
		NotConnectedException => "The headset isn't connected.",
		TimeoutException => "The headset didn't answer.",
		Momentum5.Core.Transport.LinkException => "The connection to the headset was lost.",
		GaiaProtocolException => "The headset refused it.",
		GaiaDecodeException => "The headset sent an answer this app doesn't understand.",
		SafetyDeniedException denied => denied.Message,
		_ => ex.Message,
	};
}
