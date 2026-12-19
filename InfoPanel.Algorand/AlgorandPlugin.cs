using System.Diagnostics;
using System.Globalization;
using InfoPanel.Plugins;
using InfoPanel.Plugins.Graphics;
using SkiaSharp;

namespace InfoPanel.Algorand;

public sealed class AlgorandPlugin : BasePlugin, IPluginImageProvider, IPluginConfigurable
{
    private static readonly (Period Period, string Id, string Name)[] Periods =
    [
        (Period.Hour, "hour", "past hour"),
        (Period.Day, "day", "past 24 hours"),
        (Period.Week, "week", "past 7 days"),
        (Period.Month, "month", "past 30 days"),
        (Period.Quarter, "quarter", "past 90 days"),
        (Period.Year, "year", "past 365 days"),
    ];

    private static readonly string[] LookLabels =
    [
        "Teal and gold", "Gold", "Ice", "Ember", "Plain",
        "Burst", "Medal", "Ribbon", "Confetti", "Ticket", "Spotlight", "Custom picture",
    ];
    private static readonly string[] IntroLabels = ["Fade", "Pop", "Rise", "Drop", "Zoom", "Slide in", "Snap"];
    private static readonly string[] OutroLabels = ["Fade", "Shrink", "Fall", "Zoom out", "Slide out", "Snap"];
    private static readonly string[] LengthLabels = ["Short", "Normal", "Long"];
    private static readonly string[] TimeFormats = ["12h 28m", "12h 28m 10s", "748 min", "12:28:10"];
    private static readonly string[] ClockUnits = ["MHz", "GHz"];

    private readonly PluginText _block = new("block", "Current block", "—");
    private readonly PluginText _status = new("status", "Status", "Stopped");
    private readonly PluginText _mood = new("mood", "Mood", "—");
    private readonly PluginSensor _stake = new("stake", "Current stake", 0, "ALGO");
    private readonly PluginText _stakeUsd = new("stake-usd", "Stake in dollars", "—");
    private readonly PluginText _heartbeat = new("heartbeat-age", "Time since heartbeat", "—");
    private readonly PluginText _voteAge = new("vote-age", "Time since last vote", "—");
    private readonly PluginSensor _voteCoverage = new("vote-coverage", "Vote coverage", 0, "%");
    private readonly PluginText _incentive = new("incentive", "Incentive eligible", "—");
    private readonly PluginText _behind = new("behind", "Seconds behind", "—");
    private readonly PluginText _upgrade = new("upgrade", "Upgrade due", "—");
    private readonly PluginText _blockTime = new("block-time", "Block time", "—");
    private readonly PluginText _price = new("price", "ALGO price", "—");
    private readonly PluginText _changeHour = new("price-change-hour", "Change past hour", "—");
    private readonly PluginText _changeDay = new("price-change-day", "Change past 24 hours", "—");
    private readonly PluginText _changeWeek = new("price-change-week", "Change past 7 days", "—");
    private readonly PluginText _changeMonth = new("price-change-month", "Change past 30 days", "—");
    private readonly PluginText _changeYear = new("price-change-year", "Change past 365 days", "—");
    private readonly PluginText _reward = new("last-reward", "Last reward", "—");
    private readonly PluginText _payoutUsd = new("payout-usd", "Last payout in dollars", "—");
    private readonly PluginText _sinceBlock = new("since-block", "Time since last block", "—");
    private readonly PluginSensor _keyDays = new("key-days", "Key days left", 0, " days");
    private readonly PluginText _keyDate = new("key-date", "Key expiry", "—");
    private readonly PluginText _nodeVersion = new("node-version", "Node version", "—");
    private readonly PluginSensor[] _votes = CreateCounters("votes", "Votes");
    private readonly PluginSensor[] _proposed = CreateCounters("proposed", "Blocks proposed");
    private readonly PluginSensor[] _created = CreateCounters("created", "Blocks created");
    private readonly PluginSensor[] _winRate = CreateCounters("win", "Win rate", "%");
    private readonly PluginText _earnedDay = new("earned-day", "Earned past 24 hours", "—");
    private readonly PluginText _earnedWeek = new("earned-week", "Earned past 7 days", "—");
    private readonly PluginText _earnedMonth = new("earned-month", "Earned past 30 days", "—");
    private readonly PluginText _earnedDayUsd = new("earned-day-usd", "Earned past 24 hours in dollars", "—");
    private readonly PluginText _earnedWeekUsd = new("earned-week-usd", "Earned past 7 days in dollars", "—");
    private readonly PluginText _earnedMonthUsd = new("earned-month-usd", "Earned past 30 days in dollars", "—");
    private readonly PluginText _earnedQuarterUsd = new("earned-quarter-usd", "Earned past 90 days in dollars", "—");
    private readonly PluginText _earnedYearUsd = new("earned-year-usd", "Earned past year in dollars", "—");
    private readonly PluginText _earnedAllUsd = new("earned-all-usd", "Earned all time in dollars", "—");
    private readonly PluginSensor _createdAll = new("created-all", "All-time blocks", 0);
    private readonly PluginText _earnedAll = new("earned-all", "All-time earned", "—");
    private readonly PluginSensor _expectedDay = new("expected-day", "Expected past 24 hours", 0);
    private readonly PluginSensor _expectedWeek = new("expected-week", "Expected past 7 days", 0);
    private readonly PluginSensor _expectedMonth = new("expected-month", "Expected past 30 days", 0);
    private readonly PluginText _luck = new("luck-today", "Luck today", "—");
    private readonly PluginSensor _noBlock = new("no-block", "No block probability", 0, "%");
    private readonly PluginText _blockGap = new("block-gap", "Expected between blocks", "—");
    private readonly PluginText _nextBlock = new("next-block", "Next block", "—");
    private readonly PluginSensor _hourChance = new("hour-chance", "Chance of a block this hour", 0, "%");
    private readonly PluginSensor _apyWeek = new("apy-week", "APY past 7 days", 0, "%");
    private readonly PluginSensor _apyMonth = new("apy-month", "APY past 30 days", 0, "%");
    private readonly PluginSensor _apyQuarter = new("apy-quarter", "APY past 90 days", 0, "%");
    private readonly PluginSensor _apyYear = new("apy-year", "APY past 365 days", 0, "%");
    private readonly PluginSensor _streak = new("streak", "Payout streak", 0, " days");
    private readonly PluginText _onlineStake = new("online-stake", "Online stake", "—");
    private readonly PluginText _share = new("stake-share", "Your share of online stake", "—");
    private readonly PluginText _cpuClock = new("clock", "Highest core clock", "—");
    private readonly PluginSensor _diskUsed = new("disk-used", "Node data size", 0, "GB");
    private readonly PluginSensor _diskFree = new("disk-free", "Free space on node drive", 0, "GB");

    private readonly NodeClient _node = new();
    private readonly ProposalLookup _proposals = new();
    private readonly StatsStore _stats = new();
    private readonly RewardPainter _painter = new();
    private readonly CelebrationPicture _picture = new();
    private readonly PriceHistory _prices = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly object _priceGate = new();

    private IPluginImageWriter? _rewardWriter;
    private readonly Dictionary<string, IPluginImageWriter> _chartWriters = [];
    private DateTime _lastChartUtc = DateTime.MinValue;
    private string _dataFolder = "";
    private bool _celebration = true;
    private string _lookLabel = "Teal and gold";
    private string _introLabel = "Fade";
    private string _outroLabel = "Fade";
    private string _lengthLabel = "Normal";
    private string _timeFormat = "12h 28m";
    private string _clockUnit = "MHz";
    private string _colorSynced = "green";
    private string _colorSyncing = "yellow";
    private string _colorStopped = "red";
    private string _colorNoAccess = "red";
    private SKColor _syncedColor = new(61, 220, 120);
    private SKColor _syncingColor = new(245, 196, 54);
    private SKColor _stoppedColor = new(255, 84, 84);
    private SKColor _noAccessColor = new(255, 84, 84);
    private float _cpuMhz;
    private string _typedPicture = "";
    private string _chosenPicture = CelebrationFile.Load();
    private CelebrationLook _look = CelebrationLook.TealGold;

