using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Momentum5.App.Controls;

public sealed partial class Group : ItemsControl
{
	public static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(nameof(Header), typeof(string), typeof(Group), new PropertyMetadata(string.Empty, (d, _) => ((Group)d).Update()));

	public static readonly DependencyProperty ActionProperty = DependencyProperty.Register(nameof(Action), typeof(object), typeof(Group), new PropertyMetadata(null));

	public Group() => IsTabStop = false;

	public string Header
	{
		get => (string)GetValue(HeaderProperty);
		set => SetValue(HeaderProperty, value);
	}

	public object? Action
	{
		get => GetValue(ActionProperty);
		set => SetValue(ActionProperty, value);
	}

	protected override void OnApplyTemplate()
	{
		base.OnApplyTemplate();
		Update();
	}

	private void Update()
	{
		if (GetTemplateChild("Title") is TextBlock title)
		{
			title.Visibility = string.IsNullOrEmpty(Header) ? Visibility.Collapsed : Visibility.Visible;
		}
	}
}
