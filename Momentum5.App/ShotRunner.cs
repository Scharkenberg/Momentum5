#if M5_SHOTS
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Momentum5.App.Controls;
using Momentum5.App.Pages;
using Momentum5.Client;
using Windows.Graphics;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Momentum5.App.Shell
{
	public sealed partial class ShellWindow
	{
		internal Frame ShotFrame => ContentFrame;

		internal string ShotLayout => $"{AppWindow.ClientSize.Width / Scale:0} wide, {(_compactApplied ? "compact" : $"full, menu {Nav.DisplayMode} {(Nav.IsPaneOpen ? "open" : "closed")}")}, setting {(App.Services.Current.CompactMode ? "compact" : "full")}, x {AppWindow.Position.X}, y {AppWindow.Position.Y}, height {AppWindow.Size.Height}";
	}
}

namespace Momentum5.App
{
	/// <summary>
	/// Screenshot build only. Walks the simulator's pages from inside the app and renders them with RenderTargetBitmap:
	/// no input, no UI Automation client, no screen capture. A "stop" file ends it, a "pause" file holds it.
	/// </summary>
	internal sealed class ShotRunner(Shell.ShellWindow window, string outDir)
	{
		private static readonly (AppTheme Theme, string Name, int Width, int Height, bool Compact, bool All)[] Runs =
		[
			(AppTheme.Dark, "360", 360, 760, true, true),
			(AppTheme.Dark, "wide", 800, 760, false, true),
			(AppTheme.Dark, "mid", 760, 700, false, false),
			(AppTheme.Light, "360", 360, 760, true, false),
			(AppTheme.Light, "wide", 800, 760, false, false),
		];

		/// <summary>Part of the run: page type names, page tags and "offline". Only the runs that visit everything then take part.</summary>
		private readonly string[] _pages = (Environment.GetEnvironmentVariable("M5_PAGES") ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries);

		private bool Wanted(string name) => _pages.Length == 0 || _pages.Contains(name);

		/// <summary>One image name such as "Dark-360-Dashboard", for a trial run.</summary>
		private readonly string? _only = Environment.GetEnvironmentVariable("M5_ONLY") is { Length: > 0 } o ? o : null;

		/// <summary>1.5 = roughly Windows' text size 150 %, without changing Windows: every text in the page is enlarged before it is pictured.</summary>
		private readonly double _text = double.TryParse(Environment.GetEnvironmentVariable("M5_TEXT"), System.Globalization.CultureInfo.InvariantCulture, out var t) ? t : 1;

		private string _prefix = "";

		public async Task RunAsync()
		{
			try
			{
				Directory.CreateDirectory(outDir);
				Log($"sound off after start: {App.Services.Current.SoundOff.Count}");
				window.SystemBackdrop = null; // Mica is not part of the XAML tree, so it would render as nothing.
				while (App.Services.Supervisor.Current is null)
				{
					await Settle();
				}

				await App.Services.Settings.SetAsync(Core.Settings.Keys.LocalName, "MOMENTUM 5", default); // the real, wider name
				foreach (var (theme, name, width, height, compact, all) in Runs)
				{
					_prefix = $"{theme}-{name}";
					if ((_only is not null && !_only.StartsWith(_prefix, StringComparison.Ordinal)) || (_pages.Length > 0 && !all))
					{
						continue;
					}

					App.Services.UpdateSettings(s => s with { Theme = theme, CompactMode = compact, DevModeUnlocked = true, CloseToTray = false, LastDeviceAddress = 0xA1B2C3D4E5F6 });
					await Settle();
					Resize(window, width, height);
					((Panel)window.Content).Background = Solid(theme);
					await Settle();
					await Pages(compact, all);
					if (compact && all)
					{
						await Tray(theme);
					}
				}

				if (Wanted("layout") && _only is null)
				{
					await Layout();
				}

				if (_pages.Contains("clicks"))
				{
					await Clicks();
				}

				if ((Wanted("lockout") || _pages.Contains("crash")) && _only is null)
				{
					App.Services.Disconnect(); // the exit has to give Windows its sound back
					await Settle();
					Log($"sound off before exit: {App.Services.Current.SoundOff.Count}");
				}

				if (_pages.Contains("crash"))
				{
					Log("done, ended without exit");
					Environment.Exit(0);
				}

				Log("done");
			}
			catch (OperationCanceledException)
			{
				Log("stopped");
			}
			catch (Exception ex)
			{
				Log($"FAILED {ex}");
			}
		}