    private string? _activeDataDir;
    private Task? _scanTask;
    private Task? _priceTask;
    private Task? _historyTask;
    private Task? _versionTask;
    private Task? _diskTask;
    private volatile string[] _addresses = [];
    private volatile bool _scanDone;
    private DateTime _lastPollUtc = DateTime.MinValue;
    private DateTime _lastRefreshUtc = DateTime.MinValue;
    private DateTime _lastSaveUtc = DateTime.MinValue;
    private long _seenRound;
    private double _roundSeconds = 2.9;
    private DateTime _roundSampleUtc;
    private long _roundSample;
    private List<PartKey> _keys = [];
    private string _priceText = "—";
    private decimal _priceUsd;
    private readonly RoundClock _heartbeatClock = new();
    private readonly RoundClock _voteClock = new();
    private bool _paceKnown;
    private long _stakeMicro;
    private bool _stakeKnown;
    private long _onlineMicro;
    private bool _supplyKnown;
    private bool? _eligible;
    private long _catchupNs;
    private bool _statusKnown;
    private volatile bool _pollSeen;
    private volatile bool _algodRunning;
    private volatile bool _nodeSettled;
    private bool _logLive;
    private long _statusRound;
    private long _nextRound;
    private bool _nextSupported = true;
    private string _nextVersion = "";
    private bool _luckKnown;
    private double _luckDelta;
    private readonly Queue<VoteMark> _voteMarks = new();
    private readonly HashSet<long> _proposedRounds = new();
    private readonly object _proposalGate = new();
    private long _voteMarkRound = -1;
    private string _versionText = "—";
    private long _diskUsedBytes = -1;
    private long _diskFreeBytes = -1;

    private FanfareKind _fanfare = FanfareKind.None;
    private DateTime _fanfareStartUtc;
    private double _fanfareSeconds = 4.2;
    private double _fanfareAlgo;
    private bool _idleDrawn;

    public AlgorandPlugin()
        : base("algorand-node", "Algorand", "Live block, status, votes, proposals, rewards, and ALGO price from the node on this PC.")
    {
    }

    public override TimeSpan UpdateInterval => TimeSpan.FromMilliseconds(66);

    public IReadOnlyList<PluginImageDescriptor> ImageDescriptors { get; } =
    [
        new PluginImageDescriptor("reward", "Reward celebration", 800, 250),
        new PluginImageDescriptor("status-color", "Status in color", 800, 160),
        new PluginImageDescriptor("status-lights", "Status light", 480, 480),
        new PluginImageDescriptor("price-24h", "Price past 24 hours", 800, 200),
        new PluginImageDescriptor("price-7d", "Price past 7 days", 800, 200),
        new PluginImageDescriptor("price-30d", "Price past 30 days", 800, 200),
        new PluginImageDescriptor("price-365d", "Price past 365 days", 800, 200),
        new PluginImageDescriptor("created-7d", "Blocks created past 7 days", 800, 200),
        new PluginImageDescriptor("created-30d", "Blocks created past 30 days", 800, 200),
        new PluginImageDescriptor("luck-meter", "Luck meter", 800, 160),
        new PluginImageDescriptor("streak-marks", "Payout streak", 800, 150),
        new PluginImageDescriptor("stake-bar", "Share of online stake", 800, 130),
        new PluginImageDescriptor("upgrade-ring", "Upgrade countdown", 800, 200),
        new PluginImageDescriptor("payout-spark", "Payout marks", 800, 160),
    ];

    public IReadOnlyList<PluginConfigProperty> ConfigProperties =>
    [
        new PluginConfigProperty
        {
            Key = "look",
            DisplayName = "Celebration look",
            Description = "The picture that plays when you are paid. Custom picture uses the file you choose below.",
            Type = PluginConfigType.Choice,
            Value = _lookLabel,
            Options = LookLabels,
        },
        new PluginConfigProperty
        {
            Key = "intro",
            DisplayName = "Entrance",
            Description = "How the celebration comes onto the screen.",
            Type = PluginConfigType.Choice,
            Value = _introLabel,
            Options = IntroLabels,
        },
        new PluginConfigProperty
        {
            Key = "outro",
            DisplayName = "Exit",
            Description = "How the celebration leaves the screen.",
            Type = PluginConfigType.Choice,
            Value = _outroLabel,
            Options = OutroLabels,
        },
        new PluginConfigProperty
        {
            Key = "length",
            DisplayName = "Celebration length",
            Description = "How long the reward animation stays on screen.",
            Type = PluginConfigType.Choice,
            Value = _lengthLabel,
            Options = LengthLabels,
        },
        new PluginConfigProperty
        {
            Key = "dataFolder",
            DisplayName = "Node data folder",
            Description = "Folder that contains the node token. Leave blank to find it automatically.",
            Type = PluginConfigType.String,
            Value = _dataFolder,
        },
        new PluginConfigProperty
        {
            Key = "celebration",
            DisplayName = "Reward celebration",
            Description = "Play the animation when the network accepts your block. Test celebration still plays if this is off.",
            Type = PluginConfigType.Boolean,
            Value = _celebration,
        },
        new PluginConfigProperty
        {
            Key = "timeFormat",
            DisplayName = "Time format",
            Description = "How the heartbeat, vote, and last-block clocks are written. Every copy uses this style.",
            Type = PluginConfigType.Choice,
            Value = _timeFormat,
            Options = TimeFormats,
        },
        new PluginConfigProperty
        {
            Key = "clockUnit",
            DisplayName = "CPU clock unit",
            Description = "Show the highest core clock in MHz, or in GHz such as 4.6 GHz.",
            Type = PluginConfigType.Choice,
            Value = _clockUnit,
            Options = ClockUnits,
        },
        ColorSetting("colorSynced", "Synced color", _colorSynced),
        ColorSetting("colorSyncing", "Syncing color", _colorSyncing),
        ColorSetting("colorStopped", "Stopped color", _colorStopped),
        ColorSetting("colorNoAccess", "No access color", _colorNoAccess),
        new PluginConfigProperty
        {
            Key = "picture",
            DisplayName = "Celebration picture",
            Description = "Full path to a PNG, JPG, or GIF. Leave blank to use Choose celebration picture.",
            Type = PluginConfigType.String,
            Value = _typedPicture,
        },
    ];

    public void OnImageBuffersReady(IReadOnlyDictionary<string, IPluginImageWriter> writers)
    {
        _rewardWriter = null;
        _chartWriters.Clear();
        foreach (var pair in writers)
        {
            if (pair.Key == "reward")
                _rewardWriter = pair.Value;
            else
                _chartWriters[pair.Key] = pair.Value;
        }

        _idleDrawn = false;
        _lastChartUtc = DateTime.MinValue;
        DrawFrame();
    }

    public override void Initialize()
    {
    }

