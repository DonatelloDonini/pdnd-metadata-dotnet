// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using Microsoft.AspNetCore.Builder;

namespace Pdnd.Metadata.Diagnostics;

/// <summary>
/// Pipeline registration for PDND instrumentation.
/// </summary>
public static class PdndDiagnosticsApplicationBuilderExtensions
{
    /// <summary>
    /// Adds the PDND instrumentation middleware. Register it after <c>UsePdndMetadata()</c>,
    /// since it reads the snapshot that middleware produces.
    /// </summary>
    /// <param name="app">Application builder.</param>
    /// <returns>The same application builder.</returns>
    public static IApplicationBuilder UsePdndDiagnostics(this IApplicationBuilder app)
        => app.UseMiddleware<PdndDiagnosticsMiddleware>();
}
