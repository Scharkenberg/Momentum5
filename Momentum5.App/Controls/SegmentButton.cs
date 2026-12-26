using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Momentum5.App.Controls;

/// <summary>One segment: looks like a toggle button, but screen readers hear a radio button with its position.</summary>
public sealed partial class SegmentButton : ToggleButton
{
	public System.Action? Select { get; set; }

	protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

	private sealed partial class Peer(SegmentButton owner) : FrameworkElementAutomationPeer(owner), ISelectionItemProvider
	{
		public bool IsSelected => owner.IsChecked == true;

		public IRawElementProviderSimple? SelectionContainer => null;

		public void AddToSelection() => Select();

		public void RemoveFromSelection()
		{
		}

		public void Select() => owner.Select?.Invoke();

		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.RadioButton;

		protected override string GetClassNameCore() => nameof(SegmentButton);

		protected override string GetNameCore() => owner.Content as string ?? string.Empty;

		protected override object GetPatternCore(PatternInterface patternInterface) =>
			patternInterface == PatternInterface.SelectionItem ? this : base.GetPatternCore(patternInterface);
	}
}