    public override void Load(List<IPluginContainer> containers)
    {
        var node = new PluginContainer("node", "Node");
        node.Entries.Add(_block);
        node.Entries.Add(_status);
        node.Entries.Add(_mood);
        node.Entries.Add(_stake);
        node.Entries.Add(_stakeUsd);
        node.Entries.Add(_heartbeat);
        node.Entries.Add(_voteAge);
        node.Entries.Add(_voteCoverage);
        node.Entries.Add(_incentive);
        node.Entries.Add(_behind);
        node.Entries.Add(_upgrade);
        node.Entries.Add(_blockTime);
        node.Entries.Add(_price);
        node.Entries.Add(_reward);
        node.Entries.Add(_sinceBlock);
        node.Entries.Add(_keyDays);
        node.Entries.Add(_keyDate);
        node.Entries.Add(_nodeVersion);
        containers.Add(node);

        containers.Add(Folder("votes", "Votes", _votes));
        containers.Add(Folder("proposed", "Blocks proposed", _proposed));
        containers.Add(Folder("created", "Blocks created", _created));
        containers.Add(Folder("win", "Win rate", _winRate));

        var earnings = new PluginContainer("earnings", "Earnings");
        earnings.Entries.Add(_earnedDay);
        earnings.Entries.Add(_earnedWeek);
        earnings.Entries.Add(_earnedMonth);
        earnings.Entries.Add(_earnedDayUsd);
        earnings.Entries.Add(_earnedWeekUsd);
        earnings.Entries.Add(_earnedMonthUsd);
        earnings.Entries.Add(_earnedQuarterUsd);
        earnings.Entries.Add(_earnedYearUsd);
        earnings.Entries.Add(_earnedAllUsd);
        earnings.Entries.Add(_payoutUsd);
        earnings.Entries.Add(_createdAll);
        earnings.Entries.Add(_earnedAll);
        containers.Add(earnings);

        var outlook = new PluginContainer("outlook", "Outlook");
        outlook.Entries.Add(_expectedDay);
        outlook.Entries.Add(_expectedWeek);
        outlook.Entries.Add(_expectedMonth);
        outlook.Entries.Add(_luck);
        outlook.Entries.Add(_streak);
        outlook.Entries.Add(_noBlock);
        outlook.Entries.Add(_blockGap);
        outlook.Entries.Add(_nextBlock);
        outlook.Entries.Add(_hourChance);
        containers.Add(outlook);

        var apy = new PluginContainer("apy", "Estimated APY");
        apy.Entries.Add(_apyWeek);
        apy.Entries.Add(_apyMonth);
        apy.Entries.Add(_apyQuarter);
        apy.Entries.Add(_apyYear);
        containers.Add(apy);

        var network = new PluginContainer("network", "Network");
        network.Entries.Add(_onlineStake);
        network.Entries.Add(_share);
        containers.Add(network);

        var price = new PluginContainer("price", "Price");
        price.Entries.Add(_changeHour);
        price.Entries.Add(_changeDay);
        price.Entries.Add(_changeWeek);
        price.Entries.Add(_changeMonth);
        price.Entries.Add(_changeYear);
        containers.Add(price);

        var computer = new PluginContainer("computer", "Computer");
        computer.Entries.Add(_cpuClock);
        computer.Entries.Add(_diskUsed);
        computer.Entries.Add(_diskFree);
        containers.Add(computer);

        if (_stats.HasReward)
            _reward.Value = AlgoFormat.Reward(_stats.LastRewardMicro);
        _picture.Load(ActivePicture());
    }

    public void ApplyConfig(string key, object? value)
    {
        switch (key)
        {
            case "look":
                if (value is string look && LookLabels.Contains(look))
                {
                    _lookLabel = look;
                    _look = LookFrom(look);
                }
                break;
            case "intro":
                if (value is string intro && IntroLabels.Contains(intro))
                    _introLabel = intro;
                break;
            case "outro":
                if (value is string outro && OutroLabels.Contains(outro))
                    _outroLabel = outro;
                break;
            case "picture":
                _typedPicture = value as string ?? "";
                _picture.Load(ActivePicture());
                break;
            case "length":
                if (value is string length && LengthLabels.Contains(length))
                    _lengthLabel = length;
                break;
            case "dataFolder":
                _dataFolder = value as string ?? "";
                break;
            case "celebration":
                _celebration = value is bool flag ? flag : Convert.ToBoolean(value);
                break;
            case "timeFormat":
                if (value is string format && TimeFormats.Contains(format))
                    _timeFormat = format;
                break;
            case "clockUnit":
                if (value is string unit && ClockUnits.Contains(unit))
                {
                    _clockUnit = unit;
                    if (_cpuMhz > 0)
                        _cpuClock.Value = FormatClock(_cpuMhz);
                }
                break;
            case "colorSynced":
                ApplyColor(value as string, "green", ref _colorSynced, ref _syncedColor);
                break;
            case "colorSyncing":
                ApplyColor(value as string, "yellow", ref _colorSyncing, ref _syncingColor);
                break;
            case "colorStopped":
                ApplyColor(value as string, "red", ref _colorStopped, ref _stoppedColor);
                break;
            case "colorNoAccess":
                ApplyColor(value as string, "red", ref _colorNoAccess, ref _noAccessColor);
                break;
        }
    }

    private static PluginConfigProperty ColorSetting(string key, string name, string value) => new()
    {
        Key = key,
        DisplayName = name,
        Description = "Color for this status. A name such as green, yellow, red, orange, white, teal, gold, or blue, or a code such as #33CC66.",
        Type = PluginConfigType.String,
        Value = value,
    };

    private static void ApplyColor(string? text, string fallback, ref string stored, ref SKColor color)
    {
        string next = string.IsNullOrWhiteSpace(text) ? fallback : text.Trim();
        if (!StatusArt.TryParse(next, out var parsed))
            return;
        stored = next;
        color = parsed;
    }

    public override async Task UpdateAsync(CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        EnsureScan();

        if (DateTime.UtcNow - _lastPollUtc >= TimeSpan.FromSeconds(2))
        {
            float mhz = CpuClock.HighestMhz();
            if (mhz > 0)
            {
                _cpuMhz = mhz;
                _cpuClock.Value = FormatClock(mhz);
            }
            await PollAsync(linked.Token);
            _lastPollUtc = DateTime.UtcNow;
        }

        if (DateTime.UtcNow - _lastRefreshUtc >= TimeSpan.FromSeconds(1))
        {
            RefreshCounts();
            RefreshClocks();
            RefreshInsights();
            _price.Value = _priceText;
            RefreshPriceChanges();
            _lastRefreshUtc = DateTime.UtcNow;
        }

        DrawFrame();

        if (DateTime.UtcNow - _lastSaveUtc >= TimeSpan.FromSeconds(20))
        {
            _stats.Save();
            _lastSaveUtc = DateTime.UtcNow;
        }
    }

    public override void Update() => throw new NotSupportedException();

    public override void Close()
    {
        _lifetime.Cancel();
        try
        {
            Task.WaitAll(new[] { _scanTask, _priceTask, _historyTask, _versionTask, _diskTask }.OfType<Task>().ToArray(), TimeSpan.FromSeconds(2));
        }
        catch
        {
            // The background work stops with the plugin.
        }

        try
        {
            _stats.Save();
        }
        catch
        {
            // A failed save must not block shutdown.
        }

        _painter.Dispose();
        _picture.Dispose();
        _prices.Dispose();
        _proposals.Dispose();
        CpuClock.Close();
        _node.Dispose();
        _lifetime.Dispose();
        SnapshotFeed.WriteClosed();
    }

