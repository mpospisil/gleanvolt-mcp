using System.Text.Json;
using Gleanvolt.Mcp.Tools;

namespace Gleanvolt.Mcp.Tests;

/// <summary>
/// gleanvolt_set_price_limit sends only what it is given (gleanvolt #558). The price limit is one value for every
/// mode, and each mode only turns it on or off, so a mode switched on keeps the stored value without being sent it.
/// A per-mode max price is deprecated in the API and is never sent.
/// </summary>
public sealed class PriceLimitMergeTests
{
    private static JsonElement Sent(Requests.PriceLimits body) =>
        JsonSerializer.SerializeToElement(body, GleanvoltClient.Json);

    [Fact]
    public void SettingTheValueSendsOneValueAndNoMode()
    {
        var sent = Sent(TariffControlTools.PriceLimitRequest(maxPricePerKwh: 1.75m, null, null));

        Assert.Equal(1.75m, sent.GetProperty("maxPricePerKwh").GetDecimal());
        Assert.False(sent.TryGetProperty("fastNoBattery", out _));
        Assert.False(sent.TryGetProperty("solarGrid", out _));
    }

    [Fact]
    public void TurningAModeOnSendsOnlyItsSwitch()
    {
        var sent = Sent(TariffControlTools.PriceLimitRequest(null, fastNoBatteryEnabled: true, null));

        var fast = sent.GetProperty("fastNoBattery");
        Assert.True(fast.GetProperty("enabled").GetBoolean());
        Assert.False(fast.TryGetProperty("maxPricePerKwh", out _));
        Assert.False(sent.TryGetProperty("maxPricePerKwh", out _));
        Assert.False(sent.TryGetProperty("solarGrid", out _));
    }

    [Fact]
    public void TheValueAndASwitchGoTogether()
    {
        var sent = Sent(TariffControlTools.PriceLimitRequest(3.574m, null, solarGridEnabled: false));

        Assert.Equal(3.574m, sent.GetProperty("maxPricePerKwh").GetDecimal());
        Assert.False(sent.GetProperty("solarGrid").GetProperty("enabled").GetBoolean());
        Assert.False(sent.TryGetProperty("fastNoBattery", out _));
    }
}
