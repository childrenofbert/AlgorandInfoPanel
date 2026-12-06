using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;

namespace InfoPanel.Algorand;

internal readonly record struct FoundBlock(long Round, long Unix, long PayoutMicro);

/// <summary>
/// Asks a public indexer for blocks this account proposed. Used to fill gaps
/// while InfoPanel was closed. Not part of the two-second loop.
/// </summary>
internal sealed class ProposalLookup : IDisposable
{
    private static readonly string[] Hosts =
    [
        "https://mainnet-idx.algonode.cloud",
        "https://mainnet-idx.algonode.network",
    ];

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };

    public ProposalLookup()
    {
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("InfoPanel-Algorand", "1.8"));
    }

    public async Task<List<FoundBlock>?> SinceAsync(string address, DateTimeOffset after, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(address))
            return null;

        foreach (string host in Hosts)
        {
            var found = new List<FoundBlock>();
            if (await ReadHostAsync(host, address, after, found, cancellationToken))
                return found;
        }

        return null;
    }

    private async Task<bool> ReadHostAsync(
        string host,
        string address,
        DateTimeOffset after,
        List<FoundBlock> found,
        CancellationToken cancellationToken)
    {
        string when = after.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        string? next = null;
        long newest = 0;

        for (int page = 0; page < 40; page++)
        {
            string url = host + "/v2/block-headers?proposers=" + Uri.EscapeDataString(address)
                + "&after-time=" + Uri.EscapeDataString(when)
                + "&limit=500";
            if (!string.IsNullOrEmpty(next))
                url += "&next=" + Uri.EscapeDataString(next);

            JsonDocument? doc;
            try
            {
                using var response = await _http.SendAsync(new HttpRequestMessage(HttpMethod.Get, url), cancellationToken);
                if (!response.IsSuccessStatusCode)
                    return false;
                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return false;
            }

            using (doc)
            {
                if (!doc.RootElement.TryGetProperty("blocks", out var blocks) || blocks.ValueKind != JsonValueKind.Array)
                    return false;

                int count = 0;
                long pageNewest = newest;
                foreach (var block in blocks.EnumerateArray())
                {
                    count++;
                    long round = ReadLong(block, "round");
                    long unix = ReadLong(block, "timestamp");
                    if (round <= 0 || unix <= 0)
                        continue;
                    if (block.TryGetProperty("proposer", out var proposer)
                        && proposer.ValueKind == JsonValueKind.String
                        && !string.Equals(proposer.GetString(), address, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    long payout = ReadLong(block, "proposer-payout");
                    found.Add(new FoundBlock(round, unix, payout));
                    if (round > pageNewest)
                        pageNewest = round;
                }

                if (count == 0 || pageNewest <= newest)
                    return true;
                newest = pageNewest;

                if (!doc.RootElement.TryGetProperty("next-token", out var token)
                    || token.ValueKind != JsonValueKind.String)
                {
                    return true;
                }

                string? step = token.GetString();
                if (string.IsNullOrEmpty(step) || step == next)
                    return true;
                next = step;
            }

            await Task.Delay(200, cancellationToken);
        }

        return true;
    }

    private static long ReadLong(JsonElement item, string name)
    {
        return item.TryGetProperty(name, out var value) && value.TryGetInt64(out long number) ? number : 0;
    }

    public void Dispose() => _http.Dispose();
}
