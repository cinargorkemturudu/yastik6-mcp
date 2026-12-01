using System.Net;
using System.Text;
using Yastik6.Mcp.Tools;

namespace Yastik6.Mcp.Tests;

public class PriceHistoryTests
{
    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            LastRequest = request;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static Yastik6Client ClientFor(StubHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://example.test") });

    private static PricePoint[] Points(int count) =>
        Enumerable.Range(0, count).Select(i => new PricePoint(DateTimeOffset.UnixEpoch.AddMinutes(15 * i), 100 + i)).ToArray();

    [Fact]
    public async Task Response_deserialises_into_points()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            """{"productCode":"GRAM_ALTIN","range":0,"points":[{"timestampUtc":"2026-11-30T10:06:27+00:00","price":6071.75},{"timestampUtc":"2026-11-30T10:21:27+00:00","price":6073.22}]}""");

        var history = await ClientFor(handler).GetHistoryAsync("GRAM_ALTIN", "Day");

        Assert.Equal("GRAM_ALTIN", history.ProductCode);
        Assert.Equal([6071.75m, 6073.22m], history.Points.Select(p => p.Price));
    }

    [Fact]
    public async Task Product_code_is_escaped_in_the_url()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"productCode":"x","range":1,"points":[]}""");

        await ClientFor(handler).GetHistoryAsync("USDTRY=X/../health", "Week");

        Assert.Equal("/api/public/history/USDTRY%3DX%2F..%2Fhealth", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.Equal("?range=Week", handler.LastRequest.RequestUri.Query);
        Assert.Equal(HttpMethod.Get, handler.LastRequest.Method);
    }

    [Fact]
    public async Task Unknown_code_throws_instead_of_returning_garbage()
    {
        var client = ClientFor(new StubHandler(HttpStatusCode.NotFound, "[]"));

        var error = await Assert.ThrowsAsync<ApiException>(() => client.GetHistoryAsync("NOPE", "Day"));

        Assert.Equal(HttpStatusCode.NotFound, error.Status);
    }

    [Fact]
    public async Task Tool_thins_long_series_and_keeps_first_and_last()
    {
        var body = System.Text.Json.JsonSerializer.Serialize(new PriceHistory("GRAM_ALTIN", 2, Points(2880)));
        var tool = new PriceHistoryTool(ClientFor(new StubHandler(HttpStatusCode.OK, body)));

        var history = await tool.GetPriceHistory("GRAM_ALTIN", PriceRange.Month, 50);

        Assert.Equal(50, history.Points.Count);
        Assert.Equal(100m, history.Points[0].Price);
        Assert.Equal(100m + 2879, history.Points[^1].Price);
    }

    [Fact]
    public void Short_series_is_returned_unchanged()
    {
        var points = Points(5);

        Assert.Same(points, PriceHistoryTool.Thin(points, 100));
    }

    [Fact]
    public async Task Tool_turns_api_errors_into_mcp_errors()
    {
        var tool = new PriceHistoryTool(ClientFor(new StubHandler(HttpStatusCode.NotFound, "[]")));

        await Assert.ThrowsAsync<ModelContextProtocol.McpException>(() => tool.GetPriceHistory("NOPE"));
    }
}
