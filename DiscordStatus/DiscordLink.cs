using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace DiscordStatus;

/// <summary>The text on the Discord profile.</summary>
public sealed record Activity(string Details, string State, long StartedAt);

/// <summary>Talks to the Discord app on this PC through its local pipe. Nothing goes to any other address.</summary>
public sealed class DiscordLink : IDisposable
{
    private const int Handshake = 0, Frame = 1, Close = 2, Ping = 3, Pong = 4;
    // Discord drops updates that come faster than about 5 in 20 seconds.
    private readonly TimeSpan _gap, _retry;
    private readonly string _pipe;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _changed = new(0, 1);
    private readonly SemaphoreSlim _writing = new(1, 1);
    private readonly Action<string> _log;
    private volatile string _appId = "";
    private volatile Activity? _want;
    private volatile string _status = "Off.";
    private volatile string? _refused;
    private int _nonce;

    public string Status => _status;

    public DiscordLink(Action<string> log, string pipe = "discord-ipc-", double gapSeconds = 5, double retrySeconds = 15)
    {
        _log = log; _pipe = pipe; _gap = TimeSpan.FromSeconds(gapSeconds); _retry = TimeSpan.FromSeconds(retrySeconds);
        _ = Task.Run(Run);
    }

    /// <summary>appId "" disconnects, which clears the status. A null activity clears it too.</summary>
    public void Set(string appId, Activity? activity)
    {
        if (_appId == appId && _want == activity) return;
        if (_appId != appId) _refused = null;
        _appId = appId; _want = activity;
        Wake();
    }

    public void Dispose() => _stop.Cancel();

    private void Wake() { try { _changed.Release(); } catch (SemaphoreFullException) { } }

    private async Task Run()
    {
        var stop = _stop.Token;
        try
        {
            while (true)
            {
                var id = _appId;
                if (id == "") { _status = "Off."; await _changed.WaitAsync(stop); continue; }
                if (_refused != null) { _status = _refused; await _changed.WaitAsync(stop); continue; }
                try { await Session(id, stop); }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { throw; }
                catch (Exception ex) when (ex is IOException or TimeoutException or JsonException or UnauthorizedAccessException or ObjectDisposedException or OperationCanceledException)
                {
                    if (_refused == null) _status = "Waiting for the Discord app on this PC.";
                }
                if (_appId == id && _refused == null) await _changed.WaitAsync(_retry, stop);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _status = "Stopped: " + ex.Message; _log("stopped: " + ex); }
    }

    private async Task Session(string id, CancellationToken stop)
    {
        using var pipe = await Connect(stop);
        await Send(pipe, Handshake, JsonSerializer.Serialize(new { v = 1, client_id = id }), stop);
        using (var wait = CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            wait.CancelAfter(TimeSpan.FromSeconds(10));
            var (op, text) = await Receive(pipe, wait.Token);
            if (op == Close) { Refused(text); return; }
        }
        _status = "Connected to Discord.";
        _log("connected to Discord");
        using var done = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var reading = ReadAll(pipe, done.Token);
        try
        {
            Activity? sent = null;
            while (!reading.IsCompleted && _appId == id)
            {
                var want = _want;
                if (want != sent)
                {
                    await Send(pipe, Frame, Command(want), stop);
                    sent = want;
                    await Task.WhenAny(Task.Delay(_gap, stop), reading);
                    stop.ThrowIfCancellationRequested();
                    continue;
                }
                var change = _changed.WaitAsync(done.Token);
                if (await Task.WhenAny(change, reading) == change) await change;
            }
            if (reading.IsCompleted) await reading;
        }
        finally { done.Cancel(); }
    }

    private async Task<NamedPipeClientStream> Connect(CancellationToken stop)
    {
        for (var i = 0; i < 10; i++)
        {
            var pipe = new NamedPipeClientStream(".", _pipe + i, PipeDirection.InOut, PipeOptions.Asynchronous);
            try { await pipe.ConnectAsync(100, stop); return pipe; }
            catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException) { await pipe.DisposeAsync(); }
            catch { await pipe.DisposeAsync(); throw; }
        }
        throw new TimeoutException();
    }

    private async Task ReadAll(Stream pipe, CancellationToken stop)
    {
        while (true)
        {
            var (op, text) = await Receive(pipe, stop);
            if (op == Ping) await Send(pipe, Pong, text, stop);
            else if (op == Close) { Refused(text); return; }
            else if (op == Frame)
            {
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.TryGetProperty("evt", out var evt) && evt.ValueKind == JsonValueKind.String && evt.GetString() == "ERROR")
                    _log("Discord did not take the status: " + text);
            }
        }
    }

    private void Refused(string text)
    {
        var code = 0; var message = "";
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.TryGetProperty("code", out var c)) code = c.GetInt32();
            if (doc.RootElement.TryGetProperty("message", out var m)) message = m.GetString() ?? "";
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException) { }
        _log($"Discord closed the connection ({code}): {message}");
        // 4000: no app has this ID. Asking again can't help until the ID is changed.
        if (code == 4000) _refused = _status = "Discord doesn't know this Application ID. Check the number.";
        else _status = "Discord closed the connection. Trying again soon.";
    }

    private string Command(Activity? a)
    {
        object? activity = null;
        if (a != null)
        {
            var d = new Dictionary<string, object> { ["timestamps"] = new { start = a.StartedAt } };
            if (Fit(a.Details) is { } details) d["details"] = details;
            if (Fit(a.State) is { } state) d["state"] = state;
            activity = d;
        }
        return JsonSerializer.Serialize(new { cmd = "SET_ACTIVITY", args = new { pid = Environment.ProcessId, activity }, nonce = (++_nonce).ToString() });
    }

    // Discord takes 2 to 128 characters.
    private static string? Fit(string s) => s.Length < 2 ? null : s.Length > 128 ? s[..128] : s;

    private async Task Send(Stream pipe, int op, string json, CancellationToken stop)
    {
        var body = Encoding.UTF8.GetBytes(json);
        var packet = new byte[8 + body.Length];
        BinaryPrimitives.WriteInt32LittleEndian(packet, op);
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(4), body.Length);
        body.CopyTo(packet, 8);
        await _writing.WaitAsync(stop);
        try { await pipe.WriteAsync(packet, stop); await pipe.FlushAsync(stop); }
        finally { _writing.Release(); }
    }

    private static async Task<(int Op, string Text)> Receive(Stream pipe, CancellationToken stop)
    {
        var head = new byte[8];
        await pipe.ReadExactlyAsync(head, stop);
        var length = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(4));
        if (length is < 0 or > 1 << 20) throw new IOException("bad packet");
        var body = new byte[length];
        await pipe.ReadExactlyAsync(body, stop);
        return (BinaryPrimitives.ReadInt32LittleEndian(head), Encoding.UTF8.GetString(body));
    }
}
