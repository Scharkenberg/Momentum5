using System;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Momentum5.App.Controls;

/// <summary>
/// Two children in a row: a label and its control or value. When the text is too large for that, the label first gets room for its
/// longest word, then the second child moves below it, so no word is ever broken.
/// </summary>
public sealed partial class LabelPanel : Panel
{
	private const double RowGap = 4;
	private static TextBlock? s_ruler;
	private double _label;
	private bool _stacked;

	/// <summary>Usual width of the label; NaN = what the content leaves.</summary>
	public double LabelWidth { get; set; } = double.NaN;

	/// <summary>Usual width of the content; NaN = what it needs. Not used when <see cref="LabelWidth"/> is set.</summary>
	public double ContentWidth { get; set; } = double.NaN;

	public double Spacing { get; set; } = 6;

	public static double WidestWord(UIElement? element)
	{
		switch (element)
		{
			case { Visibility: Visibility.Collapsed }:
				return 0;
			case TextBlock text:
				s_ruler ??= new TextBlock();
				s_ruler.FontFamily = text.FontFamily;
				s_ruler.FontSize = text.FontSize;
				s_ruler.FontWeight = text.FontWeight;
				s_ruler.Text = text.TextWrapping == TextWrapping.NoWrap ? text.Text : string.Join('\n', text.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
				s_ruler.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
				return Math.Ceiling(s_ruler.DesiredSize.Width);
			case Panel panel:
				return panel.Children.Select(WidestWord).DefaultIfEmpty(0).Max();
			default:
				return 0;
		}
	}

	private static double Needed(UIElement content)
	{
		if ((content is ContentPresenter { Content: TextBlock inner } ? inner : content) is TextBlock text)
		{
			return WidestWord(text);
		}

		content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
		return content.DesiredSize.Width;
	}

	protected override Size MeasureOverride(Size availableSize)
	{
		if (Children.Count != 2)
		{
			throw new InvalidOperationException("LabelPanel takes a label and one other child.");
		}

		var (label, content) = (Children[0], Children[1]);
		var needed = Needed(content);
		var width = availableSize.Width;
		if (double.IsInfinity(width))
		{
			label.Measure(availableSize);
			width = label.DesiredSize.Width + Spacing + Math.Max(needed, double.IsNaN(ContentWidth) ? 0 : ContentWidth);
		}

		var word = WidestWord(label);
		var room = width - Spacing - needed;
		_stacked = needed > 0 && word > room;
		var usual = !double.IsNaN(LabelWidth) ? LabelWidth : width - Spacing - (double.IsNaN(ContentWidth) ? needed : ContentWidth);
		_label = _stacked ? width : Math.Clamp(Math.Max(Math.Min(usual, room), word), 0, width);
		label.Measure(new Size(_label, double.PositiveInfinity));
		content.Measure(new Size(_stacked ? width : Math.Max(0, width - Spacing - _label), double.PositiveInfinity));
		var (a, b) = (label.DesiredSize.Height, content.DesiredSize.Height);
		return new Size(width, _stacked ? a + RowGap + b : Math.Max(a, b));
	}

	protected override Size ArrangeOverride(Size finalSize)
	{
		var (label, content) = (Children[0], Children[1]);
		if (_stacked)
		{
			var top = label.DesiredSize.Height;
			label.Arrange(new Rect(0, 0, finalSize.Width, top));
			content.Arrange(new Rect(0, top + RowGap, finalSize.Width, Math.Max(0, finalSize.Height - top - RowGap)));
		}
		else
		{
			label.Arrange(new Rect(0, 0, _label, finalSize.Height));
			content.Arrange(new Rect(_label + Spacing, 0, Math.Max(0, finalSize.Width - _label - Spacing), finalSize.Height));
		}

		return finalSize;
	}
}