    private void PublishSnapshot(NodeSnapshot? snapshot)
    {
        long lastVote = 0;
        var keys = new List<SnapshotKey>();
        if (snapshot != null)
        {
            foreach (var key in snapshot.Keys)
            {
                if (key.LastVote > lastVote)
                    lastVote = key.LastVote;
                keys.Add(new SnapshotKey
                {
                    Address = key.Address,
                    FirstValid = key.FirstValid,
                    LastValid = key.LastValid,
                    LastVote = key.LastVote,
                });
            }
        }

        SnapshotFeed.Write(new SnapshotPayload
        {
            UpdatedUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            PluginVersion = "1.9.21",
            Open = true,
            HealthOk = snapshot?.HealthOk ?? false,
            Ready = snapshot?.Ready ?? false,
            CatchingUp = snapshot?.CatchingUp ?? false,
            NodeSettled = _nodeSettled,
            Status = _status.Value ?? "Stopped",
            LastRound = snapshot?.LastRound ?? _statusRound,
            CatchupNs = snapshot?.CatchupNs ?? _catchupNs,
            LastHeartbeat = snapshot?.LastHeartbeat ?? 0,
            LastVote = lastVote,
            StakeMicro = snapshot?.StakeMicro ?? _stakeMicro,
            StakeKnown = snapshot?.StakeKnown ?? _stakeKnown,
            IncentiveEligible = snapshot?.IncentiveEligible ?? _eligible,
            NextVersionRound = snapshot?.NextVersionRound ?? _nextRound,
            NextVersionSupported = snapshot?.NextVersionSupported ?? _nextSupported,
            NextVersion = snapshot?.NextVersion ?? _nextVersion ?? "",
            OnlineMicro = snapshot?.OnlineMicro ?? _onlineMicro,
            SupplyKnown = snapshot?.SupplyKnown ?? _supplyKnown,
            KeyDays = _keyDays.Value,
            KeyDate = _keyDate.Value ?? "—",
            Keys = keys,
        });
    }

    private void EnsureScan()
    {
        if (_scanTask != null)
            return;

        string dataDir = NodeClient.FindDataDirectory(_dataFolder);
        _activeDataDir = dataDir;
        _priceTask = Task.Run(() => RefreshPriceAsync(_lifetime.Token), CancellationToken.None);
        _historyTask = Task.Run(() => FillCreatedAsync(_lifetime.Token), CancellationToken.None);
        _versionTask = Task.Run(() => WatchVersionAsync(dataDir, _lifetime.Token), CancellationToken.None);
        _diskTask = Task.Run(() => WatchDiskAsync(dataDir, _lifetime.Token), CancellationToken.None);
        // Vote and proposal counts follow new log lines after the node is synced.
        // The old log is never read, including node.archive.log.
        _scanDone = true;
        _scanTask = Task.CompletedTask;
    }

