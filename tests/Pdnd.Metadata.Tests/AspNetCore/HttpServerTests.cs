// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pdnd.Metadata.AspNetCore.Access;
using Pdnd.Metadata.AspNetCore.Binding;
using Pdnd.Metadata.AspNetCore.Extensions;
using Pdnd.Metadata.Diagnostics;
using Pdnd.Metadata.Extraction;
using Pdnd.Metadata.Models;
using Pdnd.Metadata.Tests.TestHelpers;

namespace Pdnd.Metadata.Tests.AspNetCore;

/// <summary>
/// The library inside a real application: Kestrel on a loopback port, routing, model binding, and
/// actual HTTP requests.
/// </summary>
public sealed class HttpServerTests : IAsyncLifetime
{
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddPdndMetadata(o => o.PathExclusions.Add("/health"));
        builder.Services.AddPdndDiagnostics();
        builder.Services.AddControllers().AddApplicationPart(typeof(HttpServerTestController).Assembly);

        _app = builder.Build();
        _app.UsePdndMetadata();
        _app.UsePdndDiagnostics();
        _app.MapControllers();
        _app.MapGet("/minimal", (PdndCallerMetadataParameter pdnd) => Summary(pdnd.Value));
        _app.MapGet("/health", (IPdndMetadataAccessor accessor) => accessor.Current is null ? "no snapshot" : "snapshot");

        await _app.StartAsync();
        _client = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri(_app.Urls.Single()) };
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    internal static Dictionary<string, string?> Summary(PdndCallerMetadata? metadata) => new()
    {
        ["consumer"] = metadata?.GetFirstValue(PdndMetadataKeys.PdndVoucherConsumerId),
        ["path"] = metadata?.GetFirstValue(PdndMetadataKeys.HttpPath),
        ["ip"] = metadata?.GetFirstValue(PdndMetadataKeys.NetRemoteIp)
    };

    private static HttpRequestMessage Request(string path, string authorization)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation("Authorization", authorization).Should().BeTrue();
        return request;
    }

    private static string Voucher(string consumerId)
        => Base64UrlTestHelper.Jwt("{\"alg\":\"RS256\"}", "{\"consumerId\":\"" + consumerId + "\"}", "sig");

    private async Task<Dictionary<string, string?>> Read(HttpRequestMessage request)
    {
        using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<Dictionary<string, string?>>(TestContext.Current.CancellationToken))!;
    }

    [Theory]
    [InlineData("/minimal")]
    [InlineData("/controller/bound")]
    [InlineData("/controller/accessor")]
    public async Task EveryWayOfReadingTheSnapshot_SeesTheCurrentRequest(string path)
    {
        var body = await Read(Request(path, "Bearer " + Voucher("consumer-1")));

        body.Should().Equal(new Dictionary<string, string?>
        {
            ["consumer"] = "consumer-1",
            ["path"] = path,
            ["ip"] = "127.0.0.1"
        });
    }

    [Theory]
    [InlineData("Bearer")]
    [InlineData("Bearer not-a-token")]
    [InlineData("Bearer a.b.c")]
    [InlineData("Basic dXNlcjpwYXNz")]
    public async Task AnUnusableAuthorizationHeader_DoesNotFailTheRequest(string authorization)
    {
        var body = await Read(Request("/minimal", authorization));

        body["consumer"].Should().BeNull();
        body["path"].Should().Be("/minimal");
    }

    [Fact]
    public async Task AnExcludedPath_IsServedWithoutASnapshot()
    {
        var body = await _client.GetStringAsync("/health", TestContext.Current.CancellationToken);

        body.Should().Be("no snapshot");
    }

    [Fact]
    public async Task ConcurrentRequests_NeverSeeEachOthersCaller()
    {
        var expected = Enumerable.Range(0, 100).Select(i => $"consumer-{i}").ToList();

        var bodies = await Task.WhenAll(expected.Select(id => Read(Request("/controller/accessor", "DPoP " + Voucher(id)))));

        bodies.Select(body => body["consumer"]).Should().Equal(expected);
    }
}

/// <summary>Reads the snapshot in the two ways available to a controller.</summary>
[ApiController]
[Route("controller")]
public sealed class HttpServerTestController : ControllerBase
{
    [HttpGet("bound")]
    public IActionResult Bound([FromPdndMetadata] PdndCallerMetadata metadata) => Ok(HttpServerTests.Summary(metadata));

    [HttpGet("accessor")]
    public IActionResult Accessor([FromServices] IPdndMetadataAccessor accessor) => Ok(HttpServerTests.Summary(accessor.Current));
}
