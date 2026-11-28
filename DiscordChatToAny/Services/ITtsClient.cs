namespace DiscordChatToAny.Services;

public interface ITtsClient
{
    Task SpeakAsync(string host, int port, string text, CancellationToken ct = default);
    Task SkipCurrentAsync(string host, int port, CancellationToken ct = default);
    Task<int> GetRemainingTaskCountAsync(string host, int port, CancellationToken ct = default);
}