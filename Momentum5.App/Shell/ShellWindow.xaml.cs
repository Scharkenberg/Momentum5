using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.Graphics;
using Momentum5.Client;
using Momentum5.App.Pages;

namespace Momentum5.App.Shell;

public sealed partial class ShellWindow : Window
{
	private static readonly Dictionary<string, Type> PageTypes = new()
	{
		["Dashboard"] = typeof(DashboardPage),
		["Sound"] = typeof(SoundPage),
		["DeviceSettings"] = typeof(DeviceSettingsPage),
		["Device"] = typeof(DevicePage),
		["Connections"] = typeof(ConnectionPage),
		["Diagnostics"] = typeof(DiagnosticsPage),
		["Advanced"] = typeof(AdvancedPage),
		["Settings"] = typeof(SettingsPage),
	};

	public ShellWindow()
	{
		InitializeComponent();
		var services = App.Services;
		Title = services.Simulated ? "Momentum5 (sim)" : "Momentum5";
		TitleText.Text = Title;
		ExtendsContentIntoTitleBar = true;
		AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
		TrySetIcon();
		InstallMinSize();
		InstallMaxSize();
		Activated += (_, args) =>
		{
			var away = args.WindowActivationState == WindowActivationState.Deactivated;
			CompactGlyph.Opacity = away ? 0.5 : 1.0;
			if (away)
			{
				App.Hotkeys?.Resume(); // a shortcut box that still has the focus must not keep the shortcuts off
			}
		};
		SetTitleBar(DragArea);
		Root.Loaded += (_, _) =>
		{
			UpdateTitleInset();
			ApplyCaptionColors();
			ApplyMaxWidth(Scale); // the frame is only certain once the window is up
			// The first tab stop would otherwise show a keyboard focus box at launch.
			DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => CompactButton.Focus(FocusState.Pointer));
			if (_compactApplied && !_compactPlaced)
			{
				// Started in compact mode: fit to the content once it has been laid out (the only time the height may grow).
				DispatcherQueue.TryEnqueue(() => FitCompact(true));
			}
		};
		Root.SizeChanged += (_, _) =>
		{
			UpdateTitleInset();
			CheckView();
		};
		var back = new KeyboardAccelerator { Modifiers = VirtualKeyModifiers.Menu, Key = VirtualKey.Left };
		back.Invoked += (_, args) =>
		{
			args.Handled = true;
			GoBack();
		};
		Root.KeyboardAccelerators.Add(back);
		Root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
		Root.PointerPressed += (_, args) =>
		{
			if (args.GetCurrentPoint(Root).Properties.IsXButton1Pressed)
			{
				args.Handled = true;
				GoBack();
			}
		};
		Root.ActualThemeChanged += (_, _) => ApplyCaptionColors();

		services.ErrorRaised += message =>
		{
			ErrorBar.Message = message;
			ErrorBar.IsOpen = Nav.Visibility == Visibility.Visible; // compact mode shows its own
		};
		services.SettingsChanged += (_, _) =>
		{
			ApplyTheme();
			ApplyCompact();
		};
		// Start where the window last was: full placement first (so the remembered normal size is right), then the compact one.
		var saved = services.Current;
		_restoring = true;
		if (saved.Window is { } full)
		{
			WindowPlacements.Restore(AppWindow, full);
		}

		ApplyTheme();
		ApplyCompact();
		if (saved.CompactMode && saved.CompactWindow is { } small)
		{
			WindowPlacements.Restore(AppWindow, small);
			_compactPlaced = true;
		}

		_restoring = false;
		AppWindow.Changed += (_, args) =>
		{
			if (!_restoring && (args.DidPositionChange || args.DidSizeChange || args.DidPresenterChange))
			{
				SchedulePlacementSave();
			}
		};
		AppWindow.Closing += (_, args) =>
		{
			CapturePlacement();
			if (App.Tray is not null && App.Services.Current.CloseToTray && !App.IsExiting)
			{
				args.Cancel = true;
				AppWindow.Hide();
				Services.MemoryTrim.WhenHidden(AppWindow);
			}
		};

