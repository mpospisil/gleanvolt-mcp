using System.Net;

namespace Gleanvolt.Mcp.Tests;

/// <summary>
/// The one decision between a request and the tools when a token is set. What matters most here is the
/// direction each case fails in: trusting loopback must let in only this machine, and never a request
/// that merely claims to be local.
/// </summary>
public sealed class TokenGateTests
{
    private const string Token = "s3cret";

    private static readonly IPAddress Lan = IPAddress.Parse("192.168.2.20");

    [Fact]
    public void The_right_token_is_let_in_from_anywhere()
    {
        Assert.True(TokenGate.Admits("Bearer s3cret", Lan, Token, trustLoopback: false));
        Assert.True(TokenGate.Admits("bearer  s3cret ", Lan, Token, trustLoopback: false));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Bearer wrong")]
    [InlineData("s3cret")]
    [InlineData("Basic s3cret")]
    public void A_missing_or_wrong_token_is_refused_from_the_network(string header)
    {
        Assert.False(TokenGate.Admits(header, Lan, Token, trustLoopback: false));
        Assert.False(TokenGate.Admits(header, Lan, Token, trustLoopback: true));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.1.2.3")]
    [InlineData("::1")]
    [InlineData("::ffff:127.0.0.1")]
    public void Loopback_without_a_token_is_let_in_only_when_trusted(string address)
    {
        var local = IPAddress.Parse(address);

        Assert.True(TokenGate.Admits("", local, Token, trustLoopback: true));
        Assert.False(TokenGate.Admits("", local, Token, trustLoopback: false));
    }

    /// <summary>
    /// A host-side client reaching a container through a Docker bridge network arrives from the
    /// bridge's gateway, and a LAN client mapped into IPv6 is still a LAN client. Neither is this
    /// machine, so both still need the token.
    /// </summary>
    [Theory]
    [InlineData("172.17.0.1")]
    [InlineData("::ffff:192.168.2.20")]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    public void Addresses_that_are_not_loopback_are_not_trusted(string address)
    {
        Assert.False(TokenGate.Admits("", IPAddress.Parse(address), Token, trustLoopback: true));
    }

    [Fact]
    public void An_unknown_peer_is_not_trusted()
    {
        Assert.False(TokenGate.Admits("", null, Token, trustLoopback: true));
    }
}
