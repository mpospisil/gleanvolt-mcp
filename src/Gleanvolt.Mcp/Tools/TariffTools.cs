using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;

namespace Gleanvolt.Mcp.Tools;

/// <summary>
/// The grid tariff (gleanvolt #265): what the grid costs when, and the two places it is stored; and
/// what a kWh bought costs and a kWh sold earns, slot by slot (gleanvolt #537). Plain reads; the tools that change the tariff are in <see cref="TariffControlTools"/>, registered only
/// when writes are.
/// </summary>
[McpServerToolType]
internal static class TariffTools
{
    [McpServerTool(Name = "gleanvolt_tariff", Title = "Grid tariff now and ahead", ReadOnly = true, OpenWorld = true)]
    [Description("""
        What the grid costs when: the rate now (low or high), its price per kWh and when it next
        changes, the low and high stretches as far ahead as the tariff is known (today and tomorrow for
        the owner's table), and the price limits of fastNoBattery and solarGrid: whether each is on and
        its max price per kWh, with the tariff's low price (what "low tariff only" means as a limit).

        An empty timeline means NO tariff restriction, never "always low": either no tariff is set up
        (provider None), or the selected one cannot answer, which 'unavailable' then explains. Prices
        are per kWh in 'currency' and may be null when the owner has not entered them. Under spot import
        ('importPricing' is spot) the windows' prices, and lowPricePerKwh/highPricePerKwh here, are only
        the distribution, while now's pricePerKwh is the whole price, spot plus distribution; for what a
        kWh costs ahead, use gleanvolt_grid_prices. A Gleanvolt before 1.5 has no price limits and answers lowTariffOnly
        instead: whether each mode waits for low tariff.
        """)]
    internal static async Task<string> Tariff(GleanvoltClient client, CancellationToken ct)
    {
        // Two calls behind one tool, like the overview: "is it cheap now?" and "will the car wait for
        // it?" are one question to the person asking.
        var tariff = await client.GetAsync(Endpoints.Tariff, ct);
        var priceLimit = await client.GetAsync(Endpoints.PriceLimit, ct);

        using (var limits = JsonDocument.Parse(priceLimit))
        {
            if (!limits.RootElement.TryGetProperty("error", out _))
            {
                return $$"""{"tariff":{{tariff}},"priceLimit":{{priceLimit}}}""";
            }
        }

        // Gleanvolt 1.4 and older: no price limits, the two low-tariff-only flags instead.
        var lowTariffOnly = await client.GetAsync(Endpoints.LowTariffOnly, ct);
        return $$"""{"tariff":{{tariff}},"lowTariffOnly":{{lowTariffOnly}}}""";
    }

    [McpServerTool(Name = "gleanvolt_tariff_settings", Title = "Stored tariff settings", ReadOnly = true, OpenWorld = true)]
    [Description("""
        The tariff as the owner stored it: which provider is selected, how import is priced
        ('importPricing': fixed or spot), the fixed low and high price per kWh (lowPricePerKwh,
        highPricePerKwh), the distribution added to the spot price under spot import
        (distributionLowPerKwh, distributionHighPerKwh; Gleanvolt 1.5 and later), and each provider's
        own settings by key -- for the 'table' provider, the low-tariff periods for
        weekdays (Mon-Fri) and the weekend (Sat-Sun) as HH:mm pairs, where an end of 24:00 means the end
        of the day and a night tariff is two rows, 22:00-24:00 and 00:00-06:00. Also the providers this
        installation has.

        Read this before changing the tariff, and to answer "what are my low-tariff times?". For what
        the grid costs right now, use gleanvolt_tariff instead.
        """)]
    internal static async Task<string> TariffSettings(GleanvoltClient client, CancellationToken ct)
    {
        var settings = await client.GetAsync(Endpoints.TariffSettings, ct);
        var providers = await client.GetAsync(Endpoints.TariffProviders, ct);

        return $$"""{"settings":{{settings}},"providers":{{providers}}}""";
    }

