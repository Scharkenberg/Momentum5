using System.IO.Pipes;
using System.Text;

namespace Momentum5.Client;

public sealed record ControlResult(int ExitCode, string Text);

/// <summary>
/// Lets m5ctl work through the running app: two processes on one RFCOMM channel split the incoming data.
/// Request: arguments separated by NUL, ended by a line feed. Answer: exit code, line feed, text.
/// </summary>
public static class ControlPipe
{
	public static string InstanceName(bool simulated) => simulated ? "Momentum5Sim" : "Momentum5";

	public static bool AppRunning(bool simulated)
	{
		var running = Mutex.TryOpenExisting($@"Local\{InstanceName(simulated)}.SingleInstance", out var mutex);
		mutex?.Dispose();
		return running;
	}

	public static async Task<ControlResult?> TryRunAsync(bool simulated, string[] args, CancellationToken ct)
	{
		if (!AppRunning(simulated))
		{
			return null;
		}

		using var pipe = new NamedPipeClientStream(".", InstanceName(simulated), PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
		try
		{
			await pipe.ConnectAsync(3000, ct).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			throw new CommandException(1, "Momentum5 is running but doesn't answer.");
		}

		await pipe.WriteAsync(Encoding.UTF8.GetBytes(string.Join('\0', args) + '\n'), ct).ConfigureAwait(false);
		using var reader = new StreamReader(pipe);
		return int.TryParse(await reader.ReadLineAsync(ct).ConfigureAwait(false), out var code)
			? new ControlResult(code, await reader.ReadToEndAsync(ct).ConfigureAwait(false))
			: throw new CommandException(1, "Momentum5 closed before it answered.");
	}

	public static async Task ServeAsync(bool simulated, Func<string[], CancellationToken, Task<ControlResult>> run, CancellationToken ct)
	{
		while (!ct.IsCancellationRequested)
		{
			using var pipe = new NamedPipeServerStream(InstanceName(simulated), PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
			await pipe.WaitForConnectionAsync(ct).ConfigureAwait(false);
			using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
			limit.CancelAfter(TimeSpan.FromSeconds(30));
			try
			{
				using var reader = new StreamReader(pipe, leaveOpen: true);
				var line = await reader.ReadLineAsync(limit.Token).ConfigureAwait(false) ?? string.Empty;
				var result = await run(line.Split('\0'), limit.Token).ConfigureAwait(false);
				await pipe.WriteAsync(Encoding.UTF8.GetBytes($"{result.ExitCode}\n{result.Text}"), limit.Token).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is IOException or OperationCanceledException)
			{
				// m5ctl was closed halfway
			}
		}
	}
}