    private async Task FillCreatedAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            bool ok = false;
            try
            {
                string[] addresses = _addresses;
                if (addresses.Length == 0)
                {
                    await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
                    continue;
                }

                DateTimeOffset after = _stats.NetworkFilled && _stats.LastCreatedUnix > 0
                    ? DateTimeOffset.FromUnixTimeSeconds(_stats.LastCreatedUnix).AddHours(-6)
                    : DateTimeOffset.UtcNow.AddDays(-400);

                var found = new List<FoundBlock>();
                ok = true;
                foreach (string address in addresses)
                {
                    var page = await _proposals.SinceAsync(address, after, cancellationToken);
                    if (page == null)
                    {
                        ok = false;
                        break;
                    }

                    found.AddRange(page);
                }

                if (ok)
                {
                    _stats.RememberCreated(found);
                    _stats.Save();
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // Try the catch-up again. Local tracking covers blocks from here on.
                ok = false;
            }

            try
            {
                await Task.Delay(ok ? TimeSpan.FromMinutes(10) : TimeSpan.FromMinutes(2), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void RememberLogEvent(DateTimeOffset when, int votes, int proposals, long proposalRound)
    {
        _stats.Add(when, votes, proposals, 0, 0);
        if (proposalRound <= 0)
            return;
        lock (_proposalGate)
            _proposedRounds.Add(proposalRound);
    }

    private async Task PollAsync(CancellationToken cancellationToken)
    {
        string dataDir = NodeClient.FindDataDirectory(_dataFolder);
        _activeDataDir = dataDir;
        bool serviceRunning = NodeClient.ServiceIsRunning();
        _algodRunning = serviceRunning;
        _pollSeen = true;
        NodeSnapshot? snapshot = null;
        try
        {
            snapshot = await _node.ReadAsync(dataDir, cancellationToken);
        }
        catch
        {
            snapshot = null;
        }

        if (snapshot == null || !snapshot.HealthOk)
        {
            _nodeSettled = false;
            _logLive = false;
            if (serviceRunning && snapshot == null && NodeClient.TokenBlocked(dataDir))
                _status.Value = "No access";
            else
                _status.Value = serviceRunning ? "Syncing" : "Stopped";
            PublishSnapshot(null);
            return;
        }

        _nodeSettled = snapshot.Ready && !snapshot.CatchingUp;
        if (!_nodeSettled)
            _logLive = false;
        _status.Value = _nodeSettled ? "Synced" : "Syncing";
        if (snapshot.LastRound > 0)
            _block.Value = snapshot.LastRound.ToString();
        if (snapshot.StakeKnown)
        {
            _stakeKnown = true;
            _stakeMicro = snapshot.StakeMicro;
            _stake.Value = (float)Math.Round(snapshot.StakeMicro / 1_000_000m, 0, MidpointRounding.AwayFromZero);
        }

        _statusKnown = true;
        _statusRound = snapshot.LastRound;
        _catchupNs = snapshot.CatchupNs;
        _eligible = snapshot.IncentiveEligible;
        _nextRound = snapshot.NextVersionRound;
        _nextSupported = snapshot.NextVersionSupported;
        _nextVersion = snapshot.NextVersion;
        if (snapshot.SupplyKnown)
        {
            _supplyKnown = true;
            _onlineMicro = snapshot.OnlineMicro;
        }

        _keys = snapshot.Keys.ToList();
        _addresses = _keys.Select(key => key.Address).Where(address => address.Length > 0).Distinct().ToArray();
        UpdateKeyDays(snapshot.LastRound);
        NoteRoundPace(snapshot.LastRound);
        _heartbeatClock.Note(snapshot.LastHeartbeat, snapshot.LastRound, _roundSeconds);
        long lastVote = 0;
        foreach (var key in snapshot.Keys)
        {
            if (key.LastVote > lastVote)
                lastVote = key.LastVote;
        }

        _voteClock.Note(lastVote, snapshot.LastRound, _roundSeconds);
        NoteVoteCoverage(snapshot.LastRound, lastVote);

        if (_scanDone && _nodeSettled)
            TailLog(dataDir, cancellationToken);

        PublishSnapshot(snapshot);

        if (_seenRound == 0)
        {
            _seenRound = snapshot.LastRound;
            return;
        }

        if (snapshot.LastRound <= _seenRound)
            return;

        if (snapshot.CatchingUp)
        {
            _seenRound = snapshot.LastRound;
            return;
        }

        // A full block is large. Ask for one only after the log says this node proposed it.
        List<long> due;
        lock (_proposalGate)
        {
            due = _proposedRounds.Where(round => round <= snapshot.LastRound && round >= snapshot.LastRound - 30).ToList();
            _proposedRounds.RemoveWhere(round => round < snapshot.LastRound - 30);
        }

        foreach (long round in due)
        {
            BlockReward? block;
            try
            {
                block = await _node.ReadBlockAsync(dataDir, round, cancellationToken);
            }
            catch
            {
                continue;
            }

            if (block == null)
                continue;

            lock (_proposalGate)
                _proposedRounds.Remove(round);

            if (block.Value.Proposer == null || !IsOurs(block.Value.Proposer))
                continue;

            if (!_stats.NoteCreated(round, DateTimeOffset.UtcNow, block.Value.PayoutMicro))
                continue;

            _reward.Value = AlgoFormat.Reward(block.Value.PayoutMicro);
            StartFanfare(block.Value.PayoutMicro, force: false);
        }

        _seenRound = snapshot.LastRound;
    }

    private void TailLog(string dataDir, CancellationToken cancellationToken)
    {
        if (!_nodeSettled)
            return;

        string log = Path.Combine(dataDir, "node.log");
        long length = File.Exists(log) ? new FileInfo(log).Length : 0;
        // Follow new lines. After a gap, reread at most the last 4 MB so a recent
        // proposal is not skipped and the old log is not walked.
        const long recent = 4L * 1024 * 1024;
        long saved = _logLive ? _stats.LogPosition : -1;
        long position = saved >= 0 && saved <= length && length - saved <= recent
            ? saved
            : length > recent ? length - recent : 0;

        long next = LogReader.Consume(log, position, RememberLogEvent, cancellationToken);
        if (next >= 0)
            _stats.SetLogPosition(next);
        _logLive = true;
    }

    private void UpdateKeyDays(long round)
    {
        PartKey? best = null;
        foreach (var key in _keys)
        {
            if (round < key.FirstValid || round > key.LastValid)
                continue;
            if (best == null || key.LastValid > best.Value.LastValid)
                best = key;
        }

        if (best == null || _roundSeconds <= 0)
        {
            _keyDays.Value = 0;
            _keyDate.Value = "—";
            return;
        }

        long remaining = best.Value.LastValid - round;
        if (remaining < 0)
        {
            _keyDays.Value = 0;
            _keyDate.Value = "Expired";
            return;
        }

        double days = remaining * _roundSeconds / 86400d;
        _keyDays.Value = (float)Math.Floor(days);
        _keyDate.Value = days <= 14d ? "Soon" : KeyDateText(days);
    }

    private void NoteRoundPace(long round)
    {
        var now = DateTime.UtcNow;
        if (_roundSample > 0 && round > _roundSample)
        {
            double seconds = (now - _roundSampleUtc).TotalSeconds / (round - _roundSample);
            if (seconds is > 0.5 and < 10)
            {
                _roundSeconds = seconds;
                _paceKnown = true;
            }
        }

        _roundSample = round;
        _roundSampleUtc = now;
    }

    private string FormatClock(float mhz)
    {
        if (_clockUnit == "GHz")
            return (mhz / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + " GHz";
        return mhz.ToString("0", CultureInfo.InvariantCulture) + " MHz";
    }

    private void RefreshClocks()
    {
        _heartbeat.Value = _heartbeatClock.Text(_timeFormat);
        _voteAge.Value = _voteClock.Text(_timeFormat);
        _blockTime.Value = _paceKnown
            ? _roundSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s"
            : "—";

        long createdUnix = _stats.LastCreatedUnix;
        _sinceBlock.Value = createdUnix > 0
            ? AlgoFormat.Age(DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds(createdUnix), _timeFormat)
            : "—";
        _nextBlock.Value = NextBlockText(createdUnix);
    }

    private void RefreshInsights()
    {
        var now = DateTimeOffset.UtcNow;
        decimal price;
        lock (_priceGate)
            price = _priceUsd;

        _stakeUsd.Value = _stakeKnown && price > 0
            ? AlgoFormat.WholeDollars(_stakeMicro / 1_000_000m * price)
            : "—";
        _incentive.Value = _eligible switch
        {
            true => "Yes",
            false => "No",
            _ => "—",
        };
        _behind.Value = _statusKnown ? AlgoFormat.Behind(_catchupNs / 1_000_000_000) : "—";
        _upgrade.Value = _statusKnown
            ? AlgoFormat.Upgrade(_statusRound, _nextRound, _nextSupported, _roundSeconds, _nextVersion)
            : "—";
        _onlineStake.Value = _supplyKnown ? AlgoFormat.OnlineStake(_onlineMicro) : "—";
        _share.Value = _supplyKnown && _stakeKnown && _onlineMicro > 0
            ? AlgoFormat.Share(_stakeMicro / (decimal)_onlineMicro * 100m)
            : "—";

        ShowEarned(_earnedDay, _earnedDayUsd, TimeSpan.FromHours(24), price);
        ShowEarned(_earnedWeek, _earnedWeekUsd, TimeSpan.FromDays(7), price);
        ShowEarned(_earnedMonth, _earnedMonthUsd, TimeSpan.FromDays(30), price);
        _payoutUsd.Value = PayoutDollars(price);

        for (int i = 0; i < Periods.Length; i++)
        {
            int proposed = _stats.Count(Periods[i].Period, now, CountKind.Proposals);
            int created = _stats.Count(Periods[i].Period, now, CountKind.Created);
            _winRate[i].Value = proposed <= 0 ? 0 : created * 100f / proposed;
        }

        _expectedDay.Value = ExpectedValue(TimeSpan.FromHours(24));
        _expectedWeek.Value = ExpectedValue(TimeSpan.FromDays(7));
        _expectedMonth.Value = ExpectedValue(TimeSpan.FromDays(30));
        _luck.Value = LuckText(now);
        _noBlock.Value = NoBlockValue();
        _blockGap.Value = BlockGapText();
        _hourChance.Value = HourChanceValue();
        _voteCoverage.Value = VoteCoverageValue();
        _nodeVersion.Value = _versionText;
        if (_diskUsedBytes >= 0)
            _diskUsed.Value = _diskUsedBytes / 1073741824f;
        if (_diskFreeBytes >= 0)
            _diskFree.Value = _diskFreeBytes / 1073741824f;
        ShowLifetime();
        ShowDollarTotal(_earnedQuarterUsd, TimeSpan.FromDays(90), price);
        ShowDollarTotal(_earnedYearUsd, TimeSpan.FromDays(365), price);
        ShowDollarTotal(_earnedAllUsd, null, price);
        _apyWeek.Value = ApyValue(TimeSpan.FromDays(7));
        _apyMonth.Value = ApyValue(TimeSpan.FromDays(30));
        _apyQuarter.Value = ApyValue(TimeSpan.FromDays(90));
        _apyYear.Value = ApyValue(TimeSpan.FromDays(365));
        _streak.Value = _stats.PayoutStreak(now);
        _mood.Value = MoodText(now);
    }

    private void ShowEarned(PluginText algoText, PluginText dollarText, TimeSpan window, decimal price)
    {
        long micro = _stats.SumReward(window, DateTimeOffset.UtcNow);
        algoText.Value = AlgoFormat.Reward(micro);
        dollarText.Value = price > 0 ? AlgoFormat.Dollars(micro / 1_000_000m * price) : "—";
    }

    private string PayoutDollars(decimal currentPrice)
    {
        if (!_stats.HasReward || _stats.LastRewardMicro <= 0)
            return "—";
        decimal price = currentPrice;
        if (_stats.LastCreatedUnix > 0)
            price = _prices.PriceAt(DateTimeOffset.FromUnixTimeSeconds(_stats.LastCreatedUnix)) ?? currentPrice;
        if (price <= 0)
            return "—";
        return AlgoFormat.Dollars(_stats.LastRewardMicro / 1_000_000m * price);
    }

    private float ExpectedValue(TimeSpan window) =>
        TryExpected(window, out double expected) ? (float)expected : 0;

    private string LuckText(DateTimeOffset now)
    {
        if (!TryExpected(TimeSpan.FromHours(24), out double expected))
        {
            _luckKnown = false;
            _luckDelta = 0;
            return "—";
        }

        int actual = _stats.Count(Period.Day, now, CountKind.Created);
        _luckKnown = true;
        _luckDelta = actual - expected;
        return AlgoFormat.Luck(_luckDelta);
    }

    private string MoodText(DateTimeOffset now)
    {
        if (_status.Value == "Stopped")
            return "Offline";
        if (_status.Value == "Syncing" || (_statusKnown && _catchupNs > 30_000_000_000L))
            return "Catching up";
        if (UpgradeSoon())
            return "Upgrade soon";

        var observed = _stats.HistoryLength(now);
        if (observed < TimeSpan.FromHours(6))
            return "Calm";

        int recent = _stats.Count(TimeSpan.FromHours(6), now, CountKind.Votes);
        if (recent == 0)
            return "Quiet";

        int hour = _stats.Count(Period.Hour, now, CountKind.Votes);
        int day = _stats.Count(Period.Day, now, CountKind.Votes);
        double usualHour = day / 24d;
        if (hour >= 3 && hour >= usualHour * 2d)
            return "Busy";
        return "Calm";
    }

    private bool UpgradeSoon()
    {
        if (!_statusKnown || _nextRound <= _statusRound || _roundSeconds <= 0)
            return false;
        double days = (_nextRound - _statusRound) * _roundSeconds / 86400d;
        return days < 7d || !_nextSupported;
    }

    private float NoBlockValue()
    {
        if (!_supplyKnown || !_stakeKnown || _onlineMicro <= _stakeMicro || _stakeMicro <= 0 || _statusRound <= 0)
            return 0;
        long last = _stats.LastCreatedRound;
        if (last <= 0 || last > _statusRound)
            return 0;

        double share = _stakeMicro / (double)_onlineMicro;
        if (share <= 0 || share >= 1)
            return 0;
        double rounds = _statusRound - last;
        double chance = Math.Exp(rounds * Math.Log(1d - share)) * 100d;
        if (double.IsNaN(chance) || double.IsInfinity(chance))
            return 0;
        return (float)Math.Clamp(chance, 0d, 100d);
    }

    private string NextBlockText(long createdUnix)
    {
        if (createdUnix <= 0 || !_paceKnown || !_supplyKnown || !_stakeKnown || _onlineMicro <= 0 || _stakeMicro <= 0 || _roundSeconds <= 0)
            return "—";

        double gap = _onlineMicro / (double)_stakeMicro * _roundSeconds;
        double since = (DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds(createdUnix)).TotalSeconds;
        if (double.IsNaN(gap) || double.IsInfinity(gap) || gap <= 0)
            return "—";
        if (since < 0)
            since = 0;

        double remaining = gap - since;
        if (remaining >= 0)
            return AlgoFormat.Age(TimeSpan.FromSeconds(remaining), _timeFormat);
        return AlgoFormat.Age(TimeSpan.FromSeconds(-remaining), _timeFormat) + " overdue";
    }

    private float HourChanceValue()
    {
        if (!_paceKnown || !_supplyKnown || !_stakeKnown || _onlineMicro <= _stakeMicro || _stakeMicro <= 0 || _roundSeconds <= 0)
            return 0;

        double share = _stakeMicro / (double)_onlineMicro;
        if (share <= 0 || share >= 1)
            return 0;

        double rounds = 3600d / _roundSeconds;
        double miss = Math.Exp(rounds * Math.Log(1d - share));
        if (double.IsNaN(miss) || double.IsInfinity(miss))
            return 0;
        return (float)Math.Clamp((1d - miss) * 100d, 0d, 100d);
    }

    private void NoteVoteCoverage(long round, long lastVote)
    {
        if (round <= 0 || lastVote <= 0 || round == _voteMarkRound)
            return;

        _voteMarkRound = round;
        _voteMarks.Enqueue(new VoteMark(round, lastVote, DateTime.UtcNow));
        var cutoff = DateTime.UtcNow.AddMinutes(-15);
        while (_voteMarks.Count > 2 && _voteMarks.Peek().Utc < cutoff)
            _voteMarks.Dequeue();
    }

    private float VoteCoverageValue()
    {
        if (_voteMarks.Count < 2)
            return 0;

        var oldest = _voteMarks.Peek();
        var newest = oldest;
        foreach (var mark in _voteMarks)
            newest = mark;

        if ((DateTime.UtcNow - newest.Utc).TotalMinutes > 3)
            return 0;

        long rounds = newest.Round - oldest.Round;
        if (rounds < 20)
            return 0;

        long voted = newest.LastVote - oldest.LastVote;
        if (voted < 0)
            voted = 0;
        return (float)Math.Clamp(voted * 100d / rounds, 0d, 100d);
    }

    private static string KeyDateText(double daysAhead)
    {
        var when = DateTime.Now.AddDays(daysAhead);
        string pattern = when.Year == DateTime.Now.Year ? "MMM d" : "MMM d, yyyy";
        return when.ToString(pattern, CultureInfo.InvariantCulture);
    }

    private void ShowLifetime()
    {
        var all = _stats.AllTime();
        _createdAll.Value = all.Blocks;
        _earnedAll.Value = all.Blocks == 0 ? "—" : AlgoFormat.Reward(all.RewardMicro);
    }

    private void ShowDollarTotal(PluginText target, TimeSpan? window, decimal price)
    {
        if (price <= 0 || !_stats.NetworkFilled)
        {
            target.Value = "—";
            return;
        }

        long micro;
        if (window is TimeSpan span)
        {
            micro = _stats.SumReward(span, DateTimeOffset.UtcNow);
        }
        else
        {
            var all = _stats.AllTime();
            if (all.Blocks == 0)
            {
                target.Value = "—";
                return;
            }

            micro = all.RewardMicro;
        }

        target.Value = AlgoFormat.Dollars(micro / 1_000_000m * price);
    }

    private string BlockGapText()
    {
        if (!_paceKnown || !_supplyKnown || !_stakeKnown || _onlineMicro <= 0 || _stakeMicro <= 0 || _roundSeconds <= 0)
            return "—";
        double rounds = _onlineMicro / (double)_stakeMicro;
        return AlgoFormat.Gap(rounds * _roundSeconds);
    }

    private float ApyValue(TimeSpan window)
    {
        if (!_stakeKnown || _stakeMicro <= 0 || !_stats.NetworkFilled)
            return 0;
        long rewards = _stats.SumReward(window, DateTimeOffset.UtcNow);
        return (float)(rewards / (double)_stakeMicro * (365d / window.TotalDays) * 100d);
    }

    private bool TryExpected(TimeSpan window, out double expected)
    {
        expected = 0;
        if (!_paceKnown || !_supplyKnown || !_stakeKnown || _onlineMicro <= 0 || _roundSeconds <= 0)
            return false;
        double fraction = 1d;
        if (!_stats.NetworkFilled)
        {
            var observed = _stats.HistoryLength(DateTimeOffset.UtcNow);
            if (observed < TimeSpan.FromMinutes(30))
                return false;
            fraction = Math.Min(1d, observed.TotalSeconds / window.TotalSeconds);
        }
        double share = _stakeMicro / (double)_onlineMicro;
        expected = share * (window.TotalSeconds / _roundSeconds) * fraction;
        return true;
    }

    private bool IsOurs(string proposer)
    {
        foreach (var key in _keys)
        {
            if (string.Equals(key.Address, proposer, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    [PluginAction("Choose celebration picture")]
    public void ChooseCelebrationPicture()
    {
        string? path = PicturePicker.Choose();
        if (string.IsNullOrWhiteSpace(path))
            return;
        CelebrationFile.Save(path);
        _chosenPicture = path;
        _picture.Load(ActivePicture());
        _lookLabel = "Custom picture";
        _look = CelebrationLook.Custom;
    }

    [PluginAction("Clear celebration picture")]
    public void ClearCelebrationPicture()
    {
        CelebrationFile.Clear();
        _chosenPicture = "";
        _typedPicture = "";
        _picture.Load(ActivePicture());
    }

    [PluginAction("Test celebration")]
    public void TestCelebration()
    {
        long micro = _stats.HasReward && _stats.LastRewardMicro > 0
            ? _stats.LastRewardMicro
            : 8_097_000;
        StartFanfare(micro, force: true);
    }

    private void StartFanfare(long payoutMicro, bool force)
    {
        if (!_celebration && !force)
            return;

        double rewardSeconds = _lengthLabel switch
        {
            "Short" => 2.4,
            "Long" => 7,
            _ => 4.2,
        };

        _fanfareAlgo = payoutMicro / 1_000_000d;
        _fanfareSeconds = payoutMicro > 0 ? rewardSeconds : Math.Max(1.6, rewardSeconds * 0.45);
        _fanfareStartUtc = DateTime.UtcNow;
        _idleDrawn = false;
        _fanfare = payoutMicro > 0 ? FanfareKind.Reward : FanfareKind.Created;
    }

    private void RefreshCounts()
    {
        var now = DateTimeOffset.UtcNow;
        for (int i = 0; i < Periods.Length; i++)
        {
            var period = Periods[i].Period;
            _votes[i].Value = _stats.Count(period, now, CountKind.Votes);
            _proposed[i].Value = _stats.Count(period, now, CountKind.Proposals);
            _created[i].Value = _stats.Count(period, now, CountKind.Created);
        }
    }

    private async Task WatchVersionAsync(string dataDir, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            NodeBuild? local = null;
            NodeBuild? latest = null;
            try
            {
                if (!LeaveTheDiskAlone())
                    local = await _node.ReadBuildAsync(dataDir, cancellationToken);
                latest = await _node.ReadLatestReleaseAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                local = null;
            }

            if (local is NodeBuild current)
            {
                if (latest is NodeBuild remote)
                {
                    _versionText = remote.IsNewerThan(current)
                        ? current.Text + " · " + remote.Text + " out"
                        : current.Text;
                }
                else if (_versionText == "—")
                {
                    _versionText = current.Text;
                }
            }

            try
            {
                await Task.Delay(local is null || latest is null ? TimeSpan.FromMinutes(30) : TimeSpan.FromHours(12), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>
    /// True while algod may be writing the ledger. A full folder walk then keeps FUNC from making progress.
    /// </summary>
    private bool LeaveTheDiskAlone()
    {
        if (!_pollSeen)
            return true;
        if (!_algodRunning)
            return false;
        return !_nodeSettled;
    }

    private async Task WatchDiskAsync(string dataDir, CancellationToken cancellationToken)
    {
        DateTime usedAt = DateTime.MinValue;
        while (!cancellationToken.IsCancellationRequested)
        {
            bool skipped = false;
            try
            {
                string? root = Path.GetPathRoot(Path.GetFullPath(dataDir));
                if (!string.IsNullOrEmpty(root))
                    _diskFreeBytes = new DriveInfo(root).AvailableFreeSpace;

                if (LeaveTheDiskAlone())
                {
                    skipped = true;
                }
                else if (Directory.Exists(dataDir) && DateTime.UtcNow - usedAt >= TimeSpan.FromHours(6))
                {
                    long? used = await Task.Run(() => MeasureFolder(dataDir, cancellationToken), cancellationToken);
                    if (used is long bytes)
                    {
                        _diskUsedBytes = bytes;
                        usedAt = DateTime.UtcNow;
                    }
                    else
                    {
                        skipped = true;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // Keep the last sizes.
            }

            try
            {
                await Task.Delay(skipped ? TimeSpan.FromMinutes(1) : TimeSpan.FromMinutes(15), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private long? MeasureFolder(string dataDir, CancellationToken cancellationToken)
    {
        long? idle = TryIdleDu(dataDir, cancellationToken);
        if (idle is long bytes)
            return bytes;
        if (cancellationToken.IsCancellationRequested || LeaveTheDiskAlone())
            return null;

        long used = 0;
        int seen = 0;
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };
        foreach (var file in new DirectoryInfo(dataDir).EnumerateFiles("*", options))
        {
            if (cancellationToken.IsCancellationRequested)
                return null;
            if ((++seen & 31) == 0)
            {
                if (LeaveTheDiskAlone())
                    return null;
                Thread.Sleep(20);
            }

            try
            {
                used += file.Length;
            }
            catch
            {
                // A file can disappear while the folder is being measured.
            }
        }

        return used;
    }

    /// <summary>
    /// Asks Linux to size the folder in the idle disk class, so algod keeps the drive.
    /// Returns null when ionice or du is not available.
    /// </summary>
    private long? TryIdleDu(string dataDir, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsLinux())
            return null;

        Process? process = null;
        try
        {
            var start = new ProcessStartInfo
            {
                FileName = "ionice",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add("3");
            start.ArgumentList.Add("du");
            start.ArgumentList.Add("-sb");
            start.ArgumentList.Add("--");
            start.ArgumentList.Add(dataDir);
            process = Process.Start(start);
            if (process == null)
                return null;

            while (!process.WaitForExit(500))
            {
                if (cancellationToken.IsCancellationRequested || LeaveTheDiskAlone())
                {
                    try
                    {
                        process.Kill(entireProcessTree: true);
                    }
                    catch
                    {
                        // Already gone.
                    }

                    return null;
                }
            }

            string output = process.StandardOutput.ReadToEnd();
            int end = 0;
            while (end < output.Length && output[end] is >= '0' and <= '9')
                end++;
            if (end == 0 || !long.TryParse(output.AsSpan(0, end), NumberStyles.None, CultureInfo.InvariantCulture, out long bytes))
                return null;
            return bytes;
        }
        catch
        {
            return null;
        }
        finally
        {
            process?.Dispose();
        }
    }

    private async Task RefreshPriceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _prices.EnsureHistoryAsync(cancellationToken);
        }
        catch
        {
            // Saved prices still cover whatever was downloaded before.
        }

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var price = await _node.ReadPriceAsync(cancellationToken);
                if (price is decimal amount)
                {
                    _prices.Add(DateTimeOffset.UtcNow, amount);
                    string text = AlgoFormat.Price(amount);
                    lock (_priceGate)
                    {
                        _priceUsd = amount;
                        _priceText = text;
                    }
                    _prices.Save();
                }
            }
            catch
            {
                // Keep the last price.
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(60), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void RefreshPriceChanges()
    {
        _changeHour.Value = FormatChange(_prices.Change(TimeSpan.FromHours(1)));
        _changeDay.Value = FormatChange(_prices.Change(TimeSpan.FromHours(24)));
        _changeWeek.Value = FormatChange(_prices.Change(TimeSpan.FromDays(7)));
        _changeMonth.Value = FormatChange(_prices.Change(TimeSpan.FromDays(30)));
        _changeYear.Value = FormatChange(_prices.Change(TimeSpan.FromDays(365)));
    }

    private static string FormatChange(decimal? pct) => pct is decimal value ? AlgoFormat.Percent(value) : "—";

    private void DrawFrame()
    {
        if (DateTime.UtcNow - _lastChartUtc >= TimeSpan.FromSeconds(2))
        {
            DrawCharts();
            _lastChartUtc = DateTime.UtcNow;
        }

        DrawLamp();

        if (_rewardWriter == null)
            return;

        if (_fanfare == FanfareKind.None)
        {
            if (_idleDrawn)
                return;
            using var idle = new SKCanvas(_rewardWriter.Bitmap);
            _painter.DrawIdle(idle, _rewardWriter.Width, _rewardWriter.Height);
            _rewardWriter.Invalidate();
            _idleDrawn = true;
            return;
        }

        float t = (float)((DateTime.UtcNow - _fanfareStartUtc).TotalSeconds / _fanfareSeconds);
        using var canvas = new SKCanvas(_rewardWriter.Bitmap);
        if (t >= 1f)
        {
            _fanfare = FanfareKind.None;
            _painter.DrawIdle(canvas, _rewardWriter.Width, _rewardWriter.Height);
            _rewardWriter.Invalidate();
            _idleDrawn = true;
            return;
        }

        double elapsed = (DateTime.UtcNow - _fanfareStartUtc).TotalSeconds;
        _painter.Draw(
            canvas,
            _rewardWriter.Width,
            _rewardWriter.Height,
            t,
            _fanfare,
            _fanfareAlgo,
            _look,
            _introLabel,
            _outroLabel,
            _picture,
            elapsed);
        _rewardWriter.Invalidate();
    }

    private void DrawCharts()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        DrawOneChart("price-24h", "PAST 24 HOURS", TimeSpan.FromHours(24), bucketMinutes: 1, now);
        DrawOneChart("price-7d", "PAST 7 DAYS", TimeSpan.FromDays(7), bucketMinutes: 60, now);
        DrawOneChart("price-30d", "PAST 30 DAYS", TimeSpan.FromDays(30), bucketMinutes: 60, now);
        DrawOneChart("price-365d", "PAST 365 DAYS", TimeSpan.FromDays(365), bucketMinutes: 1440, now);
        DrawStatusWord();
        DrawCreatedChart("created-7d", 7);
        DrawCreatedChart("created-30d", 30);
        DrawLuck();
        DrawStreak();
        DrawShare();
        DrawUpgrade();
        DrawSpark();
    }

    private void DrawLuck()
    {
        if (!_chartWriters.TryGetValue("luck-meter", out var writer))
            return;
        using var canvas = new SKCanvas(writer.Bitmap);
        SceneArt.Luck(canvas, writer.Width, writer.Height, _luckKnown, _luckDelta, _luck.Value);
        writer.Invalidate();
    }

    private void DrawStreak()
    {
        if (!_chartWriters.TryGetValue("streak-marks", out var writer))
            return;
        var now = DateTimeOffset.Now;
        using var canvas = new SKCanvas(writer.Bitmap);
        SceneArt.Streak(canvas, writer.Width, writer.Height, _stats.CreatedByDay(14, now), _stats.PayoutStreak(now));
        writer.Invalidate();
    }

    private void DrawShare()
    {
        if (!_chartWriters.TryGetValue("stake-bar", out var writer))
            return;
        bool known = _supplyKnown && _stakeKnown && _onlineMicro > 0;
        decimal pct = known ? _stakeMicro / (decimal)_onlineMicro * 100m : 0;
        float full = pct >= 10m ? 100f : pct >= 1m ? 10f : pct >= 0.1m ? 1f : 0.1f;
        string scale = full >= 100f
            ? "of online stake"
            : "full bar is " + (full < 1f
                ? full.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                : full.ToString("0", System.Globalization.CultureInfo.InvariantCulture)) + "%";
        using var canvas = new SKCanvas(writer.Bitmap);
        SceneArt.Share(canvas, writer.Width, writer.Height, known, known ? AlgoFormat.Share(pct) : "—", known ? (float)(pct / (decimal)full) : 0, scale);
        writer.Invalidate();
    }

    private void DrawUpgrade()
    {
        if (!_chartWriters.TryGetValue("upgrade-ring", out var writer))
            return;
        float fill = 0;
        string center = "—";
        string side = "Waiting";
        bool alert = false;
        if (_statusKnown)
        {
            side = AlgoFormat.Upgrade(_statusRound, _nextRound, _nextSupported, _roundSeconds, _nextVersion);
            if (_nextRound > _statusRound && _roundSeconds > 0)
            {
                double days = (_nextRound - _statusRound) * _roundSeconds / 86400d;
                fill = 1f - Math.Clamp((float)(days / 30d), 0f, 1f);
                center = days >= 2d
                    ? Math.Floor(days).ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                    : days >= 1d / 24d
                        ? Math.Max(1, Math.Floor(days * 24d)).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "h"
                        : "Now";
                alert = !_nextSupported;
            }
            else
            {
                center = "—";
                side = "None scheduled";
            }
        }

        using var canvas = new SKCanvas(writer.Bitmap);
        SceneArt.Upgrade(canvas, writer.Width, writer.Height, fill, alert, center, side);
        writer.Invalidate();
    }

    private void DrawSpark()
    {
        if (!_chartWriters.TryGetValue("payout-spark", out var writer))
            return;
        var now = DateTimeOffset.UtcNow;
        long to = now.ToUnixTimeSeconds() / 60;
        long from = to - 30L * 24L * 60L;
        using var canvas = new SKCanvas(writer.Bitmap);
        SceneArt.Spark(canvas, writer.Width, writer.Height, _stats.Payouts(TimeSpan.FromDays(30), now), from, to);
        writer.Invalidate();
    }

    private SKColor StatusColor() => _status.Value switch
    {
        "Synced" => _syncedColor,
        "Syncing" => _syncingColor,
        "No access" => _noAccessColor,
        _ => _stoppedColor,
    };

    private void DrawStatusWord()
    {
        if (!_chartWriters.TryGetValue("status-color", out var word))
            return;
        using var canvas = new SKCanvas(word.Bitmap);
        StatusArt.Word(canvas, word.Width, word.Height, _status.Value, StatusColor());
        word.Invalidate();
    }

    private void DrawLamp()
    {
        if (!_chartWriters.TryGetValue("status-lights", out var lights))
            return;
        using var canvas = new SKCanvas(lights.Bitmap);
        StatusArt.Lamp(canvas, lights.Width, lights.Height, StatusColor(), DateTime.UtcNow.TimeOfDay.TotalSeconds);
        lights.Invalidate();
    }

    private void DrawOneChart(string id, string title, TimeSpan window, int bucketMinutes, long now)
    {
        if (!_chartWriters.TryGetValue(id, out var writer))
            return;
        var points = _prices.Window(window, bucketMinutes);
        using var canvas = new SKCanvas(writer.Bitmap);
        PriceChart.Draw(canvas, writer.Width, writer.Height, title, points, now - (long)window.TotalSeconds, now);
        writer.Invalidate();
    }

    private void DrawCreatedChart(string id, int days)
    {
        if (!_chartWriters.TryGetValue(id, out var writer))
            return;
        var counts = _stats.CreatedByDay(days, DateTimeOffset.Now);
        using var canvas = new SKCanvas(writer.Bitmap);
        CreatedChart.Draw(canvas, writer.Width, writer.Height, counts);
        writer.Invalidate();
    }

    private string ActivePicture()
    {
        if (File.Exists(_typedPicture))
            return _typedPicture;
        return File.Exists(_chosenPicture) ? _chosenPicture : "";
    }

    private static CelebrationLook LookFrom(string label) => label switch
    {
        "Gold" => CelebrationLook.Gold,
        "Ice" => CelebrationLook.Ice,
        "Ember" => CelebrationLook.Ember,
        "Plain" => CelebrationLook.Plain,
        "Burst" => CelebrationLook.Burst,
        "Medal" => CelebrationLook.Medal,
        "Ribbon" => CelebrationLook.Ribbon,
        "Confetti" => CelebrationLook.Confetti,
        "Ticket" => CelebrationLook.Ticket,
        "Spotlight" => CelebrationLook.Spotlight,
        "Custom picture" => CelebrationLook.Custom,
        _ => CelebrationLook.TealGold,
    };

    private static PluginSensor[] CreateCounters(string prefix, string title, string? unit = null)
    {
        var sensors = new PluginSensor[Periods.Length];
        for (int i = 0; i < Periods.Length; i++)
        {
            var period = Periods[i];
            sensors[i] = new PluginSensor($"{prefix}-{period.Id}", $"{title} {period.Name}", 0, unit);
        }

        return sensors;
    }

    private static PluginContainer Folder(string id, string name, PluginSensor[] sensors)
    {
        var container = new PluginContainer(id, name);
        foreach (var sensor in sensors)
            container.Entries.Add(sensor);
        return container;
    }
}

internal readonly record struct VoteMark(long Round, long LastVote, DateTime Utc);