    [McpServerTool(Name = "gleanvolt_grid_prices", Title = "Grid prices", ReadOnly = true, OpenWorld = true)]
    [Description("""
        What a kWh bought from the grid costs and what a kWh sold to it earns, stretch by stretch, as the
        owner's pricing on the tariff makes them: importFinalPerKwh is what buying costs with
        distribution included (the grid price plugin's spot price plus the tariff's price as
        distribution, or the tariff's own price), importSpotPerKwh the market price under it;
        exportFinalPerKwh is what selling earns, exportSpotPerKwh the market price. Use it for "is it
        cheap now?", "when is power cheapest tonight?", "is exporting worth it?" and to choose a max
        price for gleanvolt_set_price_limit or a targeted charge. The price limits are judged by
        importFinalPerKwh.

        With no bounds it returns today and tomorrow in the installation's local time; 'from' alone
        runs two days on from it. Prices are per kWh in 'currency', null where not known, and MAY BE
        NEGATIVE: exporting then costs money, and buying pays. A stretch where nothing is known is left
        out, so an empty list means no prices, never a price of zero. Gleanvolt 1.5 and later.

        For what past import cost and export earned, use gleanvolt_energy_day or
        gleanvolt_energy_intervals.
        """)]
    internal static Task<string> GridPrices(
        GleanvoltClient client,
        [Description("Start of the window, ISO-8601 with an offset. Optional.")] string? from = null,
        [Description("End of the window, ISO-8601 with an offset. Optional.")] string? to = null,
        CancellationToken ct = default) =>
        client.GetAsync($"{Endpoints.GridPrices}{HistoryTools.Query(("from", from), ("to", to))}", ct);
}

/// <summary>
/// The two tools that change the tariff and what the car does about it. Registered only when
/// GLEANVOLT_MCP_ALLOW_WRITES is true: neither writes to a device itself, but both change how the next
/// poll drives the charger, which is the same promise the charging tools make.
/// </summary>
[McpServerToolType]
internal static class TariffControlTools
{
    [McpServerTool(Name = "gleanvolt_set_price_limit", Title = "Charge only under a price", Destructive = true, Idempotent = true, OpenWorld = true)]
    [Description("""
        Turn the price limit of fastNoBattery and/or solarGrid on or off, or change its max price. This
        CHANGES HOW THE CAR CHARGES from the next poll, a running charge included -- confirm with the
        person first.

        With it on, the mode charges only while the import price, distribution included
        (gleanvolt_grid_prices' importFinalPerKwh), is at most the max price, and waits otherwise, an
        unknown price included: fastNoBattery then charges flat out once the price falls to the limit,
        and solarGrid pauses whether or not the sun would cover it. For "low tariff only", set the max
        price to the tariff's low price (gleanvolt_tariff's priceLimit.lowTariffPricePerKwh). Prices are
        per kWh in the installation's currency, -100 to 100, and may be negative. Pass only what is
        changing: the rest is kept as stored, a max price included when a limit is turned on. Kept
        across a restart of the controller. Gleanvolt 1.5 and later.
        """)]
    internal static async Task<string> SetPriceLimit(
        GleanvoltClient client,
        [Description("True turns fastNoBattery's limit on, false off. Omit to leave it as it is.")]
        bool? fastNoBatteryEnabled = null,
        [Description("fastNoBattery's max price per kWh. Omit to keep the stored one.")]
        decimal? fastNoBatteryMaxPricePerKwh = null,
        [Description("True turns solarGrid's limit on, false off. Omit to leave it as it is.")]
        bool? solarGridEnabled = null,
        [Description("solarGrid's max price per kWh. Omit to keep the stored one.")]
        decimal? solarGridMaxPricePerKwh = null,
        CancellationToken ct = default)
    {
        // Read, then write each mode whole: a limit sent without its price means the low tariff's price,
        // so turning one on would otherwise replace the owner's max price.
        var stored = await client.GetAsync(Endpoints.PriceLimit, ct);
        using var current = JsonDocument.Parse(stored);

        if (current.RootElement.TryGetProperty("error", out _))
        {
            return stored;
        }

        var body = MergePriceLimits(
            current.RootElement, fastNoBatteryEnabled, fastNoBatteryMaxPricePerKwh, solarGridEnabled, solarGridMaxPricePerKwh);
        return await client.PutAsync(Endpoints.PriceLimit, body, ct);
    }

