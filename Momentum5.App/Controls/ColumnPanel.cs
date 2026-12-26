using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Momentum5.App.Controls;

public sealed partial class ColumnPanel : Panel
{
	public static readonly DependencyProperty MaxColumnWidthProperty =
		DependencyProperty.Register(nameof(MaxColumnWidth), typeof(double), typeof(ColumnPanel), new PropertyMetadata(560.0, (d, _) => ((ColumnPanel)d).InvalidateMeasure()));

	public static readonly DependencyProperty SpacingProperty =
		DependencyProperty.Register(nameof(Spacing), typeof(double), typeof(ColumnPanel), new PropertyMetadata(10.0, (d, _) => ((ColumnPanel)d).InvalidateMeasure()));

	public double MaxColumnWidth
	{
		get => (double)GetValue(MaxColumnWidthProperty);
		set => SetValue(MaxColumnWidthProperty, value);
	}

	public double Spacing
	{
		get => (double)GetValue(SpacingProperty);
		set => SetValue(SpacingProperty, value);
	}

	protected override Size MeasureOverride(Size availableSize)
	{
		var width = Math.Min(availableSize.Width, Math.Max(1, MaxColumnWidth));
		double y = 0;
		foreach (var child in Children)
		{
			child.Measure(new Size(width, double.PositiveInfinity));
			if (child.DesiredSize.Height > 0)
			{
				y += child.DesiredSize.Height + Spacing;
			}
		}

		return new Size(width, Math.Max(0, y - Spacing));
	}

	protected override Size ArrangeOverride(Size finalSize)
	{
		var width = Math.Min(finalSize.Width, Math.Max(1, MaxColumnWidth));
		double y = 0;
		foreach (var child in Children)
		{
			var height = child.DesiredSize.Height;
			child.Arrange(new Rect(0, y, width, height));
			if (height > 0)
			{
				y += height + Spacing;
			}
		}

		return finalSize;
	}
}
