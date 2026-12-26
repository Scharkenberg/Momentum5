using System;
using System.Threading.Tasks;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Momentum5.App.Hotkeys;
using Momentum5.App.Notifications;
using Momentum5.App.Services;
using Momentum5.App.Tray;
using Momentum5.App.Zones;
using Momentum5.Client;
using WinRT.Interop;

namespace Momentum5.App
{
	public partial class App : Application
	{
		private Window? _window;
		private SingleInstance? _instance;

		public App()
		{
			InitializeComponent();

			// Closing the last window would otherwise end the process before OnWindowClosed is done.
			DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;

			UnhandledException += (_, e) => AppLog.Write($"crash {e.Exception}");
		}

		public static Window? MainShell { get; private set; }

		public static AppServices Services { get; private set; } = null!;

		public static TrayService? Tray { get; private set; }

		private static Shell.FlyoutWindow? _flyout;

		public static void ToggleFlyout()
		{
			_flyout ??= new Shell.FlyoutWindow();
			_flyout.Toggle();
		}

		public static HotkeyService? Hotkeys { get; private set; }

		public static ToastService? Toasts { get; private set; }

		public static ZoneService? Zones { get; private set; }

		private LastSeen? _lastSeen;

		public static bool IsExiting { get; private set; }

		[DllImport("user32.dll")]
		private static extern bool SetForegroundWindow(nint hwnd);

		protected override async void OnLaunched(LaunchActivatedEventArgs args)
		{
			var simulate = Environment.GetEnvironmentVariable("M5_SIMULATE") == "1"
				|| Environment.GetCommandLineArgs().Contains("--simulate");
#if M5_SHOTS
			// A screenshot build is always a simulator with its own settings folder, and never runs without an output folder.
			var shots = Environment.GetEnvironmentVariable("M5_SHOTS");
			if (string.IsNullOrEmpty(shots))
			{
				Exit();
				return;
			}

			simulate = true;
			Momentum5.Client.ClientPaths.UseSimulatorFolder("-shots");
			_instance = SingleInstance.TryAcquire("Momentum5Shots");
#else
			if (simulate)
			{
				Momentum5.Client.ClientPaths.UseSimulatorFolder();
			}

			_instance = SingleInstance.TryAcquire(simulate ? "Momentum5Sim" : "Momentum5");
#endif
			if (_instance is null)
			{
				Exit();
				return;
			}

			Services = new AppServices(
				new DispatcherQueueUiDispatcher(Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread()),
				simulate);

			_window = new Shell.ShellWindow();
			MainShell = _window;
			_window.Closed += OnWindowClosed;
			if (!StartedInTray())
			{
				_window.Activate();
			}
#if M5_SHOTS
			// No tray, hotkeys, toasts or zones: those reach the user's own desktop.
			await Services.StartAsync();
			await new ShotRunner((Shell.ShellWindow)_window, shots).RunAsync();
			ExitApp();
			return;
#endif
			_instance.Listen(() => Services.Ui.Post(ShowWindow));

			// Let the window draw first; the tray icon and the notifications take a moment to register.
			var drawn = new TaskCompletionSource();
			_window.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, drawn.SetResult);
			await drawn.Task;
			var connecting = Services.StartAsync();

			try
			{
				var hwnd = WindowNative.GetWindowHandle(_window);
				Toasts = new ToastService(Services, ShowWindow);
				Hotkeys = new HotkeyService(hwnd, Services);
				Zones = new ZoneService(Services, Toasts);
				_lastSeen = new LastSeen(Services, Zones);
				Tray = new TrayService(Services, ShowWindow, ExitApp, ToggleFlyout, OpenSettings);
			}
			catch (Exception ex)
			{
				Services.ReportError("The tray icon, shortcuts or notifications didn't start.", ex);
			}

			try
			{
				await connecting;
			}
			catch (Exception ex)
			{
				Services.ReportError("The app didn't start properly.", ex);
			}

			MemoryTrim.WhenHidden(_window.AppWindow);
		}

		private static bool StartedInTray() =>
			Environment.GetCommandLineArgs().Contains("--tray")
			|| AppInstance.GetCurrent().GetActivatedEventArgs()?.Kind == ExtendedActivationKind.StartupTask;

		public static void ShowWindow()
		{
			if (MainShell is not { } window)
			{
				return;
			}

			window.AppWindow.Show();
			window.Activate();
			_ = SetForegroundWindow(WindowNative.GetWindowHandle(window));
		}

		public static void OpenSettings()
		{
			if (Services.Current.CompactMode)
			{
				Services.UpdateSettings(s => s with { CompactMode = false });
			}

			ShowWindow();
			(MainShell as Shell.ShellWindow)?.NavigateTo("Settings");
		}

		public static void ExitApp()
		{
			IsExiting = true;
			MainShell?.Close();
		}

		private async void OnWindowClosed(object sender, WindowEventArgs args)
		{
			_flyout?.Shutdown();
			Tray?.Dispose();
			Hotkeys?.Dispose();
			_lastSeen?.Dispose();
			Zones?.Dispose();
			Toasts?.Dispose();
			_instance?.Dispose(); // giving Windows the sound back takes a few seconds; the app can be started again meanwhile
			await Services.DisposeAsync();
			Exit();
		}
	}
}
