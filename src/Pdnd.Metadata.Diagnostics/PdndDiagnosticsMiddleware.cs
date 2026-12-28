// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pdnd.Metadata.AspNetCore.Constants;
using Pdnd.Metadata.Models;

namespace Pdnd.Metadata.Diagnostics;

/// <summary>
/// Records PDND instrumentation for each request that carries a metadata snapshot.
/// </summary>
public sealed class PdndDiagnosticsMiddleware
{
    private readonly RequestDelegate _next;

    /// <summary>
    /// Initializes a new instance of <see cref="PdndDiagnosticsMiddleware"/>.
    /// </summary>
    /// <param name="next">Next middleware in the pipeline.</param>
    public PdndDiagnosticsMiddleware(RequestDelegate next) => _next = next;

    /// <summary>
    /// Executes the middleware. Uses the <see cref="PdndDiagnosticsOptions"/> registered with
    /// <c>AddPdndDiagnostics()</c> when present, and process-wide defaults otherwise.
    /// </summary>
    /// <param name="context">The current HTTP context.</param>
    public async Task InvokeAsync(HttpContext context)
    {
        // Telemetry must never fail a request. Activity tags and counter measurements run
        // listener callbacks synchronously, so a faulty exporter or MeterListener would
        // otherwise surface here as a failed request.
        try
        {
            if (context.Items.TryGetValue(PdndMetadataAspNetCoreConstants.HttpContextItemKey, out var value) &&
                value is PdndCallerMetadata metadata)
            {
                // IOptions<T> is a singleton, so the distinct-value bound held by the options
                // instance is shared across requests as intended.
                var options = context.RequestServices?.GetService<IOptions<PdndDiagnosticsOptions>>()?.Value;

                if (options is null)
                    PdndInstrumentation.Record(metadata);
                else
                    PdndInstrumentation.Record(metadata, options);
            }
        }
        catch
        {
            // Fail-soft: the request proceeds without instrumentation.
        }

        await _next(context);
    }
}
