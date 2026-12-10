using System.Text.Json;
using Gleanvolt.Mcp.Tools;

namespace Gleanvolt.Mcp.Tests;

/// <summary>
/// gleanvolt_set_price_limit changes only what it is given (gleanvolt #538). The API takes each mode's limit
/// whole, and a limit sent without its price means the low tariff's price, so the half not being changed
/// has to go back as stored: turning a limit on must not quietly replace the owner's max price.
/// </summary>
public sealed class PriceLimitMergeTests
{
    private static readonly JsonElement Stored = JsonDocument.Parse("""
        {
          "fastNoBattery": { "enabled": false, "maxPricePerKwh": 3.0 },
          "solarGrid": { "enabled": true, "maxPricePerKwh": 2.5 },
          "lowTariffPricePerKwh": 2.5,
          "currency": "CZK"
        }
        """).RootElement.Clone();

    private static JsonElement Sent(Requests.PriceLimits body) =>
        JsonSerializer.SerializeToElement(body, GleanvoltClient.Json);

    [Fact]
    public void TurningALimitOnKeepsItsMaxPrice()
    {
        var sent = Sent(TariffControlTools.MergePriceLimits(Stored, fastNoBatteryEnabled: true, null, null, null));

        Assert.True(sent.GetProperty("fastNoBattery").GetProperty("enabled").GetBoolean());
        Assert.Equal(3.0m, sent.GetProperty("fastNoBattery").GetProperty("maxPricePerKwh").GetDecimal());
    }

    [Fact]
    public void ChangingAMaxPriceKeepsTheSwitch()
    {
        var sent = Sent(TariffControlTools.MergePriceLimits(Stored, null, null, null, solarGridMaxPricePerKwh: 1.75m));

        Assert.True(sent.GetProperty("solarGrid").GetProperty("enabled").GetBoolean());
        Assert.Equal(1.75m, sent.GetProperty("solarGrid").GetProperty("maxPricePerKwh").GetDecimal());
    }

    [Fact]
    public void AModeNotMentionedIsNotSent()
    {
        var sent = Sent(TariffControlTools.MergePriceLimits(Stored, fastNoBatteryEnabled: false, null, null, null));

        Assert.False(sent.TryGetProperty("solarGrid", out _));
    }
}
