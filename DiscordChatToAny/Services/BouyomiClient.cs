using System.Net.Sockets;
using System.Text;

namespace DiscordChatToAny.Services;

public sealed class BouyomiClient : ITtsClient
{
    private const short CmdTalk = 0x0001;
    private const short CmdSkip = 0x0040;
    private const short CmdGetTaskCount = 0x0130;

    public async Task SpeakAsync(string host, int port, string text, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return;

        byte[] body = Encoding.UTF8.GetBytes(text);
        using var ms = new MemoryStream(15 + body.Length);
        using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            bw.Write(CmdTalk);        // コマンド: 読み上げ
            bw.Write((short)-1);      // 速度: 棒読みちゃん設定に従う
            bw.Write((short)-1);      // 音程: 棒読みちゃん設定に従う
            bw.Write((short)-1);      // 音量: 棒読みちゃん設定に従う
            bw.Write((short)0);       // 声質: 棒読みちゃん設定に従う
            bw.Write((byte)0);        // 文字コード: UTF-8
            bw.Write(body.Length);    // データ長
            bw.Write(body);
        }

        byte[] packet = ms.ToArray();
        using var tcp = new TcpClient();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(2));

        await tcp.ConnectAsync(host, port, timeoutCts.Token);
        await using NetworkStream stream = tcp.GetStream();
        await stream.WriteAsync(packet, timeoutCts.Token);
        await stream.FlushAsync(timeoutCts.Token);
    }

    public async Task SkipCurrentAsync(string host, int port, CancellationToken ct = default)
    {
        byte[] packet = BitConverter.GetBytes(CmdSkip);
        using var tcp = new TcpClient();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(2));

        await tcp.ConnectAsync(host, port, timeoutCts.Token);
        await using NetworkStream stream = tcp.GetStream();
        await stream.WriteAsync(packet, timeoutCts.Token);
        await stream.FlushAsync(timeoutCts.Token);
    }

    public async Task<int> GetRemainingTaskCountAsync(string host, int port, CancellationToken ct = default)
    {
        byte[] packet = BitConverter.GetBytes(CmdGetTaskCount);
        using var tcp = new TcpClient();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(2));

        await tcp.ConnectAsync(host, port, timeoutCts.Token);
        await using NetworkStream stream = tcp.GetStream();
        await stream.WriteAsync(packet, timeoutCts.Token);
        await stream.FlushAsync(timeoutCts.Token);

        byte[] buffer = new byte[4];
        int read = 0;
        while (read < 4)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(read, 4 - read), timeoutCts.Token);
            if (n == 0) break;
            read += n;
        }

        return read == 4 ? BitConverter.ToInt32(buffer, 0) : 0;
    }
}