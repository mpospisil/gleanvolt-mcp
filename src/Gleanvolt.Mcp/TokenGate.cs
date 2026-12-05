using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Gleanvolt.Mcp;

/// <summary>
/// Whether a request to the HTTP endpoint is let in, when <see cref="TransportOptions.TokenVariable"/>
/// is set.
///
/// <para>One secret and no identity behind it, so a plain check rather than an ASP.NET Core
/// authentication scheme. The one exception is opt-in: with
/// <see cref="TransportOptions.TrustLoopbackVariable"/>, a request from this machine itself comes in
/// without the token. That exists for Home Assistant, whose config flow takes a URL and nothing else, so
/// it has no way to send a token: run beside it on the same host, with host networking, and it reaches
/// this server over loopback while every other machine still has to present the token.</para>
/// </summary>
internal static class TokenGate
{
    private const string Scheme = "Bearer ";

    /// <param name="authorization">The request's Authorization header, empty when absent.</param>
    /// <param name="remote">The connection's peer, as the socket reports it. Forwarded headers are never
    /// consulted: this server registers no forwarding middleware, so a client can't claim to be local.</param>
    internal static bool Admits(string authorization, IPAddress? remote, string expected, bool trustLoopback) =>
        (trustLoopback && IsLoopback(remote)) || Presented(authorization, expected);

    /// <summary>
    /// 127.0.0.0/8 and ::1, and an IPv4 loopback address carried in IPv6 (::ffff:127.0.0.1), which is
    /// how a dual-stack socket reports a client that connected to 127.0.0.1. Inside a container on a
    /// Docker bridge network a host-side client arrives from the bridge's gateway instead, which is not
    /// loopback: the trust then simply doesn't apply, and the token is asked for.
    /// </summary>
    internal static bool IsLoopback(IPAddress? address) =>
        address is not null
        && IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address);

    // Compared in constant time. The difference is unlikely to be measurable across a home network, but
    // this is a shared secret compared on every request and there is no reason to hand out the timing.
    private static bool Presented(string header, string expected)
    {
        if (!header.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(header[Scheme.Length..].Trim()), Encoding.UTF8.GetBytes(expected));
    }
}
