namespace Momentum5.Client;

/// <summary>Appends to a text log in the logs folder; at 5 MB it moves to ".old".</summary>
public static class LogFile
{
	private const long MaxBytes = 5L * 1024 * 1024;
	private static readonly Lock Gate = new();

	public static void Append(string name, string line, string? directory = null)
	{
		var path = Path.Combine(directory ?? JsonlFrameTap.DefaultDirectory, name);
		lock (Gate)
		{
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(path)!);
				if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
				{
					File.Move(path, path + ".old", overwrite: true);
				}

				File.AppendAllText(path, line + Environment.NewLine);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				// a full disk or a locked log must not stop the app
			}
		}
	}
}

public static class AppLog
{
	public const string FileName = "app.log";

	public static void Write(string message) => LogFile.Append(FileName, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} {message}");
}
