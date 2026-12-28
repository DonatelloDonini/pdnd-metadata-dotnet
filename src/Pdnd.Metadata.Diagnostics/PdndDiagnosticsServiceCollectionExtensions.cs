// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using Microsoft.Extensions.DependencyInjection;

namespace Pdnd.Metadata.Diagnostics;

/// <summary>
/// DI registration for PDND instrumentation.
/// </summary>
public static class PdndDiagnosticsServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="PdndDiagnosticsOptions"/>. Optional: without it the middleware
    /// uses the defaults.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configure">Optional options configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddPdndDiagnostics(
        this IServiceCollection services,
        Action<PdndDiagnosticsOptions>? configure = null)
    {
        if (configure is not null)
            services.Configure(configure);
        else
            services.AddOptions<PdndDiagnosticsOptions>();

        return services;
    }
}
