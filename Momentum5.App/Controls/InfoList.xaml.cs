using Microsoft.UI.Xaml.Controls;

namespace Momentum5.App.Controls;

public sealed partial class InfoList : UserControl
{
	public InfoList() => InitializeComponent();

	public object? ItemsSource
	{
		get => List.ItemsSource;
		set => List.ItemsSource = value;
	}
}
