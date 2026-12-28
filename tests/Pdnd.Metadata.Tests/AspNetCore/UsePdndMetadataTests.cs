// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pdnd.Metadata.AspNetCore.Constants;
using Pdnd.Metadata.AspNetCore.Extensions;
using Pdnd.Metadata.AspNetCore.Middleware;
using Pdnd.Metadata.Extraction;
using Pdnd.Metadata.Models;
using Pdnd.Metadata.Tests.TestHelpers;

namespace Pdnd.Metadata.Tests.AspNetCore;

/// <summary>
/// How <c>UsePdndMetadata()</c> obtains the extractor and the options, and what it does without them.
/// </summary>
public sealed class UsePdndMetadataTests
{
    private sealed class SingleLoggerFactory : ILoggerFactory
    {
        private readonly ILogger _logger;
        public SingleLoggerFactory(ILogger logger) => _logger = logger;
        public ILogger CreateLogger(string categoryName) => _logger;
        public void AddProvider(ILoggerProvider provider) { }
        public void Dispose() { }
    }

    [Fact]
    public async Task UsePdndMetadata_WithoutAddPdndMetadata_RunsWithDefaults()
    {
        using var provider = new ServiceCollection().AddLogging().BuildServiceProvider();

        var app = new ApplicationBuilder(provider);
        app.UsePdndMetadata();
        app.Run(_ => Task.CompletedTask);

        var context = new DefaultHttpContext { RequestServices = provider };
        context.Request.Method = "GET";
        context.Request.Headers.Authorization = "Bearer " + Base64UrlTestHelper.Jwt(
            "{\"alg\":\"RS256\"}", "{\"consumerId\":\"c-1\"}", "sig");

        await app.Build()(context);

        var snapshot = context.Items[PdndMetadataAspNetCoreConstants.HttpContextItemKey].Should().BeOfType<PdndCallerMetadata>().Subject;
        snapshot.GetFirstValue(PdndMetadataKeys.PdndVoucherConsumerId).Should().Be("c-1");
    }

    [Fact]
    public async Task UsePdndMetadata_WithAScopedCustomExtractor_StartsUnderScopeValidation()
    {
        // Development turns scope validation on, under which resolving a scoped extractor from
        // the root provider throws. Startup must therefore not probe for it.
        var services = new ServiceCollection();
        services.AddScoped<IPdndMetadataExtractor, EmptyExtractor>();
        services.AddPdndMetadata();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        var app = new ApplicationBuilder(provider);
        var act = () => app.UsePdndMetadata();
        act.Should().NotThrow();

        app.Run(_ => Task.CompletedTask);
        using var scope = provider.CreateScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };

        await app.Build()(context);

        context.Items[PdndMetadataAspNetCoreConstants.HttpContextItemKey].Should().BeOfType<PdndCallerMetadata>();
    }

    [Fact]
    public async Task UsePdndMetadata_ResolvesServicesPerRequest_LikeConventionalMiddleware()
    {
        // Multi-tenant containers register services only in the tenant's container, which the
        // request sees through RequestServices. The root provider knows nothing about them.
        using var root = new ServiceCollection().AddLogging().BuildServiceProvider();

        var tenantServices = new ServiceCollection();
        tenantServices.AddSingleton<IPdndMetadataExtractor, EmptyExtractor>();
        tenantServices.AddPdndMetadata(o => o.PathExclusions.Add("/excluded"));
        using var tenant = tenantServices.BuildServiceProvider();

        var app = new ApplicationBuilder(root);
        app.UsePdndMetadata();
        app.Run(_ => Task.CompletedTask);
        var pipeline = app.Build();

        var excluded = new DefaultHttpContext { RequestServices = tenant };
        excluded.Request.Path = "/excluded/x";
        await pipeline(excluded);
        excluded.Items.ContainsKey(PdndMetadataAspNetCoreConstants.HttpContextItemKey)
            .Should().BeFalse("the tenant's options must apply");

        var included = new DefaultHttpContext { RequestServices = tenant };
        included.Request.Path = "/api";
        included.Request.Headers.Authorization = "Bearer " + Base64UrlTestHelper.Jwt(
            "{\"alg\":\"RS256\"}", "{\"consumerId\":\"c-1\"}", "sig");
        await pipeline(included);

        // EmptyExtractor returns an empty snapshot: the tenant's extractor was used, not the default.
        included.Items[PdndMetadataAspNetCoreConstants.HttpContextItemKey].Should().BeOfType<PdndCallerMetadata>()
            .Which.GetFirstValue(PdndMetadataKeys.PdndVoucherConsumerId).Should().BeNull();
    }

    [Fact]
    public async Task UsePdndMetadata_WhenTheRegisteredExtractorFailsToResolve_DoesNotFallBackToDefaults()
    {
        // Falling back to the default extractor and default options would ignore the operator's
        // exclusions and capture restrictions. The request proceeds with an empty snapshot.
        var logger = new RecordingLogger<PdndMetadataMiddleware>();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(new SingleLoggerFactory(logger));
        services.AddSingleton<IPdndMetadataExtractor>(_ => throw new InvalidOperationException("broken factory"));
        services.AddPdndMetadata(o => o.HeaderAllowList.Remove("User-Agent"));
        using var provider = services.BuildServiceProvider();

        var app = new ApplicationBuilder(provider);
        app.UsePdndMetadata();
        var nextCalled = false;
        app.Run(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        var context = new DefaultHttpContext { RequestServices = provider };
        context.Request.Headers.UserAgent = "client/1.0";
        context.Request.Headers.Authorization = "Bearer " + Base64UrlTestHelper.Jwt(
            "{\"alg\":\"RS256\"}", "{\"consumerId\":\"c-1\"}", "sig");

        await app.Build()(context);

        nextCalled.Should().BeTrue();
        var snapshot = context.Items[PdndMetadataAspNetCoreConstants.HttpContextItemKey].Should().BeOfType<PdndCallerMetadata>().Subject;
        snapshot.Snapshot().Should().BeEmpty("nothing must be extracted under configuration that was not applied");
        logger.Entries.Select(e => e.Level).Should().Contain(LogLevel.Warning);
    }

    [Fact]
    public async Task UsePdndMetadata_WithoutAddPdndMetadata_WarnsOnce()
    {
        var logger = new RecordingLogger<PdndMetadataMiddleware>();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(new SingleLoggerFactory(logger));
        using var provider = services.BuildServiceProvider();

        var app = new ApplicationBuilder(provider);
        app.UsePdndMetadata();
        app.Run(_ => Task.CompletedTask);
        var pipeline = app.Build();

        for (var i = 0; i < 3; i++)
            await pipeline(new DefaultHttpContext { RequestServices = provider });

        logger.Entries.Should().ContainSingle().Which.Level.Should().Be(LogLevel.Warning);
    }
}
