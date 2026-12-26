using Momentum5.Client;

namespace Momentum5.Cli;

internal static class Runner
{
	public static async Task<int> RunAsync(Func<Task<int>> body)
	{
		try
		{
			return await body().ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			var result = CommandException.Describe(ex);
			Console.Error.WriteLine(result.Text);
			return result.ExitCode;
		}
	}
}
