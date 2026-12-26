namespace Momentum5.Core.Domain;

public enum ChargingState
{
	None = 0,
	Charging = 1,
	Full = 2,
}

/// <summary>Auto power-off; the value is the timeout in seconds.</summary>
public enum AutoOffTimer
{
	Never = 0,
	Minutes15 = 900,
	Minutes30 = 1800,
	Minutes60 = 3600,
}

public enum SoundMode
{
	Off = 0,
	GraphicEq = 1,
	SpeechClarity = 2,

	/// <summary>The personal profile made with the official app's hearing test.</summary>
	Personalization = 3,
}

public enum PromptMode
{
	Off = 0,
	TonesOnly = 1,
	Voice = 2,
}

public enum PromptLanguage
{
	English = 0,
	German = 1,
	French = 2,
	Spanish = 3,
}

/// <summary>State of the personal profile (2001). Standby = a profile is stored but another sound mode is active.</summary>
public enum PersonalState
{
	None = 0,
	Disabled = 1,
	Standby = 2,
	Active = 3,
	Calibrating = 4,
}