		private static readonly (string Tag, Type Page)[] Main =
		[
			("Home", typeof(DashboardPage)), ("Sound", typeof(SoundPage)), ("Connections", typeof(ConnectionPage)), ("DeviceSettings", typeof(DeviceSettingsPage)), ("Settings", typeof(SettingsPage)),
		];

		private static readonly Type[] Below =
		[
			typeof(SoundPresetsPage), typeof(SoundCheckPage), typeof(PersonalSoundPage), typeof(DevicePage), typeof(LowLatencyPage), typeof(PlacesPage),
			typeof(DiagnosticsPage), typeof(TracePage), typeof(AdvertsPage), typeof(GattLabPage), typeof(AdvancedPage),
		];

		private async Task Pages(bool compact, bool all)
		{
			var view = compact ? Find<CompactView>(window.Content, _ => true) : null;
			var rail = view is null ? null : Find<ListView>(view, _ => true);
			if (compact && rail is null)
			{
				Log($"MISS {_prefix} compact view");
				return;
			}

			foreach (var (tag, page) in Main)
			{
				if (!Wanted(tag) || (_only is not null && _only != $"{_prefix}-{tag}"))
				{
					continue;
				}

				await Open(tag, page);
				if (tag == "Home")
				{
					await Settle(); // the first page still slides in after a theme or size change
				}

				await Snap(tag);
			}

			foreach (var page in all && _only is null ? Below.Where(b => Wanted(b.Name)) : [])
			{
				await Open(Main.First(m => m.Page == Shell.PageMap.Root(page)).Tag, page);
				await Snap(page.Name);
				await Extra(page);
			}

			if (all && _only is null && Wanted("offline"))
			{
				App.Services.Disconnect();
				foreach (var (tag, page) in Main[..4])
				{
					await Open(tag, page);
					if (tag == "Home")
					{
						App.Services.ReportError("Couldn't change noise control. The headset didn't answer.");
						await Settle();
					}

					await Snap($"{tag}+offline");
					if (compact)
					{
						Find<CompactView>(window.Content, _ => true)?.CloseError();
					}
					else
					{
						CloseBar();
					}
				}

				App.Services.Connect();
				await Settle();
			}

			if (all && _only is null && Wanted("lockout"))
			{
				await Open("Connections", typeof(ConnectionPage));
				await Lockout();
			}

			async Task Open(string tag, Type page)
			{
				await Gate();
				var frame = window.ShotFrame;
				if (rail is not null)
				{
					rail.SelectedItem = rail.Items.OfType<ListViewItem>().First(i => (string)i.Tag == tag);
					frame = Find<Frame>(view!, _ => true) ?? frame;
				}

				if (rail is null || tag != "Home")
				{
					frame.Navigate(page, null, new Microsoft.UI.Xaml.Media.Animation.SuppressNavigationTransitionInfo());
				}

				await Settle();
			}
		}

