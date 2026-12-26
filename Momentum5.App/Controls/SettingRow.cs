using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Momentum5.App.Controls;

public sealed partial class SettingRow : ContentControl
{
	public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(SettingRow), new PropertyMetadata(string.Empty));

	public SettingRow()
	{
		IsTabStop = false;
		IsEnabledChanged += (_, _) => Dim();
	}

	public string Label
	{
		get => (string)GetValue(LabelProperty);
		set => SetValue(LabelProperty, value);
	}

	protected override void OnApplyTemplate()
	{
		base.OnApplyTemplate();
		if (GetTemplateChild("Content") is ContentPresenter { Content: Control control })
		{
			control.IsEnabledChanged += (_, _) => Dim();
		}

		Dim();
	}

	private void Dim()
	{
		if (GetTemplateChild("Label") is TextBlock label)
		{
			label.Opacity = IsEnabled && Content is not Control { IsEnabled: false } ? 1.0 : 0.4;
		}
	}
}