    /// <summary>
    /// The limits to send: <paramref name="current"/> as GET /charging/price-limit returned it, with only what
    /// was passed changed. A mode nothing was passed for is not sent, so it is left as it is.
    /// </summary>
    internal static Requests.PriceLimits MergePriceLimits(
        JsonElement current,
        bool? fastNoBatteryEnabled,
        decimal? fastNoBatteryMaxPricePerKwh,
        bool? solarGridEnabled,
        decimal? solarGridMaxPricePerKwh) =>
        new()
        {
            FastNoBattery = MergeLimit(current, "fastNoBattery", fastNoBatteryEnabled, fastNoBatteryMaxPricePerKwh),
            SolarGrid = MergeLimit(current, "solarGrid", solarGridEnabled, solarGridMaxPricePerKwh),
        };

    private static Requests.PriceLimit? MergeLimit(JsonElement current, string mode, bool? enabled, decimal? maxPricePerKwh)
    {
        if (enabled is null && maxPricePerKwh is null)
        {
            return null;
        }

        var stored = current.TryGetProperty(mode, out var limit) && limit.ValueKind == JsonValueKind.Object ? limit : default;
        var storedEnabled = stored.ValueKind == JsonValueKind.Object && stored.TryGetProperty("enabled", out var on)
            && on.ValueKind == JsonValueKind.True;

        return new Requests.PriceLimit
        {
            Enabled = enabled ?? storedEnabled,
            MaxPricePerKwh = maxPricePerKwh ?? (stored.ValueKind == JsonValueKind.Object ? Price(stored, "maxPricePerKwh") : null),
        };
    }

    [McpServerTool(Name = "gleanvolt_set_tariff", Title = "Change the tariff", Destructive = true, Idempotent = true, OpenWorld = true)]
    [Description("""
        Change the owner's tariff: select a provider, set the low-tariff periods, set the prices. Applied
        at once, with no restart. This CHANGES WHAT A LOW-TARIFF-ONLY CHARGE WAITS FOR -- read the current
        settings with gleanvolt_tariff_settings, show the person what will change, and confirm first.

        Only what is passed changes; everything else is kept as stored. Periods are HH:mm pairs in
        local time, only the LOW-tariff ones (every other minute is high tariff); an end may be 24:00,
        and a period over midnight is TWO rows, 22:00-24:00 and 00:00-06:00. Passing periods without a
        provider selects 'Table'. A list given replaces that list; the other list is kept. To clear
        a list, pass it empty. Prices are per kWh in the installation's currency. The low and high
        prices are the whole price on fixed import; under spot import what is added to the spot price is
        the distribution, set with distributionLowPerKwh/distributionHighPerKwh -- check 'importPricing'
        in gleanvolt_tariff_settings to know which pair the person means. Both pairs are stored, and
        only the one the import pricing uses counts.

        A mistake is refused with a 400 that names each field and row ('table.weekday', row 1) and
        stores nothing -- read it, correct the call, and try again.
        """)]
    internal static async Task<string> SetTariff(
        GleanvoltClient client,
        [Description("'None' for no tariff, 'Table' for the owner's periods, or another id from gleanvolt_tariff_settings. Omit to keep the current one, or to select 'Table' when periods are given.")]
        string? provider = null,
        [Description("Low-tariff periods Monday to Friday, each {start, end} as HH:mm. Omit to keep the stored list.")]
        Requests.TariffPeriod[]? weekday = null,
        [Description("Low-tariff periods on Saturday and Sunday, each {start, end} as HH:mm. Omit to keep the stored list.")]
        Requests.TariffPeriod[]? weekend = null,
        [Description("The low-tariff price per kWh, the whole price on fixed import. Omit to keep the stored price.")]
        decimal? lowPricePerKwh = null,
        [Description("The high-tariff price per kWh, the whole price on fixed import. Omit to keep the stored price.")]
        decimal? highPricePerKwh = null,
        [Description("The low-tariff distribution per kWh, added to the spot price under spot import. Omit to keep the stored one. Gleanvolt 1.5 and later.")]
        decimal? distributionLowPerKwh = null,
        [Description("The high-tariff distribution per kWh, added to the spot price under spot import. Omit to keep the stored one. Gleanvolt 1.5 and later.")]
        decimal? distributionHighPerKwh = null,
        CancellationToken ct = default)
    {
        // Read, then write the whole: the API's PUT replaces the selection and both prices, and the
        // distribution whenever the import pricing is sent, so a call that changed only the weekend
        // would otherwise wipe them.
        var stored = await client.GetAsync(Endpoints.TariffSettings, ct);
        using var current = JsonDocument.Parse(stored);

        if (current.RootElement.TryGetProperty("error", out _))
        {
            return stored;
        }

        var body = Merge(
            current.RootElement, provider, weekday, weekend, lowPricePerKwh, highPricePerKwh, distributionLowPerKwh, distributionHighPerKwh);
        return await client.PutAsync(Endpoints.TariffSettings, body, ct);
    }

