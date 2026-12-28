// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
namespace Pdnd.Metadata.Extraction;

/// <summary>
/// Reads the client address chain that reverse proxies record.
/// </summary>
internal static class ForwardedChainParser
{
    private const StringSplitOptions SplitOptions =
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries;

    /// <summary>
    /// Returns the addresses in arrival order, from <c>Forwarded</c> (RFC 7239) when it names
    /// any, otherwise from <c>X-Forwarded-For</c>.
    /// </summary>
    /// <remarks>
    /// Every value of a header counts, not only the first: each proxy may append its own header
    /// line rather than extend an existing one.
    /// </remarks>
    internal static IReadOnlyList<string> Parse(IReadOnlyList<string> forwarded, IReadOnlyList<string> xForwardedFor)
    {
        var chain = new List<string>();

        foreach (var value in forwarded)
            AddForwardedAddresses(chain, value);

        if (chain.Count > 0)
            return chain;

        foreach (var value in xForwardedFor)
        {
            if (!string.IsNullOrWhiteSpace(value))
                chain.AddRange(value.Split(',', SplitOptions));
        }

        return chain;
    }

    private static void AddForwardedAddresses(List<string> chain, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;

        // "for=192.0.2.60;proto=http, for=198.51.100.17"
        foreach (var element in value.Split(',', SplitOptions))
        {
            foreach (var parameter in element.Split(';', SplitOptions))
            {
                if (parameter.StartsWith("for=", StringComparison.OrdinalIgnoreCase))
                {
                    var address = ReadAddress(parameter);
                    if (!string.IsNullOrWhiteSpace(address))
                        chain.Add(address);
                }
            }
        }
    }

    private static string ReadAddress(string forParameter)
    {
        var address = forParameter.Substring("for=".Length).Trim().Trim('"');

        // An IPv6 address is bracketed and may be followed by a port (RFC 7239 §6).
        if (address.StartsWith('['))
        {
            var close = address.IndexOf(']');
            if (close > 1)
                return address.Substring(1, close - 1);
        }

        return address;
    }
}