		/// <summary>Resizes back and forth like a drag would, then checks where the column of every page starts and ends at the widths that matter.</summary>
		private async Task Layout()
		{
			_prefix = "Dark-layout";
			App.Services.UpdateSettings(s => s with { Theme = AppTheme.Dark, CompactMode = false });
			await Settle();
			window.ShotFrame.Navigate(typeof(LowLatencyPage), null, new Microsoft.UI.Xaml.Media.Animation.SuppressNavigationTransitionInfo());
			foreach (var width in new[] { 1100, 632, 616, 632, 800, 616, 450, 430, 480, 510, 800, 360, 800 })
			{
				Resize(window, width, 700);
				await Settle();
				var page = Find<Page>(window.Content, p => p.ActualWidth > 0)?.GetType().Name ?? "Home";
				Log($"CHECK resize {width}: {window.ShotLayout}, {page}");
			}

			foreach (var on in new[] { true, false })
			{
				App.Services.UpdateSettings(s => s with { CompactMode = on });
				await Settle();
				Log($"CHECK button {(on ? "compact" : "full")}: {window.ShotLayout}");
			}

			var presenter = (Microsoft.UI.Windowing.OverlappedPresenter)window.AppWindow.Presenter;
			window.AppWindow.Move(new PointInt32(500, 120));
			await Settle();
			Log($"CHECK before maximize: {window.ShotLayout}");
			presenter.Maximize();
			await Settle();
			Log($"CHECK maximized: {window.ShotLayout}");
			presenter.Restore();
			await Settle();
			Log($"CHECK restored: {window.ShotLayout}");

			foreach (var width in new[] { 800, 632, 616, 360 })
			{
				Resize(window, width, 760);
				await Settle();
				_prefix = $"Dark-{width}";
				foreach (var page in Main.Select(m => m.Page).Concat(Below))
				{
					await Gate();
					var view = Find<CompactView>(window.Content, _ => true);
					if (view is null)
					{
						window.ShotFrame.Navigate(page, null, new Microsoft.UI.Xaml.Media.Animation.SuppressNavigationTransitionInfo());
					}
					else
					{
						view.Open(page);
					}

					await Settle();
					FrameworkElement? column = page == typeof(DashboardPage) ? Find<HomeView>(window.Content, _ => true) : Find<PageHeader>(window.Content, h => h.ActualWidth > 0);
					var x = column?.TransformToVisual(window.Content).TransformPoint(default).X ?? -1;
					var scroll = Find<ScrollViewer>(window.Content, s => s.ActualWidth > 250);
					Log($"CHECK column {width} {page.Name}: {x:0} to {x + column?.ActualWidth:0}, height {scroll?.ExtentHeight:0} of {scroll?.ViewportHeight:0}");
					if (width is 632 or 616 && Main.Any(m => m.Page == page))
					{
						await Render(page.Name, (FrameworkElement)window.Content);
					}
				}
			}
		}

		/// <summary>The guards that keep this PC on the headset, and the messages of a failed connect.</summary>
		private async Task Lockout()
		{
			var fake = App.Services.Fake!;
			var multipoint = Find<SwitchRow>(window.Content, r => r.Title == "Multipoint")!;
			async Task Show(string name)
			{
				await Settle();
				await Settle();
				await Settle();
				var texts = new System.Collections.Generic.List<string>();
				Each<Button>(window.Content, b => { if (b is { IsLoaded: true, ActualWidth: > 0 } && NameOf(b) is { } n && (n.StartsWith("Connect ") || n.StartsWith("Switch ") || n.StartsWith("Disconnect ") || n.StartsWith("Forget "))) { texts.Add(n); } });
				Log($"CHECK {name}: multipoint {(multipoint.IsOn ? "on" : "off")}, buttons [{string.Join(", ", texts)}]");
				await Snap($"Lockout-{name}");
			}

			multipoint.IsOn = false;
			await Show("off-refused");
			Find<CompactView>(window.Content, _ => true)?.CloseError();
			CloseBar();

			fake.OutOfReach = "Tablet";
			PressNamed("Switch to Tablet");
			await Task.Delay(300);
			await Snap("Lockout-connecting");
			await Show("no-answer");
			fake.OutOfReach = null;

			PressNamed("Disconnect Phone");
			await Show("phone-disconnected");
			multipoint.IsOn = false;
			await Show("off");
			PressNamed("Connect Phone");
			await Show("connect-refused");
			multipoint.IsOn = true;
			await Settle();
			PressNamed("Connect Phone");
			await Show("phone-back");

			fake.OwnAddressKnown = false;
			PressNamed("Refresh headset devices");
			await Show("own-unknown");
			multipoint.IsOn = false;
			await Show("own-unknown-off");
			fake.OwnAddressKnown = true;
			Find<CompactView>(window.Content, _ => true)?.CloseError();
			CloseBar();
			PressNamed("Refresh headset devices");
			await Settle();
		}

