using Discord;
using Discord.WebSocket;
using DiscordBouyomiTray.Models;

namespace DiscordBouyomiTray.Services;

public sealed record GuildChannelTreeItem(
    ulong GuildId,
    string GuildName,
    IReadOnlyList<ChannelLeafItem> Channels);

public sealed record ChannelLeafItem(
    ulong ChannelId,
    string ChannelName,
    string CategoryName);

public sealed class DiscordBridgeService : IAsyncDisposable
{
    private readonly Func<AppSettings> _settingsProvider;
    private readonly MessageFormatter _formatter;
    private readonly SpeechQueueService _speechQueue;
    private readonly Action<string, string> _logger;

    private DiscordSocketClient? _client;
    private readonly SemaphoreSlim _connectLock = new(1, 1);

    public event Action<string>? ConnectionStateChanged;
    public event Action<IReadOnlyList<GuildChannelTreeItem>>? GuildsUpdated;

    public bool IsConnected => _client?.ConnectionState == ConnectionState.Connected;

    public DiscordBridgeService(
        Func<AppSettings> settingsProvider,
        MessageFormatter formatter,
        SpeechQueueService speechQueue,
        Action<string, string> logger)
    {
        _settingsProvider = settingsProvider;
        _formatter = formatter;
        _speechQueue = speechQueue;
        _logger = logger;
    }

    public async Task ConnectAsync(string botToken)
    {
        if (string.IsNullOrWhiteSpace(botToken))
        {
            _logger("WARN", "Botトークンが設定されていません。");
            ConnectionStateChanged?.Invoke("未接続（トークン未設定）");
            return;
        }

        await _connectLock.WaitAsync();
        try
        {
            await DisconnectInternalAsync();
            _formatter.ResetHistory();

            var config = new DiscordSocketConfig
            {
                GatewayIntents = GatewayIntents.Guilds
                               | GatewayIntents.GuildMessages
                               | GatewayIntents.MessageContent,
                AlwaysDownloadUsers = false
            };

            _client = new DiscordSocketClient(config);
            _client.Log += OnDiscordLogAsync;
            _client.Ready += OnReadyAsync;
            _client.Disconnected += OnDisconnectedAsync;
            _client.GuildAvailable += _ => { PublishGuildTree(); return Task.CompletedTask; };
            _client.ChannelCreated += _ => { PublishGuildTree(); return Task.CompletedTask; };
            _client.ChannelDestroyed += _ => { PublishGuildTree(); return Task.CompletedTask; };
            _client.ChannelUpdated += (_, _) => { PublishGuildTree(); return Task.CompletedTask; };
            _client.MessageReceived += OnMessageReceivedAsync;

            ConnectionStateChanged?.Invoke("接続中...");
            await _client.LoginAsync(TokenType.Bot, botToken.Trim());
            await _client.StartAsync();
        }
        catch (Exception ex)
        {
            _logger("ERROR", $"Discord接続エラー: {ex.Message}");
            ConnectionStateChanged?.Invoke("接続エラー");
        }
        finally
        {
            _connectLock.Release();
        }
    }

    public async Task DisconnectAsync()
    {
        await _connectLock.WaitAsync();
        try
        {
            await DisconnectInternalAsync();
            ConnectionStateChanged?.Invoke("切断済み");
        }
        finally
        {
            _connectLock.Release();
        }
    }

    private async Task DisconnectInternalAsync()
    {
        if (_client is not null)
        {
            try
            {
                await _client.StopAsync();
                await _client.LogoutAsync();
            }
            catch { }
            _client.Dispose();
            _client = null;
        }
    }

    private Task OnDiscordLogAsync(LogMessage msg)
    {
        if (msg.Severity is LogSeverity.Error or LogSeverity.Critical)
        {
            _logger("ERROR", $"[Discord] {msg.Message}");
        }
        return Task.CompletedTask;
    }

    private Task OnReadyAsync()
    {
        string userTag = _client?.CurrentUser?.ToString() ?? "Unknown";
        _logger("INFO", $"Discordに接続しました ({userTag})");
        ConnectionStateChanged?.Invoke($"接続中 ({userTag})");
        PublishGuildTree();
        return Task.CompletedTask;
    }

    private Task OnDisconnectedAsync(Exception ex)
    {
        _logger("WARN", $"Discordから切断されました: {ex.Message}");
        ConnectionStateChanged?.Invoke("切断（再接続待機中）");
        return Task.CompletedTask;
    }

    public void PublishGuildTree()
    {
        if (_client is null) return;

        var list = new List<GuildChannelTreeItem>();
        foreach (SocketGuild guild in _client.Guilds.OrderBy(g => g.Name))
        {
            var textChannels = guild.TextChannels
                .Where(c => c is not SocketThreadChannel)
                .OrderBy(c => c.Category?.Position ?? -1)
                .ThenBy(c => c.Position)
                .Select(c => new ChannelLeafItem(
                    c.Id,
                    c.Name,
                    c.Category?.Name ?? "カテゴリーなし"))
                .ToList();

            list.Add(new GuildChannelTreeItem(guild.Id, guild.Name, textChannels));
        }

        GuildsUpdated?.Invoke(list);
    }

    private Task OnMessageReceivedAsync(SocketMessage message)
    {
        if (message is not SocketUserMessage userMessage) return Task.CompletedTask;

        AppSettings settings = _settingsProvider();

        // Bot発言の無視判定
        if (settings.IgnoreBotMessages && userMessage.Author.IsBot)
        {
            if (settings.ShowSkippedLogs)
            {
                _logger("SKIP", $"Bot発言を無視: {userMessage.Author.Username}");
            }
            return Task.CompletedTask;
        }

        // 対象チャンネル判定（スレッドの場合は親チャンネルIDも確認）
        ulong effectiveChannelId = userMessage.Channel.Id;
        if (userMessage.Channel is SocketThreadChannel thread)
        {
            if (!settings.IncludeThreadsInEnabledChannels)
            {
                return Task.CompletedTask;
            }
            effectiveChannelId = thread.ParentChannel?.Id ?? thread.Id;
        }

        if (!settings.EnabledChannelIds.Contains(effectiveChannelId))
        {
            return Task.CompletedTask;
        }

        string authorName = (userMessage.Author as SocketGuildUser)?.DisplayName
                           ?? userMessage.Author.GlobalName
                           ?? userMessage.Author.Username;

        // メンション等を人間が読める形に解決した本文を取得
        string cleanContent = userMessage.Resolve(
            userHandling: TagHandling.NameNoPrefix,
            channelHandling: TagHandling.NameNoPrefix,
            roleHandling: TagHandling.NameNoPrefix,
            everyoneHandling: TagHandling.NameNoPrefix,
            emojiHandling: TagHandling.Ignore);

        string spoken = _formatter.FormatMessage(
            settings,
            userMessage.Channel.Id,
            userMessage.Author.Id,
            authorName,
            cleanContent,
            userMessage.Attachments.Count);

        if (!string.IsNullOrWhiteSpace(spoken))
        {
            _speechQueue.Enqueue(spoken);
        }

        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectInternalAsync();
        _connectLock.Dispose();
    }
}