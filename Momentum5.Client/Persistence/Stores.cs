using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Momentum5.Client;

public static class ClientPaths
{
	private static readonly string Real = Path.Combine(
		Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Momentum5");

	public static string AppData { get; private set; } = Real;

	/// <summary>Simulator runs keep settings, presets and logs apart from the real ones. Call before anything reads them.</summary>
	public static void UseSimulatorFolder(string suffix = "-sim") => AppData = Real + suffix;
}

internal sealed class JsonFileStore<T>(string filePath, JsonTypeInfo<T> typeInfo, Func<T> defaults, Action<string>? warn)
	where T : class
{
	private readonly Lock _gate = new();

	public string FilePath => filePath;

	public T Load()
	{
		lock (_gate)
		{
			if (!File.Exists(filePath))
			{
				return defaults();
			}

			try
			{
				return JsonSerializer.Deserialize(File.ReadAllText(filePath), typeInfo) ?? defaults();
			}
			catch (JsonException ex)
			{
				warn?.Invoke($"{filePath} is corrupt ({ex.Message}); using defaults.");
			}
			catch (IOException ex)
			{
				warn?.Invoke($"{filePath} could not be read ({ex.Message}); using defaults.");
			}
			catch (UnauthorizedAccessException ex)
			{
				warn?.Invoke($"{filePath} could not be read ({ex.Message}); using defaults.");
			}

			return defaults();
		}
	}

	public void Save(T value)
	{
		lock (_gate)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath))!);
			var temp = filePath + ".tmp";
			File.WriteAllText(temp, JsonSerializer.Serialize(value, typeInfo));
			if (File.Exists(filePath))
			{
				File.Replace(temp, filePath, null);
			}
			else
			{
				File.Move(temp, filePath);
			}
		}
	}
}

public sealed class AppSettingsStore(string? path = null, Action<string>? warn = null)
{
	private readonly JsonFileStore<AppSettings> _store = new(
		path ?? Path.Combine(ClientPaths.AppData, "settings.json"),
		ClientJsonContext.Default.AppSettings,
		static () => new AppSettings(),
		warn);

	public string FilePath => _store.FilePath;

	public AppSettings Load() => Migrate(_store.Load());

	public void Save(AppSettings settings) => _store.Save(settings);

	/// <summary>Version 2: the old Transparency default, saved along with any other shortcut change, gives way to the new one. Once only.</summary>
	private static AppSettings Migrate(AppSettings settings)
	{
		if (settings.SchemaVersion >= 2)
		{
			return settings;
		}

		var hotkeys = new Dictionary<string, string>(settings.Hotkeys);
		if (hotkeys.TryGetValue("toggleTransparency", out var gesture) && gesture == "Win+Alt+T")
		{
			hotkeys.Remove("toggleTransparency");
		}

		return settings with { SchemaVersion = 2, Hotkeys = hotkeys };
	}
}

public sealed class PresetStore(string? path = null, Action<string>? warn = null)
{
	private readonly JsonFileStore<PresetFile> _store = new(
		path ?? Path.Combine(ClientPaths.AppData, "presets.json"),
		ClientJsonContext.Default.PresetFile,
		static () => new PresetFile(AppSettings.CurrentSchemaVersion, []),
		warn);

	public string FilePath => _store.FilePath;

	public IReadOnlyList<EqPreset> Load() => _store.Load().Presets;

	public void Save(IEnumerable<EqPreset> presets)
	{
		_store.Save(new PresetFile(AppSettings.CurrentSchemaVersion, [.. presets]));
	}

}
