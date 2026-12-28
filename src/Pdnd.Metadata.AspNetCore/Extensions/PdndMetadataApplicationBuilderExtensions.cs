// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pdnd.Metadata.AspNetCore.Middleware;
using Pdnd.Metadata.Extraction;

namespace Pdnd.Metadata.AspNetCore.Extensions;

/// <summary>
/// Application builder extensions for PDND metadata extraction.
/// </summary>
public static class PdndMetadataApplicationBuilderExtensions
{
    /// <summary>
    /// Enables PDND metadata extraction middleware.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The extractor and the options are resolved per request from
    /// <see cref="HttpContext.RequestServices"/>, as convention-based middleware does, so scoped
    /// registrations and per-tenant containers keep working.
    /// </para>
    /// <para>
    /// When no <see cref="IPdndMetadataExtractor"/> is registered (<c>AddPdndMetadata()</c> was not
    /// called), the default extractor runs with the options found in the container, and a
    /// warning is logged once. When a registered extractor or the options fail to resolve, the
    /// error is logged and the request proceeds with an empty snapshot: falling back to the
    /// defaults would silently drop the operator's exclusions and capture restrictions.
    /// </para>
    /// </remarks>
    /// <param name="app">Application builder.</param>
    /// <returns>The same application builder.</returns>
    public static IApplicationBuilder UsePdndMetadata(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var logger = app.ApplicationServices.GetService<ILoggerFactory>()?.CreateLogger<PdndMetadataMiddleware>();
        var services = new PdndMetadataServiceResolver(logger);

        return app.Use(next =>
        {
            var middleware = new PdndMetadataMiddleware(next, logger);

            return context =>
            {
                if (services.TryResolve(context, out var extractor, out var options))
                    return middleware.InvokeAsync(context, extractor, options);

                PdndMetadataMiddleware.StoreEmptySnapshot(context);
                return next(context);
            };
        });
    }
}