		/// <summary>With a headset that takes as long as the real one: when the page shows a click, and when the command leaves.</summary>
		private async Task Clicks()
		{
			var s = App.Services;
			s.Fake!.AnswerDelay = TimeSpan.FromMilliseconds(30);
			async Task Measure(string what, Action click, Func<bool> shown)
			{
				await Task.Delay(1500);
				var from = s.Trace.Version;
				var clock = System.Diagnostics.Stopwatch.StartNew();
				click();
				var ui = shown() ? "at once" : null;
				double? sent = null;
				while (clock.ElapsedMilliseconds < 1000 && (ui is null || sent is null))
				{
					sent ??= s.Trace.Version > from ? clock.Elapsed.TotalMilliseconds : null;
					ui ??= shown() ? $"after {clock.Elapsed.TotalMilliseconds:0} ms" : null;
					await Task.Delay(1);
				}

				await Task.Delay(1200);
				Log($"CHECK click {what}: shown {ui ?? "NOT"}, sent after {sent:0} ms, {s.Trace.Version - from} frames, still {(shown() ? "shown" : "NOT shown")}");
			}

			foreach (var round in (string[])["first", "again"])
			{
				foreach (var page in (Type[])[.. Main.Select(m => m.Page), .. Below])
				{
					var clock = System.Diagnostics.Stopwatch.StartNew();
					window.ShotFrame.Navigate(page, null, new Microsoft.UI.Xaml.Media.Animation.SuppressNavigationTransitionInfo());
					window.Content.UpdateLayout();
					Log($"CHECK open {page.Name} {round}: {clock.Elapsed.TotalMilliseconds:0} ms");
					await Task.Delay(150);
				}
			}

			using (var noise = new ViewModels.NoiseViewModel(s))
			using (var sound = new ViewModels.SoundViewModel(s))
			using (var bass = new ViewModels.DashboardViewModel(s))
			{
				await Measure("noise mode", () => noise.UiModeIndex = 0, () => noise.UiModeIndex == 0);
				await Measure("noise mode twice", () => { noise.UiModeIndex = 2; noise.UiModeIndex = 1; }, () => noise.UiModeIndex == 1);
				await Measure("noise slider", () => noise.Level.NumericValue = 40, () => noise.Level.Value == 40);
				await Measure("bass switch", () => bass.BassBoost.Value = true, () => bass.BassBoost.Value);
				await Measure("bass switch off", () => bass.BassBoost.Value = false, () => !bass.BassBoost.Value);
				await Measure("one equalizer band", () => sound.Bands[2].Gain = 3, () => sound.Bands[2].Gain == 3);
				await Measure("disconnect", s.Disconnect, () => bass.ConnectText == "Connect");
				await Measure("connect", () => s.Connect(), () => bass.ConnectText is "Cancel" or "Disconnect");
			}

			s.Fake.AnswerDelay = TimeSpan.Zero;
		}

		private void CloseBar()
		{
			if (Find<InfoBar>(window.Content, b => b.Name == "ErrorBar") is { } bar)
			{
				bar.IsOpen = false;
			}
		}

		private static string NameOf(FrameworkElement e) => FrameworkElementAutomationPeer.CreatePeerForElement(e)?.GetName() ?? string.Empty;

		private void PressNamed(string name)
		{
			if (Find<Button>(window.Content, b => b.ActualWidth > 0 && NameOf(b) == name) is { IsEnabled: true } button
				&& FrameworkElementAutomationPeer.CreatePeerForElement(button).GetPattern(PatternInterface.Invoke) is IInvokeProvider invoke)
			{
				invoke.Invoke();
				return;
			}

			Log($"MISS {_prefix} {name}");
		}

