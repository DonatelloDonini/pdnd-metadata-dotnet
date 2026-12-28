// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using System.Diagnostics.Metrics;
using System.Reflection;
using System.Text;
using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pdnd.Metadata.AspNetCore.Binding;
using Pdnd.Metadata.AspNetCore.Constants;
using Pdnd.Metadata.AspNetCore.Extensions;
using Pdnd.Metadata.AspNetCore.Middleware;
using Pdnd.Metadata.Diagnostics;
using Pdnd.Metadata.Extraction;
using Pdnd.Metadata.Models;
using Pdnd.Metadata.Options;
using Pdnd.Metadata.RequestContext;
using Pdnd.Metadata.Tests.TestHelpers;

namespace Pdnd.Metadata.Tests.Robustness;

/// <summary>
/// The library must never fail or block the application that hosts it. Each test pins one way
/// it could, and checks that the request proceeds instead.
/// </summary>
public sealed class FailSoftTests
{
    private sealed class ThrowingLogger<T> : ILogger<T>
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => throw new InvalidOperationException("logger down");
    }

    private static async Task<bool> RunsNext(Func<RequestDelegate, RequestDelegate> build, HttpContext context)
    {
        var nextCalled = false;
        var pipeline = build(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        await pipeline(context);
        return nextCalled;
    }

    // --- Middleware -------------------------------------------------------------------------

    [Fact]
    public async Task Middleware_WhenOptionsCannotBeCreated_ContinuesWithAnEmptySnapshot()
    {
        // A configure delegate that throws surfaces on first access to IOptions.Value.
        var services = new ServiceCollection();
        services.AddPdndMetadata(o => o.MaxHeaderCount = 0);
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<PdndMetadataOptions>>();
        var context = new DefaultHttpContext();

        var proceeded = await RunsNext(
            next => ctx => new PdndMetadataMiddleware(next).InvokeAsync(ctx, new DefaultPdndMetadataExtractor(), options),
            context);

        proceeded.Should().BeTrue();
        context.Items[PdndMetadataAspNetCoreConstants.HttpContextItemKey].Should().BeOfType<PdndCallerMetadata>();
    }

    [Fact]
    public async Task Middleware_WhenTheLoggerThrows_StillProceeds()
    {
        var context = new DefaultHttpContext();

        var proceeded = await RunsNext(
            next => ctx => new PdndMetadataMiddleware(next, new ThrowingLogger<PdndMetadataMiddleware>())
                .InvokeAsync(ctx, new ThrowingExtractor(), Microsoft.Extensions.Options.Options.Create(new PdndMetadataOptions())),
            context);

        proceeded.Should().BeTrue();
    }

    [Fact]
    public async Task Middleware_RepeatedFailures_LogOneWarning_ThenDebugEntries()
    {
        var logger = new RecordingLogger<PdndMetadataMiddleware>();
        var middleware = new PdndMetadataMiddleware(_ => Task.CompletedTask, logger);
        var options = Microsoft.Extensions.Options.Options.Create(new PdndMetadataOptions());

        for (var i = 0; i < 5; i++)
            await middleware.InvokeAsync(new DefaultHttpContext(), new ThrowingExtractor(), options);

        logger.Entries.Select(e => e.Level).Should().Equal(LogLevel.Warning, LogLevel.Debug, LogLevel.Debug, LogLevel.Debug, LogLevel.Debug);
    }

    [Fact]
    public async Task Middleware_DoesNotSwallowExceptionsFromTheRestOfThePipeline()
    {
        var middleware = new PdndMetadataMiddleware(_ => throw new InvalidOperationException("endpoint"));

        var act = () => middleware.InvokeAsync(
            new DefaultHttpContext(), new DefaultPdndMetadataExtractor(),
            Microsoft.Extensions.Options.Options.Create(new PdndMetadataOptions()));

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("endpoint");
    }

    // --- Binding without registration -------------------------------------------------------

    [Fact]
    public async Task MinimalApiBinding_WithoutAddPdndMetadata_ReadsTheSnapshotFromItems()
    {
        using var provider = new ServiceCollection().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = provider };
        var snapshot = new PdndCallerMetadata();
        context.Items[PdndMetadataAspNetCoreConstants.HttpContextItemKey] = snapshot;

        var parameter = typeof(FailSoftTests).GetMethod(nameof(Endpoint), BindingFlags.NonPublic | BindingFlags.Static)!
            .GetParameters()[0];

        var bound = await PdndCallerMetadataParameter.BindAsync(context, parameter);

        bound.Value.Should().BeSameAs(snapshot);
    }

    [Fact]
    public async Task ModelBinding_WithoutAddPdndMetadata_ReturnsAnEmptySnapshot()
    {
        using var provider = new ServiceCollection().BuildServiceProvider();
        var binding = new DefaultModelBindingContext
        {
            ActionContext = new Microsoft.AspNetCore.Mvc.ActionContext
            {
                HttpContext = new DefaultHttpContext { RequestServices = provider }
            }
        };

        await new PdndCallerMetadataModelBinder().BindModelAsync(binding);

        binding.Result.IsModelSet.Should().BeTrue();
        binding.Result.Model.Should().BeOfType<PdndCallerMetadata>();
    }

    private static void Endpoint(PdndCallerMetadataParameter pdnd) => _ = pdnd;

    // --- Diagnostics ------------------------------------------------------------------------

    [Fact]
    public async Task DiagnosticsMiddleware_WhenAMetricListenerThrows_StillProceeds()
    {
        // Meter listeners are process-wide and xUnit runs test classes in parallel. A listener
        // that threw on every measurement would break any other test recording at the same time,
        // and would stop later listeners from seeing their measurements. It throws only for the
        // measurement this test produces, recognised by a unique purpose.
        var marker = "purpose-" + Guid.NewGuid();
        var thrown = 0;

        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Meter.Name == PdndInstrumentation.MeterName)
                    l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
        {
            foreach (var tag in tags)
            {
                if (tag.Key == PdndMetadataKeys.PdndVoucherPurposeId && Equals(tag.Value, marker))
                {
                    Interlocked.Increment(ref thrown);
                    throw new InvalidOperationException("exporter down");
                }
            }
        });
        listener.Start();

        var metadata = new PdndCallerMetadata();
        metadata.Add(PdndMetadataKeys.PdndVoucherPurposeId, marker, PdndMetadataSource.Claims);

        var context = new DefaultHttpContext();
        context.Items[PdndMetadataAspNetCoreConstants.HttpContextItemKey] = metadata;

        var proceeded = await RunsNext(next => new PdndDiagnosticsMiddleware(next).InvokeAsync, context);

        thrown.Should().Be(1, "the listener must actually have failed for the test to mean anything");
        proceeded.Should().BeTrue();
    }

    // --- Extraction under hostile input -----------------------------------------------------

    [Fact]
    public void Extract_NeverThrows_OnRandomisedHeaderValues()
    {
        // Fixed seed: reproducible, but covers dots, Base64Url, Base64, JSON fragments, control
        // characters, and lone surrogates in every PDND header.
        var random = new Random(20261114);
        const string alphabet = "ABCabc012-_+/=.{}\":,[] \t\u0000𐀀é";
        string NextValue()
        {
            var length = random.Next(0, 400);
            var builder = new StringBuilder(length);
            for (var i = 0; i < length; i++)
                builder.Append(alphabet[random.Next(alphabet.Length)]);
            return builder.ToString();
        }

        var names = new[] { "Authorization", "DPoP", "Agid-JWT-TrackingEvidence", "Agid-JWT-Signature",
                            "Digest", "Content-Digest", "Forwarded", "X-Forwarded-For", "User-Agent" };
        var extractor = new DefaultPdndMetadataExtractor();
        var options = new PdndMetadataOptions { CaptureAllHeaders = true };

        for (var iteration = 0; iteration < 2000; iteration++)
        {
            var context = new PdndRequestContext
            {
                Method = "POST",
                Path = NextValue(),
                Headers = names.Select(n => new PdndRequestHeader(n,
                    new[] { (n == "Authorization" ? "Bearer " : "") + NextValue(), NextValue() })).ToArray()
            };

            var act = () => extractor.Extract(context, options);
            act.Should().NotThrow($"iteration {iteration}");
        }
    }

    [Fact]
    public void Extract_IsSafeForConcurrentRequests_OnASingleExtractor()
    {
        var extractor = new DefaultPdndMetadataExtractor();
        var options = new PdndMetadataOptions();
        var failures = 0;

        Parallel.For(0, 2000, i =>
        {
            var voucher = Base64UrlTestHelper.Jwt("{\"alg\":\"RS256\"}", "{\"consumerId\":\"c-" + i + "\"}", "sig");
            var md = extractor.Extract(new PdndRequestContext
            {
                Method = "GET",
                Headers = new[] { new PdndRequestHeader("Authorization", new[] { "Bearer " + voucher }) }
            }, options);

            if (md.GetFirstValue(PdndMetadataKeys.PdndVoucherConsumerId) != "c-" + i)
                Interlocked.Increment(ref failures);
        });

        failures.Should().Be(0, "the extractor is a singleton and must not share state between requests");
    }
}
