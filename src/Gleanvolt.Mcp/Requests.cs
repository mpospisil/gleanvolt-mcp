using System.Text.Json.Serialization;

namespace Gleanvolt.Mcp;

/// <summary>
/// The request bodies, kept flat where the tools are concerned and assembled here. They mirror
/// <c>contract/openapi.json</c> and are checked against it by the test suite, so a contract change
/// breaks this build rather than producing a tool that silently sends a field the API stopped reading.
/// </summary>
internal static class Requests
{
    /// <summary>
    /// What to put in the car and by when — the input to both the quote and a targeted start, which is
    /// what makes "what you quote is what you commit to" true.
    /// </summary>
    internal sealed record Targeted
    {
        [JsonPropertyName("energyWh")]
        public double? EnergyWh { get; init; }

        [JsonPropertyName("targetSocPercent")]
        public double? TargetSocPercent { get; init; }

        [JsonPropertyName("departBy")]
        public required string DepartBy { get; init; }

        [JsonPropertyName("priority")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Priority { get; init; }

        [JsonPropertyName("restSocPercent")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? RestSocPercent { get; init; }

        [JsonPropertyName("editable")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Editable? Editable { get; init; }
    }

    /// <summary>Limits on how the request may be met: when the charger may run, and how much may be bought.</summary>
    internal sealed record Editable
    {
        [JsonPropertyName("planId")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PlanId { get; init; }

        [JsonPropertyName("notBefore")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? NotBefore { get; init; }

        [JsonPropertyName("notAfter")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? NotAfter { get; init; }

        // Deliberately not null-ignored: zero is a real value here and means "sun only".
        [JsonPropertyName("maxGridEnergyWh")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? MaxGridEnergyWh { get; init; }

        // Sent only when asked for: false is the controller's default, and leaving it out keeps a
        // request that narrows nothing looking exactly like one that never said (gleanvolt #382).
        [JsonPropertyName("lowTariffOnly")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? LowTariffOnly { get; init; }

        // Gleanvolt 1.5 (gleanvolt #538): wins over lowTariffOnly, which 1.5 reads as this limit at the low
        // tariff's price and 1.4 still understands -- so low tariff only is sent the old way.
        [JsonPropertyName("priceLimit")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public PriceLimit? PriceLimit { get; init; }
    }

    /// <summary>One mode's price limit: on or off, and the most a kWh bought may cost, distribution included.</summary>
    internal sealed record PriceLimit
    {
        [JsonPropertyName("enabled")]
        public required bool Enabled { get; init; }

        // Null-ignored: sent without a price, a limit that is on means the low tariff's price.
        [JsonPropertyName("maxPricePerKwh")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public decimal? MaxPricePerKwh { get; init; }
    }

    /// <summary>How much a fast charge delivers before it stops.</summary>
    internal sealed record FastLimit
    {
        [JsonPropertyName("basis")]
        public required string Basis { get; init; }

        [JsonPropertyName("energyWh")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? EnergyWh { get; init; }

        [JsonPropertyName("targetSocPercent")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? TargetSocPercent { get; init; }

        [JsonPropertyName("departBy")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? DepartBy { get; init; }
    }

    /// <summary>Start controlled charging in one of the modes.</summary>
    internal sealed record Start
    {
        [JsonPropertyName("mode")]
        public required string Mode { get; init; }

        [JsonPropertyName("target")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Targeted? Target { get; init; }

        [JsonPropertyName("fast")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public FastLimit? Fast { get; init; }
    }

    /// <summary>Arm or release the home battery's discharge hold.</summary>
    internal sealed record BatteryHold
    {
        [JsonPropertyName("hold")]
        public required bool Hold { get; init; }
    }

    /// <summary>
    /// The price limit: one value for every mode, and each mode's on/off. Anything left null is left as it is; a mode
    /// turned on uses the stored value (gleanvolt #558).
    /// </summary>
    internal sealed record PriceLimits
    {
        [JsonPropertyName("maxPricePerKwh")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public decimal? MaxPricePerKwh { get; init; }

        [JsonPropertyName("fastNoBattery")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ModeSwitch? FastNoBattery { get; init; }

        [JsonPropertyName("solarGrid")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ModeSwitch? SolarGrid { get; init; }
    }

    /// <summary>A mode's price limit on or off; its value is the one value every mode shares.</summary>
    internal sealed record ModeSwitch
    {
        [JsonPropertyName("enabled")]
        public required bool Enabled { get; init; }
    }

    /// <summary>
    /// The tariff settings to store: the selected provider, the shared prices, and providers' own settings
    /// by key. A whole replacement of the selection and the prices, which is why the tool that sends it
    /// reads the current settings first and changes only what it was given.
    /// </summary>
    internal sealed record TariffSettings
    {
        [JsonPropertyName("provider")]
        public required string Provider { get; init; }

        // Not null-ignored: the API reads an absent price as "no price", so the tool always sends what
        // the price should be after the call, the current one included.
        [JsonPropertyName("lowPricePerKwh")]
        public decimal? LowPricePerKwh { get; init; }

        [JsonPropertyName("highPricePerKwh")]
        public decimal? HighPricePerKwh { get; init; }

        // Sent only when the installation reports one (Gleanvolt 1.5): with it, the API takes the
        // distribution as sent, an absent one clearing it, so the tool always sends both with it.
        [JsonPropertyName("importPricing")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ImportPricing { get; init; }

        [JsonPropertyName("distributionLowPerKwh")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public decimal? DistributionLowPerKwh { get; init; }

        [JsonPropertyName("distributionHighPerKwh")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public decimal? DistributionHighPerKwh { get; init; }

        [JsonPropertyName("settings")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyDictionary<string, object>? Settings { get; init; }
    }

    /// <summary>One low-tariff period within one day, <c>HH:mm</c> to <c>HH:mm</c>; the end may be <c>24:00</c>.</summary>
    internal sealed record TariffPeriod
    {
        [JsonPropertyName("start")]
        public required string Start { get; init; }

        [JsonPropertyName("end")]
        public required string End { get; init; }
    }

    /// <summary>
    /// Assembles the flat parameters the tools expose into the nested body the API takes. Kept in one
    /// place because the quote and the start must build it identically — two doors onto the same
    /// promise cannot disagree about what was asked for.
    /// </summary>
    internal static Targeted ComposeTargeted(
        double? energyWh,
        double? targetSocPercent,
        string departBy,
        string? priority,
        double? restSocPercent,
        string? notBefore,
        string? notAfter,
        double? maxGridEnergyWh,
        bool? lowTariffOnly,
        decimal? maxPricePerKwh,
        string? planId)
    {
        var lowTariff = lowTariffOnly == true ? true : (bool?)null;
        var priceLimit = maxPricePerKwh is { } max ? new PriceLimit { Enabled = true, MaxPricePerKwh = max } : null;
        var hasLimits = notBefore is not null || notAfter is not null || maxGridEnergyWh is not null || lowTariff is not null
            || priceLimit is not null || planId is not null;

        return new Targeted
        {
            EnergyWh = energyWh,
            TargetSocPercent = targetSocPercent,
            DepartBy = departBy,
            Priority = priority,
            RestSocPercent = restSocPercent,
            Editable = hasLimits
                ? new Editable
                {
                    PlanId = planId,
                    NotBefore = notBefore,
                    NotAfter = notAfter,
                    MaxGridEnergyWh = maxGridEnergyWh,
                    LowTariffOnly = lowTariff,
                    PriceLimit = priceLimit,
                }
                : null,
        };
    }
}