		/// <summary>Follows the Tab key through the page and writes the stops to keys.txt; "??" marks one without a name.</summary>
		private void Keys(string page)
		{
			var root = window.Content;
			var stops = new System.Collections.Generic.List<string>();
			var seen = new System.Collections.Generic.HashSet<object>(System.Collections.Generic.ReferenceEqualityComparer.Instance);
			var at = FocusManager.FindFirstFocusableElement(root);
			while (at is Control c && seen.Add(c) && seen.Count < 120)
			{
				var focused = c.Focus(FocusState.Keyboard);
				var name = NameOf(c);
				stops.Add($"{c.GetType().Name} {(name.Length > 0 ? name : "??")}{(focused ? "" : " (NO FOCUS)")}");
				at = FocusManager.FindNextElement(FocusNavigationDirection.Next, new FindNextElementOptions { SearchRoot = root });
			}

			File.AppendAllText(Path.Combine(outDir, "keys.txt"), $"{_prefix}-{page}: {stops.Count}\n  {string.Join("\n  ", stops)}\n");
		}

		/// <summary>States that need a click first.</summary>
		private async Task Extra(Type page)
		{
			if (page == typeof(DevicePage))
			{
				await RenameDialog();
			}
			else if (page == typeof(SoundPresetsPage) && Find<ListView>(window.Content, l => l.Items.Count > 7) is { } list)
			{
				list.SelectedIndex = 1;
				await Settle();
				await Snap("SoundPresetsPage+selected");
			}
			else if (page == typeof(PlacesPage) && Press("Add a place"))
			{
				await Settle();
				await Snap("PlacesPage+form");
			}
			else if (page == typeof(SoundCheckPage) && Press("Start"))
			{
				await Settle();
				await Snap("SoundCheckPage+question");
			}
			else if (page == typeof(LowLatencyPage) && Find<SwitchRow>(window.Content, r => r.Title == "Allow low latency") is { } allow)
			{
				allow.IsOn = true;
				await Settle();
				await Dialog("LowLatencyDialog");
				await App.Services.LowLatency.AllowAsync(true, default);
				await App.Services.LowLatency.SetAsync(true, default);
				await Settle();
				await Snap("LowLatencyPage+on");
				await App.Services.LowLatency.AllowAsync(false, default);
			}
		}

		private bool Press(string content)
		{
			if (Find<Button>(window.Content, b => b.Content as string == content) is { IsEnabled: true } button
				&& FrameworkElementAutomationPeer.CreatePeerForElement(button).GetPattern(PatternInterface.Invoke) is IInvokeProvider invoke)
			{
				invoke.Invoke();
				return true;
			}

			Log($"MISS {_prefix} {content}");
			return false;
		}

		private async Task Dialog(string name)
		{
			foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(window.Content.XamlRoot))
			{
				if (popup.Child is ContentDialog dialog)
				{
					await Render(name, dialog);
					dialog.Hide();
				}
			}

			await Settle();
		}

		private async Task RenameDialog()
		{
			if (Find<TextBox>(window.Content, t => t.Header as string == "Headset name") is { } name)
			{
				name.Text = "Office M5";
				await Settle();
			}

			if (Press("Rename"))
			{
				await Settle();
				await Dialog("RenameDialog");
			}
		}

		/// <summary>The tray panel's content in its own window, shown without activation.</summary>
		private async Task Tray(AppTheme theme)
		{
			_prefix = $"{theme}-360";
			await Gate();
			var view = new CompactView { ShowOpenFull = true };
			var root = new Grid { RequestedTheme = theme == AppTheme.Dark ? ElementTheme.Dark : ElementTheme.Light, Background = Solid(theme) };
			root.Children.Add(view);
			var panel = new Window { Content = root };
			Resize(panel, 360, 520);
			panel.AppWindow.Show(false);
			view.Refresh();
			await Settle();
			await Render("Tray", root);
			view.Shutdown();
			panel.Close();
		}

