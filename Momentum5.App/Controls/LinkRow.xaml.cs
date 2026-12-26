using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Momentum5.App.Controls;

public sealed partial class LinkRow : UserControl
{
	public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(LinkRow), new PropertyMetadata(string.Empty));

	public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(nameof(Description), typeof(string), typeof(LinkRow), new PropertyMetadata(string.Empty));

	public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(string), typeof(LinkRow), new PropertyMetadata(string.Empty));

	public LinkRow() => InitializeComponent();

	public event RoutedEventHandler? Click;

	public string Title
	{
		get => (string)GetValue(TitleProperty);
		set => SetValue(TitleProperty, value);
	}

	public string Description
	{
		get => (string)GetValue(DescriptionProperty);
		set => SetValue(DescriptionProperty, value);
	}

	public string Value
	{
		get => (string)GetValue(ValueProperty);
		set => SetValue(ValueProperty, value);
	}

	private void Button_Click(object sender, RoutedEventArgs e) => Click?.Invoke(this, e);
}
