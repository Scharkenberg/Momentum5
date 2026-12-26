using System.Threading;
using System.Threading.Tasks;
using Momentum5.Core.Domain;
using Momentum5.Core.Settings;

namespace Momentum5.App.Services;

/// <summary>What the official app changes first so that a sound setting is accepted: the personal profile and immersive audio exclude each other, and bass boost needs a sound mode.</summary>
public static class SoundRules
{
	public static async Task BeforeModeAsync(AppServices services, SoundMode mode)
	{
		if (mode == SoundMode.Personalization && services.Store.Current.TryGet(Keys.ImmersiveAudio, out var on) && on)
		{
			await services.Settings.SetAsync(Keys.ImmersiveAudio, false, CancellationToken.None).ConfigureAwait(true);
		}
	}

	public static async Task BeforeImmersiveAsync(AppServices services, bool on)
	{
		if (on && services.Store.Current.TryGet(Keys.SoundMode, out var mode) && mode == SoundMode.Personalization)
		{
			await services.Settings.SetAsync(Keys.SoundMode, SoundMode.Off, CancellationToken.None).ConfigureAwait(true);
		}
	}

	public static async Task BeforeBassAsync(AppServices services, bool on)
	{
		if (on && services.Store.Current.TryGet(Keys.SoundMode, out var mode) && mode == SoundMode.Off)
		{
			await services.Settings.SetAsync(Keys.SoundMode, SoundMode.GraphicEq, CancellationToken.None).ConfigureAwait(true);
		}
	}
}