		private async Task Snap(string name)
		{
			var root = (FrameworkElement)window.Content;
			if (_text > 1)
			{
				Enlarge(root);
				await Settle();
				Enlarge(root);
				await Settle();
			}

			if (_prefix.StartsWith("Dark", StringComparison.Ordinal) && !name.Contains("Lockout", StringComparison.Ordinal))
			{
				Keys(name);
			}

			// A word wider than its text block is broken in the middle.
			Each<TextBlock>(root, t =>
			{
				if (t is { ActualWidth: > 1, TextWrapping: not TextWrapping.NoWrap } && t.FontFamily.Source.IndexOf("Icons", StringComparison.Ordinal) < 0 && LabelPanel.WidestWord(t) > t.ActualWidth + 1.5)
				{
					Log($"CHECK BROKEN {name}: \"{t.Text}\" needs {LabelPanel.WidestWord(t):0}, has {t.ActualWidth:0}");
				}
			});

			await Render(name, root);
			if (Find<ScrollViewer>(root, s => s.ScrollableHeight > 1 && s.ActualWidth > 250) is { } scroll)
			{
				scroll.ChangeView(null, scroll.ScrollableHeight, null, true);
				await Settle();
				await Render($"{name}~end", root);
				scroll.ChangeView(null, 0, null, true);
			}
		}

		private async Task Render(string name, FrameworkElement element)
		{
			await Gate();
			Log($"{_prefix}-{name}");
			var bitmap = new RenderTargetBitmap();
			await bitmap.RenderAsync(element).AsTask().WaitAsync(TimeSpan.FromSeconds(10));
			var pixels = (await bitmap.GetPixelsAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10))).ToArray();
			if (pixels.All(b => b == 0))
			{
				throw new InvalidOperationException($"{_prefix}-{name} rendered blank: XAML does not render on this desktop.");
			}

			using var stream = new InMemoryRandomAccessStream();
			var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
			encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, pixels);
			await encoder.FlushAsync();
			stream.Seek(0);
			await using var file = File.Create(Path.Combine(outDir, $"{_prefix}-{name}.png"));
			await stream.AsStreamForRead().CopyToAsync(file);
		}

		private void Enlarge(DependencyObject root)
		{
			Each<TextBlock>(root, t =>
			{
				if (t.Tag is null)
				{
					t.Tag = "enlarged";
					t.FontSize *= _text;
					t.LineHeight *= _text;
				}
			});
			Each<TextBox>(root, t =>
			{
				if (t.Tag is null)
				{
					t.Tag = "enlarged";
					t.FontSize *= _text;
				}
			});
		}

		private static void Each<T>(DependencyObject root, Action<T> act)
			where T : DependencyObject
		{
			if (root is UIElement { Visibility: Visibility.Collapsed })
			{
				return;
			}

			if (root is T hit)
			{
				act(hit);
			}

			for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
			{
				Each(VisualTreeHelper.GetChild(root, i), act);
			}
		}

		private async Task Gate()
		{
			while (true)
			{
				if (File.Exists(Path.Combine(outDir, "stop")))
				{
					throw new OperationCanceledException();
				}

				if (!File.Exists(Path.Combine(outDir, "pause")))
				{
					return;
				}

				await Task.Delay(500);
			}
		}

		private async Task Settle()
		{
			await Gate();
			await Task.Delay(700);
		}

		private void Log(string line) => File.AppendAllText(Path.Combine(outDir, "run.log"), $"{DateTime.Now:HH:mm:ss} {line}\n");

		private static SolidColorBrush Solid(AppTheme theme) =>
			new(theme == AppTheme.Dark ? Windows.UI.Color.FromArgb(255, 32, 32, 32) : Windows.UI.Color.FromArgb(255, 243, 243, 243));

		private static void Resize(Window target, int width, int height)
		{
			var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(target)) / 96.0;
			target.AppWindow.ResizeClient(new SizeInt32((int)(width * scale), (int)(height * scale)));
		}

		[System.Runtime.InteropServices.DllImport("user32.dll")]
		private static extern uint GetDpiForWindow(nint hwnd);

		private static T? Find<T>(DependencyObject root, Func<T, bool> match)
			where T : DependencyObject
		{
			if (root is UIElement { Visibility: Visibility.Collapsed } and not InfoBar)
			{
				return null; // the other layout stays in the tree, collapsed
			}

			if (root is T hit && match(hit))
			{
				return hit;
			}

			for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
			{
				if (Find(VisualTreeHelper.GetChild(root, i), match) is { } found)
				{
					return found;
				}
			}

			return null;
		}
	}
}
#endif
