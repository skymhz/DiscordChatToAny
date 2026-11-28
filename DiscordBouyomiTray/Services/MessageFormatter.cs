using System.Text.RegularExpressions;
using DiscordBouyomiTray.Models;

namespace DiscordBouyomiTray.Services;

public sealed partial class MessageFormatter
{
    private ulong? _lastAuthorId;
    private ulong? _lastChannelId;

    [GeneratedRegex(@"https?://\S+", RegexOptions.Compiled)]
    private static partial Regex UrlRegex();

    [GeneratedRegex(@"<a?:([a-zA-Z0-9_]+):\d+>", RegexOptions.Compiled)]
    private static partial Regex CustomEmojiRegex();

    [GeneratedRegex(@"\s+", RegexOptions.Compiled)]
    private static partial Regex WhitespaceRegex();

    public void ResetHistory()
    {
        _lastAuthorId = null;
        _lastChannelId = null;
    }

    public string FormatMessage(
        AppSettings settings,
        ulong channelId,
        ulong authorId,
        string authorDisplayName,
        string cleanContent,
        int attachmentCount)
    {
        string text = cleanContent ?? string.Empty;

        // 1. URL置換
        if (!string.IsNullOrEmpty(text))
        {
            text = UrlRegex().Replace(text, settings.UrlReplacement ?? string.Empty);
        }

        // 2. カスタム絵文字置換
        if (!string.IsNullOrEmpty(text))
        {
            text = settings.EmojiMode switch
            {
                CustomEmojiReadMode.ReadName => CustomEmojiRegex().Replace(text, "$1"),
                CustomEmojiReadMode.CustomText => CustomEmojiRegex().Replace(text, settings.EmojiCustomReplacement ?? string.Empty),
                CustomEmojiReadMode.Ignore => CustomEmojiRegex().Replace(text, string.Empty),
                _ => text
            };
        }

        // 3. 連続空白・改行の正規化
        text = WhitespaceRegex().Replace(text, " ").Trim();

        // 4. 添付ファイルの扱い
        if (attachmentCount > 0 && !string.IsNullOrWhiteSpace(settings.AttachmentReplacement))
        {
            text = string.IsNullOrEmpty(text)
                ? settings.AttachmentReplacement
                : $"{text}。{settings.AttachmentReplacement}";
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        // 5. 文字数制限と「以下省略」
        if (settings.MaxCharacters > 0 && text.Length > settings.MaxCharacters)
        {
            text = text[..settings.MaxCharacters] + (settings.TruncationSuffix ?? "、以下省略");
        }

        // 6. 投稿者名の付与
        bool isSameAuthorInSameChannel = (_lastAuthorId == authorId && _lastChannelId == channelId);
        string result = settings.AuthorMode switch
        {
            AuthorReadMode.Always => $"{authorDisplayName}。{text}",
            AuthorReadMode.OmitConsecutive => isSameAuthorInSameChannel ? text : $"{authorDisplayName}。{text}",
            AuthorReadMode.Never => text,
            _ => text
        };

        _lastAuthorId = authorId;
        _lastChannelId = channelId;

        return result;
    }
}