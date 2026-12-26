using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Momentum5.App.Controls;

public sealed partial class SwitchRow : UserControl
{
	public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(SwitchRow), new PropertyMetadata(string.Empty));

	public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(nameof(Description), typeof(string), typeof(SwitchRow), new PropertyMetadata(string.Empty));

	public static readonly DependencyProperty ReasonProperty = DependencyProperty.Register(nameof(Reason), typeof(string), typeof(SwitchRow), new PropertyMetadata(string.Empty, (d, _) => ((SwitchRow)d).Dim()));

	public static readonly DependencyProperty WarningProperty = DependencyProperty.Register(nameof(Warning), typeof(string), typeof(SwitchRow), new PropertyMetadata(string.Empty));

	public static readonly DependencyProperty IsOnProperty = DependencyProperty.Register(nameof(IsOn), typeof(bool), typeof(SwitchRow), new PropertyMetadata(false));

	public SwitchRow()
	{
		InitializeComponent();
		Switch.IsEnabledChanged += (_, _) => Dim();
		Loaded += (_, _) => Dim();
	}

	public event RoutedEventHandler? Toggled;

	private void Switch_Toggled(object sender, RoutedEventArgs e)
	{
		IsOn = Switch.IsOn;
		Toggled?.Invoke(this, e);
	}

	private string Help(string description, string reason) => $"{description} {reason}".Trim();

	private void Dim()
	{
		Label.Opacity = Note.Opacity = Services.UiFn.Dim(Switch.IsEnabled);
		Why.Visibility = Switch.IsEnabled ? Visibility.Collapsed : Services.UiFn.Vis(Reason);
	}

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

	/// <summary>Why the switch can't be used. Only shown while it is disabled, and not dimmed.</summary>
	public string Reason
	{
		get => (string)GetValue(ReasonProperty);
		set => SetValue(ReasonProperty, value);
	}

	public string Warning
	{
		get => (string)GetValue(WarningProperty);
		set => SetValue(WarningProperty, value);
	}

	public bool IsOn
	{
		get => (bool)GetValue(IsOnProperty);
		set => SetValue(IsOnProperty, value);
	}
}
