using System.ComponentModel;
using System.Text.Json.Serialization;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Yastik6.Mcp.Tools;

/// <summary>A closed list in the tool schema, so the model cannot send a range the API rejects.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PriceRange
{
    Day,
    Week,
    Month,
}

[McpServerToolType]
public sealed class PriceHistoryTool(Yastik6Client client)
{
    [McpServerTool(Name = "get_price_history", ReadOnly = true)]
    [Description("Price history for one asset (one point about every 15 minutes), e.g. to describe a trend. Use list_product_codes for valid codes.")]
    public async Task<PriceHistory> GetPriceHistory(
        [Description("Single asset, e.g. GRAM_ALTIN, USDTRY=X, BTC-USD, THYAO.IS")] string productCode,
        [Description("How far back to look: Day, Week or Month")] PriceRange range = PriceRange.Day,
        [Description("Thin the series to at most this many evenly spaced points (2-500); keeps the first and last point")] int maxPoints = 100,
        CancellationToken ct = default)
    {
        try
        {
            var history = await client.GetHistoryAsync(productCode, range.ToString(), ct);
            return history with { Points = Thin(history.Points, Math.Clamp(maxPoints, 2, 500)) };
        }
        catch (ApiException e)
        {
            throw new McpException(e.Message);
        }
    }

    public static IReadOnlyList<PricePoint> Thin(IReadOnlyList<PricePoint> points, int maxPoints)
    {
        if (points.Count <= maxPoints)
        {
            return points;
        }

        // Evenly spaced indexes from the first to the last point.
        return Enumerable.Range(0, maxPoints)
            .Select(i => points[(int)Math.Round(i * (points.Count - 1) / (double)(maxPoints - 1))])
            .ToList();
    }
}
