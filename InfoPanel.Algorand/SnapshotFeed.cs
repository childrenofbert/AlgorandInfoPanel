using System.Text;
using System.Text.Json;

namespace InfoPanel.Algorand;

/// <summary>
/// Writes the status InfoPanel already fetched. No extra node calls, no tokens.
/// A failed write must never disturb the plugin or the node.
/// </summary>
internal static class SnapshotFeed
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string FilePath()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string dir = Path.Combine(root, "node-visualizer");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "infopanel-snapshot.json");
    }

    public static void Write(SnapshotPayload payload)
    {
        try
        {
            string path = FilePath();
            string tmp = path + ".tmp";
            string json = JsonSerializer.Serialize(payload, JsonOptions);
            File.WriteAllText(tmp, json, Encoding.UTF8);
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            // A failed snapshot must never disturb the plugin or the node.
        }
    }

    public static void WriteClosed()
    {
        Write(new SnapshotPayload
        {
            UpdatedUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            PluginVersion = "1.9.21",
            Open = false,
            Status = "Closed",
        });
    }
}

internal sealed class SnapshotPayload
{
    public long UpdatedUnixMs { get; set; }
    public string PluginVersion { get; set; } = "1.9.21";
    public bool Open { get; set; } = true;
    public bool HealthOk { get; set; }
    public bool Ready { get; set; }
    public bool CatchingUp { get; set; }
    public bool NodeSettled { get; set; }
    public string Status { get; set; } = "Stopped";
    public long LastRound { get; set; }
    public long CatchupNs { get; set; }
    public long LastHeartbeat { get; set; }
    public long LastVote { get; set; }
    public long StakeMicro { get; set; }
    public bool StakeKnown { get; set; }
    public bool? IncentiveEligible { get; set; }
    public long NextVersionRound { get; set; }
    public bool NextVersionSupported { get; set; } = true;
    public string NextVersion { get; set; } = "";
    public long OnlineMicro { get; set; }
    public bool SupplyKnown { get; set; }
    public float KeyDays { get; set; }
    public string KeyDate { get; set; } = "—";
    public List<SnapshotKey> Keys { get; set; } = [];
}

internal sealed class SnapshotKey
{
    public string Address { get; set; } = "";
    public long FirstValid { get; set; }
    public long LastValid { get; set; }
    public long LastVote { get; set; }
}
