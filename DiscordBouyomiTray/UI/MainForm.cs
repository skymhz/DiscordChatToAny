using System.Text;
using DiscordBouyomiTray.Models;
using DiscordBouyomiTray.Services;

namespace DiscordBouyomiTray.UI;

public sealed class MainForm : Form
{
    private readonly SettingsService _settingsService;
    private readonly BouyomiClient _bouyomiClient;
    private readonly MessageFormatter _formatter;
    private readonly SpeechQueueService _speechQueue;
    private readonly DiscordBridgeService _discordBridge;

    private AppSettings _settings;
    private bool _isUpdatingTreeChecks;
    private bool _isExitingApp;

    // タスクトレイ
    private readonly NotifyIcon _trayIcon;
    private readonly ContextMenuStrip _trayMenu;

    // タブ1: 接続・チャンネル
    private TextBox _txtToken = null!;
    private CheckBox _chkShowToken = null!;
    private CheckBox _chkAutoConnect = null!;
    private Button _btnConnect = null!;
    private Button _btnDisconnect = null!;
    private Label _lblConnectionStatus = null!;
    private TreeView _tvChannels = null!;
    private CheckBox _chkIncludeThreads = null!;

    // タブ2: 読み上げルール
    private CheckBox _chkIgnoreBots = null!;
    private RadioButton _rbAuthorAlways = null!;
    private RadioButton _rbAuthorOmitConsecutive = null!;
    private RadioButton _rbAuthorNever = null!;
    private NumericUpDown _numMaxChars = null!;
    private TextBox _txtTruncationSuffix = null!;
    private TextBox _txtUrlReplacement = null!;
    private ComboBox _cmbEmojiMode = null!;
    private TextBox _txtEmojiReplacement = null!;
    private TextBox _txtAttachmentReplacement = null!;

    // タブ3: 棒読みちゃん・キュー
    private TextBox _txtBouyomiHost = null!;
    private NumericUpDown _numBouyomiPort = null!;
    private Button _btnTestBouyomi = null!;
    private Button _btnTestSkip = null!;
    private NumericUpDown _numQueueThreshold = null!;
    private ComboBox _cmbOverflowMode = null!;
    private CheckBox _chkAnnounceSkipped = null!;

    // タブ4: ログ・常駐
    private CheckBox _chkMinimizeToTrayOnClose = null!;
    private CheckBox _chkStartMinimized = null!;
    private NumericUpDown _numMaxLogEntries = null!;
    private CheckBox _chkShowSkippedLogs = null!;
    private TextBox _txtLog = null!;
    private Button _btnClearLog = null!;
    private Button _btnExportLog = null!;

    // 共通アクション
    private Button _btnSaveSettings = null!;

    public MainForm()
    {
        Text = "Discord → 棒読みちゃん 連携ツール";
        Size = new Size(780, 580);
        MinimumSize = new Size(680, 480);
        StartPosition = FormStartPosition.CenterScreen;

        _settingsService = new SettingsService();
        _settings = _settingsService.Load();

        _bouyomiClient = new BouyomiClient();
        _formatter = new MessageFormatter();
        _speechQueue = new SpeechQueueService(_bouyomiClient, () => _settings, AppendLog);
        _discordBridge = new DiscordBridgeService(
            () => _settings,
            _formatter,
            _speechQueue,
            AppendLog);

        _discordBridge.ConnectionStateChanged += status =>
            SafeUi(() => _lblConnectionStatus.Text = $"状態: {status}");

        _discordBridge.GuildsUpdated += guilds =>
            SafeUi(() => PopulateChannelTree(guilds));

        _trayMenu = new ContextMenuStrip();
        _trayMenu.Items.Add("設定・ログを開く", null, (_, _) => ShowMainWindow());
        _trayMenu.Items.Add("Discord再接続", null, async (_, _) => await ConnectWithCurrentInputsAsync());
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add("終了", null, async (_, _) => await ExitApplicationAsync());

        _trayIcon = new NotifyIcon
        {
            Text = "Discord → 棒読みちゃん 連携",
            Icon = SystemIcons.Application,
            ContextMenuStrip = _trayMenu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => ShowMainWindow();
        _trayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ShowMainWindow();
            }
        };

