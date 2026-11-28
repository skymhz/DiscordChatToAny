namespace DiscordBouyomiTray.Models;

public enum AuthorReadMode
{
    Always = 0,          // 毎回読む
    OmitConsecutive = 1, // 連続投稿時は省略
    Never = 2            // 読まない
}

public enum CustomEmojiReadMode
{
    ReadName = 0,        // 絵文字名を読む
    CustomText = 1,      // 指定テキストに置換
    Ignore = 2           // 読み上げない（削除）
}

public enum QueueOverflowMode
{
    DropOldestKeepLatest = 0, // 古い待機分を破棄して最新を残す
    SkipCurrentAndDrop = 1,   // 棒読みちゃんの現在読み上げ中もスキップして最新へ
    ClearAll = 2              // 溜まった分を全破棄して次から再開
}

public sealed class AppSettings
{
    // Discord接続・対象チャンネル
    public string EncryptedBotToken { get; set; } = string.Empty;
    public bool AutoConnectOnStartup { get; set; } = true;
    public HashSet<ulong> EnabledChannelIds { get; set; } = [];
    public bool IncludeThreadsInEnabledChannels { get; set; } = true;

    // 読み上げルール
    public bool IgnoreBotMessages { get; set; } = true;
    public AuthorReadMode AuthorMode { get; set; } = AuthorReadMode.OmitConsecutive;
    public int MaxCharacters { get; set; } = 100; // 0 = 無制限
    public string TruncationSuffix { get; set; } = "、以下省略";

    // 特殊要素の置換
    public string UrlReplacement { get; set; } = "URLを投稿";
    public CustomEmojiReadMode EmojiMode { get; set; } = CustomEmojiReadMode.ReadName;
    public string EmojiCustomReplacement { get; set; } = "絵文字";
    public string AttachmentReplacement { get; set; } = "添付ファイルを投稿";

    // 棒読みちゃん・キュー設定
    public string BouyomiHost { get; set; } = "127.0.0.1";
    public int BouyomiPort { get; set; } = 50001;
    public int QueueSkipThreshold { get; set; } = 5; // 0 = スキップ無効
    public QueueOverflowMode OverflowMode { get; set; } = QueueOverflowMode.DropOldestKeepLatest;
    public bool AnnounceSkippedCount { get; set; } = true;

    // UI・常駐・ログ設定
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool StartMinimizedToTray { get; set; } = false;
    public int MaxLogEntries { get; set; } = 500;
    public bool ShowSkippedLogs { get; set; } = false;
}