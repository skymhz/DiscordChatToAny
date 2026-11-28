using System.Collections.Concurrent;
using DiscordChatToAny.Models;

namespace DiscordChatToAny.Services;

public sealed class SpeechQueueService : IDisposable
{
    private readonly ITtsClient _ttsClient;
    private readonly Func<AppSettings> _settingsProvider;
    private readonly Action<string, string> _logger;

    private readonly ConcurrentQueue<string> _queue = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _workerTask;

    public SpeechQueueService(
        ITtsClient ttsClient,
        Func<AppSettings> settingsProvider,
        Action<string, string> logger)
    {
        _ttsClient = ttsClient;
        _settingsProvider = settingsProvider;
        _logger = logger;
        _workerTask = Task.Run(ProcessLoopAsync);
    }

    public void Enqueue(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        _queue.Enqueue(text);
        _signal.Release();
    }

    public void ClearQueue()
    {
        while (_queue.TryDequeue(out _)) { }
    }

    private async Task ProcessLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                await _signal.WaitAsync(_cts.Token);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (_queue.IsEmpty) continue;

            AppSettings settings = _settingsProvider();
            int threshold = settings.QueueSkipThreshold;

            if (threshold > 0)
            {
                int ttsRemaining = 0;
                try
                {
                    ttsRemaining = await _ttsClient.GetRemainingTaskCountAsync(
                        settings.BouyomiHost, settings.BouyomiPort, _cts.Token);
                }
                catch
                {
                    // 取得失敗時はアプリ内キュー数のみで判定
                }

                int totalPending = _queue.Count + ttsRemaining;
                if (totalPending > threshold && _queue.Count > 1)
                {
                    await HandleOverflowAsync(settings);
                }
            }

            if (!_queue.TryDequeue(out string? nextText) || string.IsNullOrWhiteSpace(nextText))
            {
                continue;
            }

            try
            {
                await _ttsClient.SpeakAsync(settings.BouyomiHost, settings.BouyomiPort, nextText, _cts.Token);
                _logger("BY_SEND", nextText);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger("BY_ERR", $"送信先 ({settings.BouyomiHost}:{settings.BouyomiPort}) への送信に失敗: {ex.Message}");
            }

            try
            {
                await Task.Delay(80, _cts.Token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task HandleOverflowAsync(AppSettings settings)
    {
        int dropped = 0;

        switch (settings.OverflowMode)
        {
            case QueueOverflowMode.DropOldestKeepLatest:
                while (_queue.Count > 1 && _queue.TryDequeue(out _))
                {
                    dropped++;
                }
                if (dropped > 0)
                {
                    _logger("BY_SKIP", $"キュー超過のため古い待機メッセージ {dropped} 件をスキップしました。");
                    if (settings.AnnounceSkippedCount)
                    {
                        await TrySpeakNoticeAsync(settings, $"{dropped}件スキップ");
                    }
                }
                break;

            case QueueOverflowMode.SkipCurrentAndDrop:
                while (_queue.Count > 1 && _queue.TryDequeue(out _))
                {
                    dropped++;
                }
                try
                {
                    await _ttsClient.SkipCurrentAsync(settings.BouyomiHost, settings.BouyomiPort, _cts.Token);
                }
                catch { }
                _logger("BY_SKIP", $"キュー超過のため現在読み上げ中および待機 {dropped} 件をスキップしました。");
                break;

            case QueueOverflowMode.ClearAll:
                while (_queue.TryDequeue(out _))
                {
                    dropped++;
                }
                if (dropped > 0)
                {
                    _logger("BY_SKIP", $"キュー超過のため待機メッセージ {dropped} 件を全破棄しました。");
                    if (settings.AnnounceSkippedCount)
                    {
                        await TrySpeakNoticeAsync(settings, $"{dropped}件スキップ");
                    }
                }
                break;
        }
    }

    private async Task TrySpeakNoticeAsync(AppSettings settings, string notice)
    {
        try
        {
            await _ttsClient.SpeakAsync(settings.BouyomiHost, settings.BouyomiPort, notice, _cts.Token);
        }
        catch { }
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _workerTask.Wait(1000); } catch { }
        _signal.Dispose();
        _cts.Dispose();
    }
}