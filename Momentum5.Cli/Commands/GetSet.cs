using System.CommandLine;
using System.Globalization;
using Momentum5.Client;
using Momentum5.Protocol;
using Momentum5.Protocol.Bindings;

namespace Momentum5.Cli;

internal static class GetSet
{
	public static Command Get(GlobalOptions g) => Tokens(g, "get", "Read one setting.", "Setting name or alias, plus an index for indexed settings (e.g. 'anc', 'eqband 3', 'anc antiwind').");

	public static Command Set(GlobalOptions g) => Tokens(g, "set", "Write one setting and verify it by reading it back.", "Setting, optional index, then the value (e.g. 'anc on', 'anc antiwind auto', 'bass off').");

	public static Command Toggle(GlobalOptions g) => Tokens(g, "toggle", "Switch an on/off setting to its other state.", "Setting name or alias (e.g. 'anc', 'transparency').");

	public static Command Status(GlobalOptions g) => Plain(g, "status", "Print every value.");

	public static Command Multipoint(GlobalOptions g) => Plain(g, "multipoint", "Print the devices paired with the headset (* = this PC).");

	public static Command Eq(GlobalOptions g)
	{
		var band = new Argument<int>("band") { Description = "Band index (0-7)." };
		var gain = new Argument<double>("db") { Description = "Gain in dB." };
		var gains = new Argument<string>("gains") { Description = "Comma-separated gains, one per band." };
		var get = new Command("get", "Print the 8 band gains.");
		get.SetAction((result, ct) => RunAsync(g.Read(result), ["eq", "get"], ct));
		var setBand = new Command("band", "Set one band.") { band, gain };
		setBand.SetAction((result, ct) => RunAsync(
			g.Read(result),
			["eq", "band", result.GetValue(band).ToString(CultureInfo.InvariantCulture), result.GetValue(gain).ToString(CultureInfo.InvariantCulture)],
			ct));
		var set = new Command("set", "Set all bands; a failure puts the old values back.") { gains };
		set.SetAction((result, ct) => RunAsync(g.Read(result), ["eq", "set", result.GetValue(gains)!], ct));
		return new Command("eq", "Equalizer: get, band <i> <dB>, set <g0,g1,...>.") { get, setBand, set };
	}

	public static Command KeysCommand(GlobalOptions g)
	{
		var command = new Command("keys", "List every known setting with type, access, safety class and accepted values.");
		command.SetAction(result =>
		{
			var json = result.GetValue(g.Json);
			if (json)
			{
				Console.WriteLine(ValueText.Json(
					w =>
					{
						w.WriteStartObject();
						w.WriteNumber("schema", 1);
						w.WriteStartArray("keys");
						foreach (var b in GaiaCatalog.Bindings)
						{
							w.WriteStartObject();
							w.WriteString("name", b.Name);
							w.WriteString("type", ControlCommands.TypeName(b.ValueType));
							w.WriteString("access", Access(b));
							w.WriteString("safety", b.Safety.ToString());
							w.WriteBoolean("indexed", b.Indexed);
							w.WriteString("group", b.Group.ToString());
							if (b.ValueType.IsEnum)
							{
								w.WriteStartArray("values");
								foreach (var n in Enum.GetNames(b.ValueType))
								{
									w.WriteStringValue(n);
								}

								w.WriteEndArray();
							}

							w.WriteEndObject();
						}

						w.WriteEndArray();
						w.WriteEndObject();
					},
					indented: true));
				return;
			}

			foreach (var b in GaiaCatalog.Bindings)
			{
				var values = b.ValueType.IsEnum ? " {" + string.Join('|', Enum.GetNames(b.ValueType)) + "}" : string.Empty;
				Console.WriteLine($"{b.Name}{(b.Indexed ? "[i]" : string.Empty)} : {ControlCommands.TypeName(b.ValueType)} ({Access(b)}, {b.Safety}){values}");
			}
		});
		return command;
	}

	private static Command Tokens(GlobalOptions g, string name, string description, string help)
	{
		var tokens = new Argument<string[]>("setting") { Description = help, Arity = ArgumentArity.OneOrMore };
		var command = new Command(name, description) { tokens };
		command.SetAction((result, ct) => RunAsync(g.Read(result), [name, .. result.GetValue(tokens)!], ct));
		return command;
	}

	private static Command Plain(GlobalOptions g, string name, string description)
	{
		var command = new Command(name, description);
		command.SetAction((result, ct) => RunAsync(g.Read(result), [name], ct));
		return command;
	}

	private static Task<int> RunAsync(CliSettings s, string[] args, CancellationToken ct) => Runner.RunAsync(async () =>
	{
		string[] request = [s.Json ? "json" : "text", .. args];
		CliSession? session = null;
		try
		{
			var result = await ControlPipe.TryRunAsync(s.Simulate, request, ct).ConfigureAwait(false)
				?? await ControlCommands.RunAsync(
					request,
					async () =>
					{
						session = await CliSession.OpenAsync(s, ct).ConfigureAwait(false);
						return new Headset(session.Active, session.Service, session.Store);
					},
					ct).ConfigureAwait(false);
			(result.ExitCode == 0 ? Console.Out : Console.Error).WriteLine(result.Text);
			return result.ExitCode;
		}
		finally
		{
			if (session is not null)
			{
				await session.DisposeAsync().ConfigureAwait(false);
			}
		}
	});

	private static string Access(ISettingBinding b) => (b.GetCmd is not null, b.SetCmd is not null) switch
	{
		(true, true) => "rw",
		(true, false) => "ro",
		(false, true) => "wo",
		_ => "push",
	};
}
