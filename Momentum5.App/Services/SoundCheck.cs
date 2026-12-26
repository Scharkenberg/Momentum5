using System;
using System.Collections.Generic;

namespace Momentum5.App.Services;

public enum SoundCheckChoice
{
	Neutral = 0,
	A = 1,
	B = 2,
}

/// <summary>The official app's Sound Check for eight bands: five A/B questions, each adding its curve to the equalizer.</summary>
public static class SoundCheck
{
	public const int Steps = 5;
	public const int Bands = 8;
	private const double Settled = 2.0 / 3;

	private static readonly double[][] A =
	[
		[4, 2.5, 1, 0.2, 0, 0.2, 2, 4],
		[-2, -1, -0.2, 0, 0.2, -0.2, -1.2, -1.5],
		[0, -1.5, -1.5, -0.5, 0, 0, 0, 0],
		[0, 0, 0, 0.5, 1.5, 2.5, 1.5, 0],
		[0, 0, 0, 0, 0, 0.5, 1.8, 3.5],
	];

	private static readonly double[][] B =
	[
		[4, 2.5, 1.2, 0.5, 0, 0, 0, 0],
		[-2, -1.4, -0.5, -0.2, 0, 0, 0, 0],
		[0, 0, 0, 0, 1.2, 2.4, 1.5, 0],
		[0, 0, 0, -0.5, -1.6, -2.8, -1.7, 0],
		[0, 0, 0, 0, 0, -0.5, -1.8, -3.5],
	];

	/// <summary>The question being answered counts in full so the difference is easy to hear, the others at two thirds. Pass -1 for the result.</summary>
	public static double[] Gains(IReadOnlyList<SoundCheckChoice> choices, int current)
	{
		var gains = new double[Bands];
		for (var step = 0; step < Math.Min(Steps, choices.Count); step++)
		{
			if (choices[step] == SoundCheckChoice.Neutral)
			{
				continue;
			}

			var curve = (choices[step] == SoundCheckChoice.A ? A : B)[step];
			for (var band = 0; band < Bands; band++)
			{
				gains[band] += curve[band] * (step == current ? 1 : Settled);
			}
		}

		for (var band = 0; band < Bands; band++)
		{
			gains[band] = Math.Round(gains[band], 1);
		}

		return gains;
	}
}