        BuildUi();
        LoadSettingsToUi();

        Shown += async (_, _) =>
        {
            AppendLog("INFO", "アプリを起動しました。");
            if (_settings.StartMinimizedToTray)
            {
                HideToTray(showBalloon: false);
            }

            if (_settings.AutoConnectOnStartup && !string.IsNullOrWhiteSpace(_txtToken.Text))
            {
                await ConnectWithCurrentInputsAsync();
            }
        };

        FormClosing += OnFormClosing;
    }

    private void BuildUi()
    {
        var tabs = new TabControl
        {
            Dock = DockStyle.Fill
        };

        tabs.TabPages.Add(BuildConnectionAndChannelsTab());
        tabs.TabPages.Add(BuildSpeechRulesTab());
        tabs.TabPages.Add(BuildBouyomiAndQueueTab());
        tabs.TabPages.Add(BuildLogsAndTrayTab());

        var bottomPanel = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 46,
            Padding = new Padding(10, 8, 10, 8)
        };

        _btnSaveSettings = new Button
        {
            Text = "設定を保存",
            Width = 120,
            Height = 28,
            Dock = DockStyle.Right
        };
        _btnSaveSettings.Click += (_, _) => SaveUiToSettings(showMessage: true);

        var btnHideTray = new Button
        {
            Text = "トレイに格納",
            Width = 110,
            Height = 28,
            Dock = DockStyle.Right
        };
        btnHideTray.Click += (_, _) => HideToTray(showBalloon: true);

        var spacer = new Panel { Width = 8, Dock = DockStyle.Right };

        bottomPanel.Controls.Add(_btnSaveSettings);
        bottomPanel.Controls.Add(spacer);
        bottomPanel.Controls.Add(btnHideTray);

        Controls.Add(tabs);
        Controls.Add(bottomPanel);
    }

    private TabPage BuildConnectionAndChannelsTab()
    {
        var page = new TabPage("接続・チャンネル");

        var topGroup = new GroupBox
        {
            Text = "Discord Bot 接続設定",
            Dock = DockStyle.Top,
            Height = 115,
            Padding = new Padding(10)
        };

        var lblToken = new Label { Text = "Botトークン:", Left = 12, Top = 26, Width = 85 };
        _txtToken = new TextBox { Left = 102, Top = 23, Width = 430, UseSystemPasswordChar = true };
        _chkShowToken = new CheckBox { Text = "表示", Left = 540, Top = 24, Width = 60 };
        _chkShowToken.CheckedChanged += (_, _) =>
            _txtToken.UseSystemPasswordChar = !_chkShowToken.Checked;

        _chkAutoConnect = new CheckBox { Text = "起動時に自動接続", Left = 12, Top = 56, Width = 150 };
        _btnConnect = new Button { Text = "接続 / 再接続", Left = 170, Top = 52, Width = 115, Height = 28 };
        _btnConnect.Click += async (_, _) => await ConnectWithCurrentInputsAsync();

        _btnDisconnect = new Button { Text = "切断", Left = 292, Top = 52, Width = 75, Height = 28 };
        _btnDisconnect.Click += async (_, _) => await _discordBridge.DisconnectAsync();

        _lblConnectionStatus = new Label
        {
            Text = "状態: 未接続",
            Left = 380,
            Top = 58,
            Width = 340,
            AutoEllipsis = true
        };

        topGroup.Controls.AddRange([
            lblToken, _txtToken, _chkShowToken,
            _chkAutoConnect, _btnConnect, _btnDisconnect, _lblConnectionStatus
        ]);

        var channelGroup = new GroupBox
        {
            Text = "読み上げ対象チャンネル（参加サーバー一覧・チェックボックス）",
            Dock = DockStyle.Fill,
            Padding = new Padding(10)
        };

        _chkIncludeThreads = new CheckBox
        {
            Text = "チェックしたチャンネル内のスレッド投稿も読み上げる",
            Dock = DockStyle.Top,
            Height = 24
        };

        _tvChannels = new TreeView
        {
            Dock = DockStyle.Fill,
            CheckBoxes = true,
            HideSelection = false
        };
        _tvChannels.AfterCheck += OnChannelTreeAfterCheck;

        channelGroup.Controls.Add(_tvChannels);
        channelGroup.Controls.Add(_chkIncludeThreads);

        page.Controls.Add(channelGroup);
        page.Controls.Add(topGroup);
        return page;
    }

    private TabPage BuildSpeechRulesTab()
    {
        var page = new TabPage("読み上げルール");
        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(12)
        };

        var grpBasic = new GroupBox { Text = "基本ルール", Width = 710, Height = 125, Padding = new Padding(10) };
        _chkIgnoreBots = new CheckBox { Text = "Botの発言を読み上げない（無視する）", Left = 14, Top = 24, Width = 320 };

        var lblAuthor = new Label { Text = "投稿者名の読み上げ:", Left = 14, Top = 54, Width = 135 };
        _rbAuthorAlways = new RadioButton { Text = "毎回読む", Left = 155, Top = 52, Width = 95 };
        _rbAuthorOmitConsecutive = new RadioButton { Text = "連続投稿時は省略", Left = 255, Top = 52, Width = 145 };
        _rbAuthorNever = new RadioButton { Text = "読まない", Left = 405, Top = 52, Width = 95 };

        var lblMaxChars = new Label { Text = "文字数制限 (0=無制限):", Left = 14, Top = 86, Width = 155 };
        _numMaxChars = new NumericUpDown { Left = 172, Top = 84, Width = 75, Minimum = 0, Maximum = 2000 };
        var lblSuffix = new Label { Text = "超過時の末尾:", Left = 260, Top = 86, Width = 95 };
        _txtTruncationSuffix = new TextBox { Left = 358, Top = 83, Width = 150 };

        grpBasic.Controls.AddRange([
            _chkIgnoreBots, lblAuthor, _rbAuthorAlways, _rbAuthorOmitConsecutive, _rbAuthorNever,
            lblMaxChars, _numMaxChars, lblSuffix, _txtTruncationSuffix
        ]);

        var grpReplace = new GroupBox { Text = "URL・カスタム絵文字・添付ファイルの置換", Width = 710, Height = 155, Padding = new Padding(10) };

        var lblUrl = new Label { Text = "URL置換文言:", Left = 14, Top = 28, Width = 130 };
        _txtUrlReplacement = new TextBox { Left = 150, Top = 25, Width = 240 };

        var lblEmojiMode = new Label { Text = "カスタム絵文字:", Left = 14, Top = 62, Width = 130 };
        _cmbEmojiMode = new ComboBox { Left = 150, Top = 59, Width = 175, DropDownStyle = ComboBoxStyle.DropDownList };
        _cmbEmojiMode.Items.AddRange(["絵文字名を読む", "指定文言に置換", "読み上げない"]);

        var lblEmojiText = new Label { Text = "置換文言:", Left = 335, Top = 62, Width = 68 };
        _txtEmojiReplacement = new TextBox { Left = 405, Top = 59, Width = 150 };

        var lblAttach = new Label { Text = "添付ファイル置換:", Left = 14, Top = 96, Width = 130 };
        _txtAttachmentReplacement = new TextBox { Left = 150, Top = 93, Width = 240 };

        grpReplace.Controls.AddRange([
            lblUrl, _txtUrlReplacement,
            lblEmojiMode, _cmbEmojiMode, lblEmojiText, _txtEmojiReplacement,
            lblAttach, _txtAttachmentReplacement
        ]);

        layout.Controls.Add(grpBasic);
        layout.Controls.Add(grpReplace);
        page.Controls.Add(layout);
        return page;
    }

    private TabPage BuildBouyomiAndQueueTab()
    {
        var page = new TabPage("棒読みちゃん・キュー");
        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(12)
        };

        var grpBouyomi = new GroupBox { Text = "棒読みちゃん接続（TCP Socket）", Width = 710, Height = 105, Padding = new Padding(10) };
        var lblHost = new Label { Text = "ホスト:", Left = 14, Top = 28, Width = 55 };
        _txtBouyomiHost = new TextBox { Left = 72, Top = 25, Width = 160 };

        var lblPort = new Label { Text = "ポート:", Left = 245, Top = 28, Width = 50 };
        _numBouyomiPort = new NumericUpDown { Left = 298, Top = 25, Width = 85, Minimum = 1, Maximum = 65535 };

        _btnTestBouyomi = new Button { Text = "テスト発話", Left = 400, Top = 23, Width = 105, Height = 28 };
        _btnTestBouyomi.Click += async (_, _) => await TestBouyomiSpeakAsync();

        _btnTestSkip = new Button { Text = "現在スキップ", Left = 515, Top = 23, Width = 110, Height = 28 };
        _btnTestSkip.Click += async (_, _) => await TestBouyomiSkipAsync();

        var lblVoiceNote = new Label
        {
            Text = "※ 速度・音程・音量・声質は棒読みちゃん側の設定に従います。",
            Left = 14,
            Top = 62,
            Width = 520
        };

        grpBouyomi.Controls.AddRange([
            lblHost, _txtBouyomiHost, lblPort, _numBouyomiPort,
            _btnTestBouyomi, _btnTestSkip, lblVoiceNote
        ]);

        var grpQueue = new GroupBox { Text = "キュー・スキップ制御", Width = 710, Height = 130, Padding = new Padding(10) };
        var lblThreshold = new Label { Text = "スキップ閾値 (0=無効):", Left = 14, Top = 28, Width = 150 };
        _numQueueThreshold = new NumericUpDown { Left = 168, Top = 25, Width = 75, Minimum = 0, Maximum = 200 };

        var lblOverflow = new Label { Text = "閾値超過時の挙動:", Left = 260, Top = 28, Width = 115 };
        _cmbOverflowMode = new ComboBox { Left = 378, Top = 25, Width = 290, DropDownStyle = ComboBoxStyle.DropDownList };
        _cmbOverflowMode.Items.AddRange([
            "古い待機分を破棄して最新を残す",
            "現在読み上げ中もスキップして最新へ",
            "溜まった待機分を全破棄して次から再開"
        ]);

        _chkAnnounceSkipped = new CheckBox
        {
            Text = "スキップ発生時に件数を棒読みちゃんで通知する",
            Left = 14,
            Top = 64,
            Width = 380
        };

        grpQueue.Controls.AddRange([
            lblThreshold, _numQueueThreshold, lblOverflow, _cmbOverflowMode, _chkAnnounceSkipped
        ]);

        layout.Controls.Add(grpBouyomi);
        layout.Controls.Add(grpQueue);
        page.Controls.Add(layout);
        return page;
    }

    private TabPage BuildLogsAndTrayTab()
    {
        var page = new TabPage("ログ・常駐");

        var topPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 92,
            Padding = new Padding(10, 8, 10, 4)
        };

        _chkMinimizeToTrayOnClose = new CheckBox
        {
            Text = "閉じるボタンでトレイに常駐する",
            Left = 6,
            Top = 4,
            Width = 240
        };
        _chkStartMinimized = new CheckBox
        {
            Text = "起動時にトレイへ格納する",
            Left = 255,
            Top = 4,
            Width = 220
        };
        _chkShowSkippedLogs = new CheckBox
        {
            Text = "SKIPログを表示",
            Left = 485,
            Top = 4,
            Width = 150
        };

        var lblMaxLog = new Label { Text = "ログ保持上限:", Left = 6, Top = 36, Width = 95 };
        _numMaxLogEntries = new NumericUpDown { Left = 105, Top = 33, Width = 80, Minimum = 50, Maximum = 10000, Increment = 50 };

        _btnExportLog = new Button { Text = "ログ保存", Left = 205, Top = 32, Width = 95, Height = 26 };
        _btnExportLog.Click += (_, _) => ExportLogToFile();

        _btnClearLog = new Button { Text = "ログ消去", Left = 308, Top = 32, Width = 95, Height = 26 };
        _btnClearLog.Click += (_, _) => _txtLog.Clear();

        topPanel.Controls.AddRange([
            _chkMinimizeToTrayOnClose, _chkStartMinimized, _chkShowSkippedLogs,
            lblMaxLog, _numMaxLogEntries, _btnExportLog, _btnClearLog
        ]);

        _txtLog = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            Font = new Font("Consolas", 9.5f)
        };

        page.Controls.Add(_txtLog);
        page.Controls.Add(topPanel);
        return page;
    }

    private void LoadSettingsToUi()
    {
        _txtToken.Text = _settingsService.GetDecryptedToken(_settings);
        _chkAutoConnect.Checked = _settings.AutoConnectOnStartup;
        _chkIncludeThreads.Checked = _settings.IncludeThreadsInEnabledChannels;

        _chkIgnoreBots.Checked = _settings.IgnoreBotMessages;
        _rbAuthorAlways.Checked = _settings.AuthorMode == AuthorReadMode.Always;
        _rbAuthorOmitConsecutive.Checked = _settings.AuthorMode == AuthorReadMode.OmitConsecutive;
        _rbAuthorNever.Checked = _settings.AuthorMode == AuthorReadMode.Never;

        _numMaxChars.Value = Math.Clamp(_settings.MaxCharacters, _numMaxChars.Minimum, _numMaxChars.Maximum);
        _txtTruncationSuffix.Text = _settings.TruncationSuffix;
        _txtUrlReplacement.Text = _settings.UrlReplacement;
        _cmbEmojiMode.SelectedIndex = (int)_settings.EmojiMode;
        _txtEmojiReplacement.Text = _settings.EmojiCustomReplacement;
        _txtAttachmentReplacement.Text = _settings.AttachmentReplacement;

        _txtBouyomiHost.Text = _settings.BouyomiHost;
        _numBouyomiPort.Value = Math.Clamp(_settings.BouyomiPort, _numBouyomiPort.Minimum, _numBouyomiPort.Maximum);
        _numQueueThreshold.Value = Math.Clamp(_settings.QueueSkipThreshold, _numQueueThreshold.Minimum, _numQueueThreshold.Maximum);
        _cmbOverflowMode.SelectedIndex = (int)_settings.OverflowMode;
        _chkAnnounceSkipped.Checked = _settings.AnnounceSkippedCount;

        _chkMinimizeToTrayOnClose.Checked = _settings.MinimizeToTrayOnClose;
        _chkStartMinimized.Checked = _settings.StartMinimizedToTray;
        _numMaxLogEntries.Value = Math.Clamp(_settings.MaxLogEntries, _numMaxLogEntries.Minimum, _numMaxLogEntries.Maximum);
        _chkShowSkippedLogs.Checked = _settings.ShowSkippedLogs;
    }

    private void SaveUiToSettings(bool showMessage)
    {
        var updated = new AppSettings
        {
            AutoConnectOnStartup = _chkAutoConnect.Checked,
            EnabledChannelIds = CollectCheckedChannelIds(),
            IncludeThreadsInEnabledChannels = _chkIncludeThreads.Checked,
            IgnoreBotMessages = _chkIgnoreBots.Checked,
            AuthorMode = _rbAuthorAlways.Checked
                ? AuthorReadMode.Always
                : _rbAuthorNever.Checked
                    ? AuthorReadMode.Never
                    : AuthorReadMode.OmitConsecutive,
            MaxCharacters = (int)_numMaxChars.Value,
            TruncationSuffix = _txtTruncationSuffix.Text,
            UrlReplacement = _txtUrlReplacement.Text,
            EmojiMode = (CustomEmojiReadMode)Math.Max(0, _cmbEmojiMode.SelectedIndex),
            EmojiCustomReplacement = _txtEmojiReplacement.Text,
            AttachmentReplacement = _txtAttachmentReplacement.Text,
            BouyomiHost = string.IsNullOrWhiteSpace(_txtBouyomiHost.Text) ? "127.0.0.1" : _txtBouyomiHost.Text.Trim(),
            BouyomiPort = (int)_numBouyomiPort.Value,
            QueueSkipThreshold = (int)_numQueueThreshold.Value,
            OverflowMode = (QueueOverflowMode)Math.Max(0, _cmbOverflowMode.SelectedIndex),
            AnnounceSkippedCount = _chkAnnounceSkipped.Checked,
            MinimizeToTrayOnClose = _chkMinimizeToTrayOnClose.Checked,
            StartMinimizedToTray = _chkStartMinimized.Checked,
            MaxLogEntries = (int)_numMaxLogEntries.Value,
            ShowSkippedLogs = _chkShowSkippedLogs.Checked,
            EncryptedBotToken = _settings.EncryptedBotToken
        };

        _settingsService.SetEncryptedToken(updated, _txtToken.Text);
        _settingsService.Save(updated);
        _settings = updated;

        AppendLog("INFO", "設定を保存しました。");
        if (showMessage)
        {
            MessageBox.Show(this, "設定を保存しました。", "保存完了", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private HashSet<ulong> CollectCheckedChannelIds()
    {
        var ids = new HashSet<ulong>(_settings.EnabledChannelIds);

        // ツリーに表示されているチャンネルのチェック状態を反映
        foreach (TreeNode guildNode in _tvChannels.Nodes)
        {
            foreach (TreeNode chNode in guildNode.Nodes)
            {
                if (chNode.Tag is ulong channelId)
                {
                    if (chNode.Checked)
                    {
                        ids.Add(channelId);
                    }
                    else
                    {
                        ids.Remove(channelId);
                    }
                }
            }
        }

        return ids;
    }

    private void PopulateChannelTree(IReadOnlyList<GuildChannelTreeItem> guilds)
    {
        _isUpdatingTreeChecks = true;
        try
        {
            _tvChannels.BeginUpdate();
            _tvChannels.Nodes.Clear();

            foreach (var guild in guilds)
            {
                var guildNode = new TreeNode($"{guild.GuildName}")
                {
                    Tag = $"guild:{guild.GuildId}"
                };

                int checkedCount = 0;
                foreach (var ch in guild.Channels)
                {
                    bool isChecked = _settings.EnabledChannelIds.Contains(ch.ChannelId);
                    if (isChecked) checkedCount++;

                    var chNode = new TreeNode($"#{ch.ChannelName}  [{ch.CategoryName}]")
                    {
                        Tag = ch.ChannelId,
                        Checked = isChecked
                    };
                    guildNode.Nodes.Add(chNode);
                }

                guildNode.Checked = guild.Channels.Count > 0 && checkedCount == guild.Channels.Count;
                guildNode.Expand();
                _tvChannels.Nodes.Add(guildNode);
            }
        }
        finally
        {
            _tvChannels.EndUpdate();
            _isUpdatingTreeChecks = false;
        }
    }

    private void OnChannelTreeAfterCheck(object? sender, TreeViewEventArgs e)
    {
        if (_isUpdatingTreeChecks || e.Node is null) return;

        _isUpdatingTreeChecks = true;
        try
        {
            // サーバーノードが操作されたら配下チャンネルへ一括反映
            if (e.Node.Parent is null && e.Node.Nodes.Count > 0)
            {
                foreach (TreeNode child in e.Node.Nodes)
                {
                    child.Checked = e.Node.Checked;
                }
            }
            else if (e.Node.Parent is not null)
            {
                var parent = e.Node.Parent;
                parent.Checked = parent.Nodes.Cast<TreeNode>().All(n => n.Checked);
            }
        }
        finally
        {
            _isUpdatingTreeChecks = false;
        }

        _settings.EnabledChannelIds = CollectCheckedChannelIds();
    }

    private async Task ConnectWithCurrentInputsAsync()
    {
        SaveUiToSettings(showMessage: false);
        string token = _settingsService.GetDecryptedToken(_settings);
        await _discordBridge.ConnectAsync(token);
    }

    private async Task TestBouyomiSpeakAsync()
    {
        string host = string.IsNullOrWhiteSpace(_txtBouyomiHost.Text) ? "127.0.0.1" : _txtBouyomiHost.Text.Trim();
        int port = (int)_numBouyomiPort.Value;
        try
        {
            await _bouyomiClient.SpeakAsync(host, port, "棒読みちゃん連携テストです。");
            AppendLog("INFO", $"棒読みちゃん ({host}:{port}) にテスト発話を送信しました。");
        }
        catch (Exception ex)
        {
            AppendLog("ERROR", $"棒読みちゃんテスト送信失敗: {ex.Message}");
            MessageBox.Show(this, $"接続できませんでした:\n{ex.Message}", "送信エラー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task TestBouyomiSkipAsync()
    {
        string host = string.IsNullOrWhiteSpace(_txtBouyomiHost.Text) ? "127.0.0.1" : _txtBouyomiHost.Text.Trim();
        int port = (int)_numBouyomiPort.Value;
        try
        {
            await _bouyomiClient.SkipCurrentAsync(host, port);
            AppendLog("INFO", "棒読みちゃんにスキップコマンドを送信しました。");
        }
        catch (Exception ex)
        {
            AppendLog("ERROR", $"スキップ送信失敗: {ex.Message}");
        }
    }

    private void AppendLog(string level, string message)
    {
        if (level == "SKIP" && !_settings.ShowSkippedLogs)
        {
            return;
        }

        string line = $"[{DateTime.Now:HH:mm:ss}] [{level}] {message}";
        SafeUi(() =>
        {
            int maxLines = Math.Max(50, _settings.MaxLogEntries);
            var lines = _txtLog.Lines.ToList();
            lines.Add(line);
            if (lines.Count > maxLines)
            {
                lines = lines.Skip(lines.Count - maxLines).ToList();
            }
            _txtLog.Lines = lines.ToArray();
            _txtLog.SelectionStart = _txtLog.Text.Length;
            _txtLog.ScrollToCaret();
        });
    }

    private void ExportLogToFile()
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "テキストファイル (*.txt)|*.txt|すべてのファイル (*.*)|*.*",
            FileName = $"bouyomi_log_{DateTime.Now:yyyyMMdd_HHmmss}.txt"
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            File.WriteAllText(dialog.FileName, _txtLog.Text, Encoding.UTF8);
            AppendLog("INFO", $"ログを保存しました: {dialog.FileName}");
        }
    }

    private void ShowMainWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void HideToTray(bool showBalloon)
    {
        Hide();
        if (showBalloon)
        {
            _trayIcon.ShowBalloonTip(1500, "タスクトレイ常駐中", "バックグラウンドで読み上げを継続しています。", ToolTipIcon.Info);
        }
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_isExitingApp && e.CloseReason == CloseReason.UserClosing && _chkMinimizeToTrayOnClose.Checked)
        {
            e.Cancel = true;
            HideToTray(showBalloon: true);
        }
    }

    private async Task ExitApplicationAsync()
    {
        _isExitingApp = true;
        SaveUiToSettings(showMessage: false);

        await _discordBridge.DisposeAsync();
        _speechQueue.Dispose();

        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _trayMenu.Dispose();

        Application.Exit();
    }

    private void SafeUi(Action action)
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired)
        {
            BeginInvoke(action);
        }
        else
        {
            action();
        }
    }
}