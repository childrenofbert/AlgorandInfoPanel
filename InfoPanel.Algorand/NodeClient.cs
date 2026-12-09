using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace InfoPanel.Algorand;

internal sealed class NodeClient : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(2) };
    private readonly HttpClient _slow = new() { Timeout = TimeSpan.FromSeconds(12) };

    public NodeClient()
    {
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("InfoPanel-Algorand", "1.0"));
    }

    public static string FindDataDirectory(string? overridePath)
    {
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            string full = Path.GetFullPath(overridePath.Trim());
            if (Directory.Exists(full))
                return full;
        }

        if (OperatingSystem.IsWindows())
            return WindowsDataDirectory();

        return LinuxDataDirectory();
    }

    private static string WindowsDataDirectory()
    {
        string root = Environment.GetEnvironmentVariable("FUNC_DATA_DIR") is { Length: > 0 } env
            ? env
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "func");
        return Path.Combine(FollowPointer(root), "algorand");
    }

    private static string LinuxDataDirectory()
    {
        // The running node's own -d path. FUNC does not use the home folder;
        // its service starts algod with the real data directory.
        string? live = DataDirectoryFromAlgod();
        if (!string.IsNullOrWhiteSpace(live))
            return live;

        string? algorandData = Environment.GetEnvironmentVariable("ALGORAND_DATA");
        if (!string.IsNullOrWhiteSpace(algorandData) && LooksLikeData(algorandData))
            return algorandData;

        string funcRoot = Environment.GetEnvironmentVariable("FUNC_DATA_DIR") is { Length: > 0 } func
            ? func
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "func");
        string fromFunc = ResolveNodeFolder(funcRoot);
        if (LooksLikeData(fromFunc))
            return fromFunc;
        if (LooksLikeData(Path.Combine(funcRoot, "algorand")))
            return Path.Combine(funcRoot, "algorand");

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] candidates =
        [
            "/usr/share/func",
            Path.Combine(home, ".algorand"),
            Path.Combine(home, "node", "data"),
            Path.Combine(home, "algorand", "data"),
            Path.Combine(home, ".func"),
            Path.Combine(home, ".local", "share", "func"),
            "/var/lib/algorand",
            "/var/lib/func",
        ];
        foreach (string candidate in candidates)
        {
            string resolved = ResolveNodeFolder(candidate);
            if (LooksLikeData(resolved))
                return resolved;
            if (LooksLikeData(candidate))
                return candidate;
        }

        return fromFunc;
    }

    /// <summary>
    /// Reads the data directory from the running algod process. The command line is
    /// not the API token; it is the folder path FUNC passed with -d.
    /// </summary>
    private static string? DataDirectoryFromAlgod()
    {
        string? other = null;
        try
        {
            foreach (string dir in Directory.EnumerateDirectories("/proc"))
            {
                if (!int.TryParse(Path.GetFileName(dir), out _))
                    continue;

                string comm;
                try
                {
                    comm = File.ReadAllText(Path.Combine(dir, "comm")).Trim();
                }
                catch
                {
                    continue;
                }

                if (comm is not ("algod" or "algod.exe"))
                    continue;

                string? path = DataArgument(dir);
                if (string.IsNullOrWhiteSpace(path))
                    continue;
                if (path.Contains("algorand", StringComparison.OrdinalIgnoreCase))
                    return path;
                other ??= path;
            }
        }
        catch
        {
            return other;
        }

        return other;
    }

    private static string? DataArgument(string procDir)
    {
        byte[] raw;
        try
        {
            raw = File.ReadAllBytes(Path.Combine(procDir, "cmdline"));
        }
        catch
        {
            return null;
        }

        string[] args = Encoding.UTF8.GetString(raw).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < args.Length; i++)
        {
            string path;
            if (args[i] is "-d" or "--datadir")
            {
                if (i + 1 >= args.Length)
                    return null;
                path = args[i + 1];
            }
            else if (args[i].StartsWith("-d=", StringComparison.Ordinal) || args[i].StartsWith("--datadir=", StringComparison.Ordinal))
            {
                path = args[i].Split('=', 2)[1];
            }
            else
            {
                continue;
            }

            if (!Path.IsPathRooted(path))
            {
                try
                {
                    path = Path.GetFullPath(path, Path.Combine(procDir, "cwd"));
                }
                catch
                {
                    return null;
                }
            }

            return path;
        }

        return null;
    }

    /// <summary>True when the node folder is there but this user is not allowed to read its token.</summary>
    public static bool TokenBlocked(string dataDirectory)
    {
        bool sawFile = false;
        foreach (string name in new[] { "algod.admin.token", "algod.token" })
        {
            string path = Path.Combine(dataDirectory, name);
            try
            {
                if (!File.Exists(path))
                    continue;
                sawFile = true;
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return true;
            }
            catch (IOException)
            {
                return true;
            }
            catch
            {
                return true;
            }
        }

        try
        {
            return !sawFile && !Directory.Exists(dataDirectory);
        }
        catch
        {
            return true;
        }
    }

    private static string ResolveNodeFolder(string root)
    {
        string parent = FollowPointer(root);
        string nested = Path.Combine(parent, "algorand");
        if (LooksLikeData(nested))
            return nested;
        if (LooksLikeData(parent))
            return parent;
        return nested;
    }

    private static string FollowPointer(string root)
    {
        string pointer = Path.Combine(root, "algorand.data");
        if (!File.Exists(pointer))
            return root;

        string text = File.ReadAllText(pointer).Trim();
        return text.Length > 0 ? text : root;
    }

    private static bool LooksLikeData(string dir) =>
        Directory.Exists(dir)
        && (File.Exists(Path.Combine(dir, "algod.admin.token"))
            || File.Exists(Path.Combine(dir, "algod.token"))
            || File.Exists(Path.Combine(dir, "algod.net")));

    public static bool ServiceIsRunning()
    {
        if (OperatingSystem.IsLinux())
            return LinuxNodeIsRunning();

        try
        {
            var start = new ProcessStartInfo
            {
                FileName = "sc.exe",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            start.ArgumentList.Add("query");
            start.ArgumentList.Add("Algorand Node");
            using var process = Process.Start(start);
            if (process == null)
                return false;
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(2000);
            return output.Contains("RUNNING", StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }

    private static bool LinuxNodeIsRunning()
    {
        try
        {
            foreach (string dir in Directory.EnumerateDirectories("/proc"))
            {
                if (!int.TryParse(Path.GetFileName(dir), out _))
                    continue;
                string comm = File.ReadAllText(Path.Combine(dir, "comm")).Trim();
                if (comm is "algod" or "algod.exe")
                    return true;
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    public async Task<NodeSnapshot?> ReadAsync(string dataDirectory, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(dataDirectory))
            return null;

        string? token = ReadToken(dataDirectory);
        int port = ReadPort(dataDirectory);
        if (string.IsNullOrEmpty(token) || port <= 0)
            return null;

        string root = $"http://127.0.0.1:{port}";
        bool health = await GetOkAsync(root + "/health", token, cancellationToken);
        bool ready = health && await GetOkAsync(root + "/ready", token, cancellationToken);
        using var status = await GetJsonAsync(root + "/v2/status", token, cancellationToken);
        if (status == null)
            return new NodeSnapshot(health, ready, 0, false, [], port, 0, 0, false, 0, null, 0, true, "", 0, false);

        long round = status.RootElement.TryGetProperty("last-round", out var lastRound) && lastRound.TryGetInt64(out long parsedRound)
            ? parsedRound
            : 0;
        long catchupNs = status.RootElement.TryGetProperty("catchup-time", out var catchup) && catchup.TryGetInt64(out long parsedCatchup)
            ? parsedCatchup
            : 0;
        bool catchingUp = catchupNs > 0;
        long nextRound = GetLong(status.RootElement, "next-version-round");
        bool nextSupported = !status.RootElement.TryGetProperty("next-version-supported", out var supported)
            || supported.ValueKind != JsonValueKind.False;
        string nextVersion = status.RootElement.TryGetProperty("next-version", out var version) && version.ValueKind == JsonValueKind.String
            ? version.GetString() ?? ""
            : "";
        // Participation is a short in-memory list and supplies the last vote.
        // Account and supply open the ledger, so they wait until the node has caught up.
        var parts = await ReadParticipationAsync(root, token, cancellationToken);
        long heartbeat = 0;
        long stakeMicro = 0;
        bool stakeKnown = false;
        bool? eligible = null;
        long onlineMicro = 0;
        bool supplyKnown = false;
        if (ready && !catchingUp)
        {
            (heartbeat, stakeMicro, stakeKnown, eligible) = await ReadAccountsAsync(root, token, parts, cancellationToken);
            (onlineMicro, supplyKnown) = await ReadSupplyAsync(root, token, cancellationToken);
        }
        return new NodeSnapshot(
            health, ready, round, catchingUp, parts, port, heartbeat, stakeMicro, stakeKnown,
            catchupNs, eligible, nextRound, nextSupported, nextVersion, onlineMicro, supplyKnown);
    }

    public async Task<BlockReward?> ReadBlockAsync(string dataDirectory, long round, CancellationToken cancellationToken)
    {
        string? token = ReadToken(dataDirectory);
        int port = ReadPort(dataDirectory);
        if (string.IsNullOrEmpty(token) || port <= 0)
            return null;

        using var doc = await GetJsonAsync($"http://127.0.0.1:{port}/v2/blocks/{round}?format=json", token, cancellationToken);
        if (doc == null)
            return null;

        JsonElement block = doc.RootElement;
        if (block.TryGetProperty("block", out var inner))
            block = inner;

        string? proposer = FirstString(block, "prp", "proposer");
        long payout = FirstInt(block, "pp", "proposer-payout");
        return new BlockReward(proposer, payout);
    }

    public async Task<decimal?> ReadPriceAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var doc = await GetPublicJsonAsync("https://api.coinbase.com/v2/prices/ALGO-USD/spot", cancellationToken);
            if (doc != null
                && doc.RootElement.TryGetProperty("data", out var data)
                && data.TryGetProperty("amount", out var amount)
                && decimal.TryParse(amount.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var coinbase))
            {
                return coinbase;
            }
        }
        catch
        {
            // Fall through to the backup quote.
        }

        try
        {
            using var doc = await GetPublicJsonAsync("https://api.kraken.com/0/public/Ticker?pair=ALGOUSD", cancellationToken);
            if (doc == null || !doc.RootElement.TryGetProperty("result", out var result))
                return null;
            foreach (var pair in result.EnumerateObject())
            {
                if (!pair.Value.TryGetProperty("c", out var close) || close.GetArrayLength() == 0)
                    continue;
                if (decimal.TryParse(close[0].GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var kraken))
                    return kraken;
            }
        }
        catch
        {
            return null;
        }

        return null;
    }

    private async Task<List<PartKey>> ReadParticipationAsync(string root, string token, CancellationToken cancellationToken)
    {
        var list = new List<PartKey>();
        using var doc = await GetJsonAsync(root + "/v2/participation", token, cancellationToken);
        if (doc == null || doc.RootElement.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var item in doc.RootElement.EnumerateArray())
        {
            string address = item.TryGetProperty("address", out var addr) ? addr.GetString() ?? "" : "";
            if (address.Length == 0)
                continue;
            list.Add(new PartKey(
                address,
                GetLong(item, "effective-first-valid"),
                GetLong(item, "effective-last-valid"),
                GetLong(item, "last-vote")));
        }

        return list;
    }

    private async Task<(long Heartbeat, long StakeMicro, bool StakeKnown, bool? Eligible)> ReadAccountsAsync(string root, string token, IReadOnlyList<PartKey> keys, CancellationToken cancellationToken)
    {
        long newest = 0;
        long stake = 0;
        bool known = false;
        bool? eligible = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in keys)
        {
            if (key.Address.Length == 0 || !seen.Add(key.Address))
                continue;
            using var doc = await GetJsonAsync(root + "/v2/accounts/" + Uri.EscapeDataString(key.Address), token, cancellationToken);
            if (doc == null)
                continue;
            known = true;
            stake += GetLong(doc.RootElement, "amount");
            long value = GetLong(doc.RootElement, "last-heartbeat");
            if (value > newest)
                newest = value;
            if (doc.RootElement.TryGetProperty("incentive-eligible", out var flag)
                && flag.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                bool isEligible = flag.GetBoolean();
                eligible = eligible is null ? isEligible : eligible.Value && isEligible;
            }
        }

        return (newest, stake, known, eligible);
    }

    private async Task<(long Online, bool Known)> ReadSupplyAsync(string root, string token, CancellationToken cancellationToken)
    {
        using var doc = await GetJsonAsync(root + "/v2/ledger/supply", token, cancellationToken);
        if (doc == null)
            return (0, false);
        long online = GetLong(doc.RootElement, "online-money");
        return (online, online > 0);
    }

    private async Task<bool> GetOkAsync(string url, string token, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("X-Algo-API-Token", token);
            using var response = await _http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    private async Task<JsonDocument?> GetJsonAsync(string url, string token, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("X-Algo-API-Token", token);
            using var response = await _http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        }
        catch
        {
            return null;
        }
    }

    private async Task<JsonDocument?> GetPublicJsonAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await _http.SendAsync(new HttpRequestMessage(HttpMethod.Get, url), cancellationToken);
        if (!response.IsSuccessStatusCode)
            return null;
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    }

    private static string? ReadToken(string dataDirectory)
    {
        foreach (var name in new[] { "algod.admin.token", "algod.token" })
        {
            try
            {
                string path = Path.Combine(dataDirectory, name);
                if (!File.Exists(path))
                    continue;
                string token = File.ReadAllText(path).Trim();
                if (token.Length > 0)
                    return token;
            }
            catch
            {
                // The next file may still be readable.
            }
        }

        return null;
    }

    private static int ReadPort(string dataDirectory)
    {
        try
        {
            string configPath = Path.Combine(dataDirectory, "config.json");
            if (File.Exists(configPath))
            {
                var match = Regex.Match(File.ReadAllText(configPath), "\"EndpointAddress\"\\s*:\\s*\"([^\"]+)\"");
                if (match.Success && TryPort(match.Groups[1].Value, out int fromConfig))
                    return fromConfig;
            }
        }
        catch
        {
            // Fall through to algod.net.
        }

        try
        {
            string netPath = Path.Combine(dataDirectory, "algod.net");
            if (File.Exists(netPath) && TryPort(File.ReadAllText(netPath).Trim(), out int fromNet))
                return fromNet;
        }
        catch
        {
            return 0;
        }

        return 0;
    }

    private static bool TryPort(string endpoint, out int port)
    {
        port = 0;
        int colon = endpoint.LastIndexOf(':');
        if (colon < 0 || colon == endpoint.Length - 1)
            return false;
        return int.TryParse(endpoint[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out port) && port is > 0 and <= 65535;
    }

    private static long GetLong(JsonElement item, string name)
    {
        return item.TryGetProperty(name, out var value) && value.TryGetInt64(out long number) ? number : 0;
    }

    private static string? FirstString(JsonElement item, params string[] names)
    {
        foreach (var name in names)
        {
            if (item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
                return value.GetString();
        }

        return null;
    }

    private static long FirstInt(JsonElement item, params string[] names)
    {
        foreach (var name in names)
        {
            if (item.TryGetProperty(name, out var value) && value.TryGetInt64(out long number))
                return number;
        }

        return 0;
    }

    public async Task<NodeBuild?> ReadBuildAsync(string dataDirectory, CancellationToken cancellationToken)
    {
        string? token = ReadToken(dataDirectory);
        int port = ReadPort(dataDirectory);
        if (string.IsNullOrEmpty(token) || port <= 0)
            return null;

        using var doc = await GetJsonAsync($"http://127.0.0.1:{port}/versions", token, cancellationToken);
        if (doc == null || !doc.RootElement.TryGetProperty("build", out var build))
            return null;

        int major = (int)GetLong(build, "major");
        int minor = (int)GetLong(build, "minor");
        int number = (int)GetLong(build, "build_number");
        if (major <= 0 && minor <= 0)
            return null;
        return new NodeBuild(major, minor, number);
    }

    public async Task<NodeBuild?> ReadLatestReleaseAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/algorand/go-algorand/releases/latest");
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("InfoPanel-Algorand", "1.9"));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using var response = await _slow.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            if (!doc.RootElement.TryGetProperty("tag_name", out var tag))
                return null;
            return ParseBuild(tag.GetString());
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        _http.Dispose();
        _slow.Dispose();
    }

    private static NodeBuild? ParseBuild(string? tag)
    {
        if (string.IsNullOrEmpty(tag))
            return null;
        var match = Regex.Match(tag, @"(\d+)\.(\d+)\.(\d+)");
        if (!match.Success)
            return null;
        return new NodeBuild(
            int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture));
    }
}

internal sealed record NodeSnapshot(
    bool HealthOk,
    bool Ready,
    long LastRound,
    bool CatchingUp,
    IReadOnlyList<PartKey> Keys,
    int Port,
    long LastHeartbeat,
    long StakeMicro,
    bool StakeKnown,
    long CatchupNs,
    bool? IncentiveEligible,
    long NextVersionRound,
    bool NextVersionSupported,
    string NextVersion,
    long OnlineMicro,
    bool SupplyKnown);

internal readonly record struct PartKey(string Address, long FirstValid, long LastValid, long LastVote);

internal readonly record struct NodeBuild(int Major, int Minor, int Build)
{
    public string Text => $"{Major}.{Minor}.{Build}";

    public bool IsNewerThan(NodeBuild other)
    {
        if (Major != other.Major)
            return Major > other.Major;
        if (Minor != other.Minor)
            return Minor > other.Minor;
        return Build > other.Build;
    }
}

internal readonly record struct BlockReward(string? Proposer, long PayoutMicro);