    /// <summary>
    /// The settings to send: <paramref name="current"/> as GET /tariff/settings returned it, with only
    /// what was passed changed. Periods for one list keep the other, and periods with no provider select
    /// the table, which is what somebody typing their low-tariff times means. The import pricing goes back
    /// as stored, with the distribution beside it: the API takes the distribution only with the import
    /// pricing, and clears what is not sent. An installation that reports no import pricing (before 1.5)
    /// is sent neither.
    /// </summary>
    internal static Requests.TariffSettings Merge(
        JsonElement current,
        string? provider,
        Requests.TariffPeriod[]? weekday,
        Requests.TariffPeriod[]? weekend,
        decimal? lowPricePerKwh,
        decimal? highPricePerKwh,
        decimal? distributionLowPerKwh = null,
        decimal? distributionHighPerKwh = null)
    {
        var periodsGiven = weekday is not null || weekend is not null;
        var table = current.TryGetProperty("settings", out var sections) && sections.ValueKind == JsonValueKind.Object
            && sections.TryGetProperty("table", out var section)
                ? section
                : default;

        var importPricing = Text(current, "importPricing");

        return new Requests.TariffSettings
        {
            Provider = provider ?? (periodsGiven ? "Table" : Text(current, "provider") ?? "None"),
            LowPricePerKwh = lowPricePerKwh ?? Price(current, "lowPricePerKwh"),
            HighPricePerKwh = highPricePerKwh ?? Price(current, "highPricePerKwh"),
            ImportPricing = importPricing,
            DistributionLowPerKwh = importPricing is null ? null : distributionLowPerKwh ?? Price(current, "distributionLowPerKwh"),
            DistributionHighPerKwh = importPricing is null ? null : distributionHighPerKwh ?? Price(current, "distributionHighPerKwh"),
            Settings = periodsGiven
                ? new Dictionary<string, object>
                {
                    ["table"] = new Dictionary<string, object>
                    {
                        ["weekday"] = (object?)weekday ?? Stored(table, "weekday"),
                        ["weekend"] = (object?)weekend ?? Stored(table, "weekend"),
                    },
                }
                : null,
        };
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static decimal? Price(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDecimal() : null;

    // The stored list as it came, so a list not being changed goes back exactly as it was.
    private static object Stored(JsonElement table, string list) =>
        table.ValueKind == JsonValueKind.Object && table.TryGetProperty(list, out var periods) && periods.ValueKind == JsonValueKind.Array
            ? periods.Clone()
            : Array.Empty<Requests.TariffPeriod>();
}