		Closed += (_, _) =>
		{
			_compact?.Shutdown();
		};
		ContentFrame.Navigated += (_, e) => SyncNav(e.SourcePageType);
		ContentFrame.Navigate(typeof(DashboardPage));
	}

	private bool _restoring;
	private bool _compactPlaced;
	private Microsoft.UI.Dispatching.DispatcherQueueTimer? _placementTimer;

	private void SchedulePlacementSave()
	{
		if (_placementTimer is null)
		{
			_placementTimer = DispatcherQueue.CreateTimer();
			_placementTimer.Interval = TimeSpan.FromMilliseconds(500);
			_placementTimer.IsRepeating = false;
			_placementTimer.Tick += (_, _) => CapturePlacement();
		}

		_placementTimer.Stop();
		_placementTimer.Start();
	}

	private void CapturePlacement()
	{
		if (_restoring || !AppWindow.IsVisible)
		{
			return;
		}

		var state = (AppWindow.Presenter as OverlappedPresenter)?.State;
		if (state == OverlappedPresenterState.Minimized)
		{
			return;
		}

		var compact = _compactApplied;
		var previous = compact ? App.Services.Current.CompactWindow : App.Services.Current.Window;
		var next = WindowPlacements.Capture(AppWindow, state == OverlappedPresenterState.Maximized, previous);
		if (next is null || next == previous)
		{
			return;
		}

		App.Services.UpdateSettings(s => compact ? s with { CompactWindow = next } : s with { Window = next }, notify: false);
	}

	public void NavigateTo(string tag)
	{
		if (PageTypes.TryGetValue(tag, out var type))
		{
			Show(type);
		}
	}

	private void TrySetIcon()
	{
		try
		{
			var path = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
			if (System.IO.File.Exists(path))
			{
				AppWindow.SetIcon(path);
			}
		}
		catch (Exception ex)
		{
			AppLog.Write($"window icon: {ex.Message}");
		}
	}
	private Controls.CompactView? _compact;
	private bool _compactApplied;
	private bool _viewCheckQueued;

	[DllImport("user32.dll")]
	private static extern uint GetDpiForWindow(nint hWnd);

	private double Scale
	{
		get
		{
			var dpi = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
			return dpi > 0 ? dpi / 96.0 : Content?.XamlRoot?.RasterizationScale ?? 1.0;
		}
	}

	private void UpdateTitleInset() =>
		InsetColumn.Width = new GridLength(Math.Max(0, AppWindow.TitleBar.RightInset / Scale));

	private void ApplyCaptionColors()
	{
		if (Services.UiFn.HighContrast)
		{
			var plain = AppWindow.TitleBar;
			plain.BackgroundColor = plain.InactiveBackgroundColor = plain.ButtonBackgroundColor = plain.ButtonInactiveBackgroundColor = null;
			plain.ButtonForegroundColor = plain.ButtonInactiveForegroundColor = null;
			plain.ButtonHoverBackgroundColor = plain.ButtonHoverForegroundColor = plain.ButtonPressedBackgroundColor = plain.ButtonPressedForegroundColor = null;
			return;
		}

		var dark = Root.ActualTheme == ElementTheme.Dark;
		var fg = dark ? Colors.White : Colors.Black;
		var hover = dark ? Windows.UI.Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF) : Windows.UI.Color.FromArgb(0x1A, 0, 0, 0);
		var press = dark ? Windows.UI.Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF) : Windows.UI.Color.FromArgb(0x2E, 0, 0, 0);
		var dim = dark ? Windows.UI.Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF) : Windows.UI.Color.FromArgb(0x80, 0, 0, 0);
		var bar = AppWindow.TitleBar;
		bar.BackgroundColor = Colors.Transparent;
		bar.InactiveBackgroundColor = Colors.Transparent;
		bar.ButtonBackgroundColor = Colors.Transparent;
		bar.ButtonInactiveBackgroundColor = Colors.Transparent;
		bar.ButtonForegroundColor = fg;
		bar.ButtonInactiveForegroundColor = dim;
		bar.ButtonHoverBackgroundColor = hover;
		bar.ButtonHoverForegroundColor = fg;
		bar.ButtonPressedBackgroundColor = press;
		bar.ButtonPressedForegroundColor = fg;
	}

	// The view follows the width, however it came about: below the first the full window becomes the compact one, from the second on it is the full one again.
	private const double CompactBelowDip = 440;
	private const double FullFromDip = 500;

	/// <summary>Runs after the resize is through, so a passing size (another monitor's scale, our own resize) doesn't switch anything.</summary>
	private void CheckView()
	{
		if (_viewCheckQueued)
		{
			return;
		}

		_viewCheckQueued = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
		{
			_viewCheckQueued = false;
			var width = AppWindow.ClientSize.Width / Scale;
			var compact = width < (_compactApplied ? FullFromDip : CompactBelowDip);
			if (width <= 0 || compact == _compactApplied || AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized })
			{
				return;
			}

			var page = _compactApplied ? _compact!.CurrentPage : ContentFrame.CurrentSourcePageType;
			ShowView(compact);
			if (compact)
			{
				_compact!.Open(page);
			}
			else if (page != ContentFrame.CurrentSourcePageType)
			{
				Show(page);
			}

			App.Services.UpdateSettings(s => s with { CompactMode = compact });
		});
	}

	private void CompactButton_Click(object sender, RoutedEventArgs e) =>
		App.Services.UpdateSettings(s => s with { CompactMode = !s.CompactMode });

	private void ApplyCompact()
	{
		var compact = App.Services.Current.CompactMode;
		if (compact == _compactApplied)
		{
			return;
		}

		if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized } presenter)
		{
			presenter.Restore();
		}

		CapturePlacement(); // the size to come back to
		ShowView(compact);
		if (compact)
		{
			FitCompact();
		}
		else
		{
			FitFull();
		}
	}

	private void ShowView(bool compact)
	{
		_compactApplied = compact;
		if (compact)
		{
			_compact ??= CreateCompact();
			ErrorBar.IsOpen = false;
		}

		Nav.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
		CompactHost.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
		CompactGlyph.Glyph = compact ? "\uE740" : "\uE73F"; // FullScreen, BackToWindow
		var name = compact ? "Leave compact mode" : "Compact mode";
		ToolTipService.SetToolTip(CompactButton, name);
		AutomationPropertiesHelper.SetName(CompactButton, name);
	}

	/// <summary>Back to the last full size, or the widest one when that was hardly wider than the compact window. Stays on the screen.</summary>
	private void FitFull()
	{
		var scale = Scale;
		var last = App.Services.Current.Window is { } w && w.Width >= Nav.ExpandedModeThresholdWidth ? w : null;
		var most = (AppWindow.Presenter as OverlappedPresenter)?.PreferredMaximumWidth ?? (int)(_maxWidthDip * scale);
		var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
		var width = Math.Min(Math.Min(last is null ? most : (int)Math.Round(last.Width * scale), most), work.Width);
		var height = Math.Min((int)Math.Round((last?.Height ?? 800) * scale), work.Height);
		var at = AppWindow.Position;
		AppWindow.MoveAndResize(new RectInt32(
			Math.Clamp(at.X, work.X, work.X + work.Width - width),
			Math.Clamp(at.Y, work.Y, work.Y + work.Height - height),
			width,
			height));
	}

	/// <summary>The width becomes the compact one; the height only shrinks, to the Home content.</summary>
	private void FitCompact(bool allowGrow = false)
	{
		if (!_compactApplied || _compact is null)
		{
			return;
		}

		var scale = Scale;
		var currentHeight = AppWindow.ClientSize.Height;
		var heightPx = currentHeight;
		if (_compact.HomeContentHeight > 1)
		{
			var fitPx = (int)Math.Round((TitleBarRoot.Height + _compact.HomeContentHeight + 6) * scale);
			var minPx = (int)Math.Round(MinClientHeightDip * scale);
			var fit = Math.Max(fitPx, minPx);
			if (allowGrow)
			{
				var workPx = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea.Height;
				heightPx = Math.Min(fit, Math.Max(minPx, workPx - (int)Math.Round(80 * scale)));
			}
			else
			{
				heightPx = Math.Min(currentHeight, fit);
			}
		}
		else if (allowGrow)
		{
			heightPx = Math.Max(currentHeight, (int)Math.Round(480 * scale));
		}

		// Not ResizeClient: it adds a title bar that ClientSize already includes, so the window grew.
		var (size, client) = (AppWindow.Size, AppWindow.ClientSize);
		AppWindow.Resize(new SizeInt32((int)Math.Round(Controls.CompactView.PreferredWidth * scale) + size.Width - client.Width, heightPx + size.Height - client.Height));
	}

	private Controls.CompactView CreateCompact()
	{
		var view = new Controls.CompactView();
		view.OpenFullRequested += (_, _) => App.Services.UpdateSettings(s => s with { CompactMode = false });
		CompactHost.Children.Add(view);
		return view;
	}

	private const double MinClientHeightDip = 300;
	private delegate nint SubclassProc(nint hWnd, uint msg, nint wParam, nint lParam, nuint id, nuint data);
	private SubclassProc? _subclass;

	[DllImport("comctl32.dll")]
	private static extern bool SetWindowSubclass(nint hWnd, SubclassProc proc, nuint id, nuint data);

	[DllImport("comctl32.dll")]
	private static extern nint DefSubclassProc(nint hWnd, uint msg, nint wParam, nint lParam);

	[StructLayout(LayoutKind.Sequential)]
	private struct Point32
	{
		public int X;
		public int Y;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct MinMaxInfo
	{
		public Point32 Reserved;
		public Point32 MaxSize;
		public Point32 MaxPosition;
		public Point32 MinTrack;
		public Point32 MaxTrack;
	}

	private const double ScrollGutterDip = 8; // makes the window 800 wide
	private double _maxWidthDip;
	private int _maximizedX;

	private void InstallMaxSize()
	{
		var margin = (Thickness)Application.Current.Resources["PageMargin"];
		var beside = Nav.OpenPaneLength + margin.Left + margin.Right;
		Nav.ExpandedModeThresholdWidth = beside + (double)Application.Current.Resources["PageColumnNarrowWidth"];
		_maxWidthDip = beside + (double)Application.Current.Resources["PageColumnWidth"] + ScrollGutterDip;
		ApplyMaxWidth(Scale);
	}

	/// <summary>The presenter takes physical pixels for the whole window, so this is redone when the scale changes.</summary>
	private void ApplyMaxWidth(double scale)
	{
		if (AppWindow.Presenter is OverlappedPresenter presenter)
		{
			var frame = Math.Max(0, AppWindow.Size.Width - AppWindow.ClientSize.Width);
			presenter.PreferredMaximumWidth = (int)Math.Ceiling(_maxWidthDip * scale) + frame;
		}
	}

	private void InstallMinSize()
	{
		_subclass = (hWnd, msg, wParam, lParam, id, data) =>
		{
			// WM_DPICHANGED: raise the limit before the window takes its new size, or a move to a denser monitor is cut off.
			var dpiScale = msg == 0x02E0 ? (wParam & 0xFFFF) / 96.0 : 0;
			if (dpiScale > 0)
			{
				ApplyMaxWidth(dpiScale);
			}

			var result = DefSubclassProc(hWnd, msg, wParam, lParam);
			if (dpiScale > 0)
			{
				ApplyMaxWidth(dpiScale);
			}

			if (msg == 0x0024) // WM_GETMINMAXINFO
			{
				var info = Marshal.PtrToStructure<MinMaxInfo>(lParam);
				var frameW = Math.Max(0, AppWindow.Size.Width - AppWindow.ClientSize.Width);
				var frameH = Math.Max(0, AppWindow.Size.Height - AppWindow.ClientSize.Height);
				var scale = Scale;
				info.MinTrack.X = (int)Math.Ceiling(Controls.CompactView.PreferredWidth * scale) + frameW;
				info.MinTrack.Y = (int)Math.Ceiling(MinClientHeightDip * scale) + frameH;
				if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored })
				{
					// Maximized is full height at the same place; the width limit would otherwise leave it at the left edge.
					var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest);
					var left = Math.Max(area.WorkArea.X, Math.Min(AppWindow.Position.X, area.WorkArea.X + area.WorkArea.Width - info.MaxTrack.X));
					_maximizedX = left - area.OuterBounds.X;
				}

				info.MaxPosition.X = _maximizedX;
				info.MaxSize.X = Math.Min(info.MaxSize.X, info.MaxTrack.X);
				Marshal.StructureToPtr(info, lParam, false);
			}

			return result;
		};
		SetWindowSubclass(WinRT.Interop.WindowNative.GetWindowHandle(this), _subclass, 1, 0);
	}

	private void SyncNav(Type page)
	{
		var back = PageMap.HasParent(page);
		Nav.IsBackButtonVisible = back ? NavigationViewBackButtonVisible.Visible : NavigationViewBackButtonVisible.Collapsed;
		Nav.IsBackEnabled = back;
		page = PageMap.Root(page);

		foreach (var item in Nav.MenuItems.OfType<NavigationViewItem>().Concat(Nav.FooterMenuItems.OfType<NavigationViewItem>()))
		{
			if (item.Tag is string tag && PageTypes.TryGetValue(tag, out var type) && type == page)
			{
				Nav.SelectedItem = item;
				return;
			}
		}
	}

	private void ApplyTheme()
	{
		if (Content is FrameworkElement root)
		{
			root.RequestedTheme = App.Services.Current.Theme switch
			{
				Momentum5.Client.AppTheme.Light => ElementTheme.Light,
				Momentum5.Client.AppTheme.Dark => ElementTheme.Dark,
				_ => ElementTheme.Default,
			};
		}
	}

	private void Show(Type type)
	{
		ErrorBar.IsOpen = false;
		ContentFrame.Navigate(type, null, new Microsoft.UI.Xaml.Media.Animation.SuppressNavigationTransitionInfo());
	}

	private void Nav_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
	{
		if (args.InvokedItemContainer?.Tag is string tag && PageTypes.TryGetValue(tag, out var type) && type != ContentFrame.CurrentSourcePageType)
		{
			Show(type);
		}
	}

	private void GoBack()
	{
		if (Nav.Visibility == Visibility.Visible ? PageMap.GoBack(ContentFrame) : _compact?.GoBack() == true)
		{
			ErrorBar.IsOpen = false;
		}
	}

	private void Nav_BackRequested(NavigationView sender, NavigationViewBackRequestedEventArgs args)
	{
		GoBack();
	}

	private void Nav_DisplayModeChanged(NavigationView sender, NavigationViewDisplayModeChangedEventArgs args)
	{
		// Minimal mode floats the hamburger button over the top-left of the content: reserve its row so page titles are never covered.
		ContentFrame.Margin = new Thickness(0, args.DisplayMode == NavigationViewDisplayMode.Minimal ? 44 : 0, 0, 0);
	}
}

internal static class AutomationPropertiesHelper
{
	public static void SetName(UIElement element, string name) =>
		Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(element, name);
}
