using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Momentum5.App.Services;
using Momentum5.Client;
using Momentum5.Core.Settings;
using Momentum5.Protocol;
using Momentum5.Protocol.Bindings;

namespace Momentum5.App.ViewModels;

public sealed record SendOption(string Label, GaiaVendor Vendor, ushort Word, bool Probe);

public sealed record CommandRow(string Name, string Words, string Safety, SendOption[] Options);

public sealed partial class AdvancedViewModel : PageViewModelBase
{
	private const int MaxLogLines = 500;
	private static readonly CommandRow[] All = [.. GaiaCatalog.Bindings.Select(Row), .. GaiaCatalog.Raw.Select(Row)];

	public AdvancedViewModel(AppServices services)
		: base(services) => _ = ReadAsync();

	[ObservableProperty]
	public partial IReadOnlyList<CommandRow> Rows { get; private set; } = All;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(HasSelection), nameof(CanSend), nameof(Blocked))]
	public partial CommandRow? Selected { get; set; }

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(CanSend))]
	public partial SendOption? Option { get; set; }

	[ObservableProperty]
	public partial string Search { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string Payload { get; set; } = string.Empty;

	public bool HasSelection => Selected is not null;

	public bool CanSend => Option is not null;

	public string Blocked => Selected is { Options.Length: 0 } ? "This command is blocked." : string.Empty;

	public ObservableCollection<string> Log { get; } = [];

	[ObservableProperty]
	public partial IReadOnlyList<InfoRow> Touch { get; private set; } = [];

	[ObservableProperty]
	public partial IReadOnlyList<InfoRow> Bands { get; private set; } = [];

	partial void OnSearchChanged(string value) =>
		Rows = value.Length == 0 ? All : [.. All.Where(r => r.Name.Contains(value, StringComparison.OrdinalIgnoreCase) || r.Words.Contains(value, StringComparison.OrdinalIgnoreCase))];

	partial void OnSelectedChanged(CommandRow? value) => Option = value?.Options.FirstOrDefault();

	[RelayCommand]
	private async Task SendAsync()
	{
		if (Option is not { } option)
		{
			return;
		}

		try
		{
			var payload = Convert.FromHexString(Payload.Replace(" ", string.Empty, StringComparison.Ordinal));
			var session = Services.Supervisor.Current ?? throw new NotConnectedException();
			Add(GaiaFormatter.Describe(new GaiaFrame(option.Vendor, option.Word, payload), FrameDirection.Tx));
			var reply = await session.Pipeline.ExecuteAsync(option.Vendor, option.Word, payload, new CommandOptions { IsProbe = option.Probe }).ConfigureAwait(true);
			Add(GaiaFormatter.Describe(reply, FrameDirection.Rx));
		}
		catch (FormatException)
		{
			Add("The data must be pairs of hex digits, such as 01 A2.");
		}
		catch (Exception ex)
		{
			Add(ex.Message);
		}
	}

	[RelayCommand]
	private void ClearLog() => Log.Clear();

	[RelayCommand]
	private async Task ReadAsync()
	{
		if (Services.Supervisor.Current is null)
		{
			return;
		}

		var touch = new List<InfoRow>();
		foreach (var (pattern, name) in MmiBindings.Patterns)
		{
			touch.Add(new InfoRow(name, await RawAsync(Keys.MmiConfig(pattern)).ConfigureAwait(true)));
		}

		touch.Add(new InfoRow("Default", await RawAsync(Keys.MmiIsDefault).ConfigureAwait(true)));
		Touch = touch;

		var s = Services.Store.Current;
		var bands = new List<InfoRow>();
		for (var band = 0; band < (s.Get(Keys.EqConfig)?.Bands ?? 0); band++)
		{
			var hz = s.Get(Keys.EqBandFreq(band));
			var q = await ReadOrNullAsync(Keys.EqBandQ(band)).ConfigureAwait(true);
			var filter = await ReadOrNullAsync(Keys.EqBandFilterType(band)).ConfigureAwait(true);
			bands.Add(new InfoRow($"{hz} Hz", string.Create(CultureInfo.InvariantCulture, $"Q {q / 4096.0:0.00}, filter {filter}")));
		}

		Bands = bands;
	}

	private async Task<string> RawAsync(SettingKey<byte[]> key)
	{
		try
		{
			return GaiaFormatter.Hex(await Services.Settings.GetAsync(key, CancellationToken.None).ConfigureAwait(true));
		}
		catch (Exception ex)
		{
			return ErrorText.For(ex);
		}
	}

	private async Task<int?> ReadOrNullAsync(SettingKey<int> key)
	{
		try
		{
			return await Services.Settings.GetAsync(key, CancellationToken.None).ConfigureAwait(true);
		}
		catch (Exception)
		{
			return null;
		}
	}

	private void Add(string text)
	{
		Log.Insert(0, $"{DateTime.Now:HH:mm:ss.fff}  {text}");
		if (Log.Count > MaxLogLines)
		{
			Log.RemoveAt(MaxLogLines);
		}
	}

	private static CommandRow Row(ISettingBinding b)
	{
		var options = new List<SendOption>();
		if (b.GetCmd is { } get)
		{
			options.Add(new SendOption($"Read {get:X4}", b.Vendor, get, false));
		}

		if (b.SetCmd is { } set && b.Safety < SafetyClass.Dangerous)
		{
			options.Add(new SendOption($"Write {set:X4}", b.Vendor, set, false));
		}

		return new CommandRow(b.Name, $"{Letter(b.Vendor)} {string.Join(" ", options.Select(o => o.Label))}", b.Safety.ToString(), [.. options]);
	}

	private static CommandRow Row(RawCommand c) => new(
		c.Name,
		$"{Letter(c.Vendor)} {c.Command:X4}",
		c.Safety.ToString(),
		c.Safety is SafetyClass.Dangerous or SafetyClass.Blocked
			? []
			: [new SendOption($"{(c.Safety is SafetyClass.Read or SafetyClass.Unknown ? "Read" : "Write")} {c.Command:X4}", c.Vendor, c.Command, c.Safety == SafetyClass.Unknown)]);

	private static char Letter(GaiaVendor vendor) => vendor == GaiaVendor.Qualcomm ? 'Q' : 'S';
}
