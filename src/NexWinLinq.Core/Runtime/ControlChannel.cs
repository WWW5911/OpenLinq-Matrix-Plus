using System.IO.Pipes;
using System.Text;
using System.Text.Json.Nodes;

namespace NexWinLinq.Core.Runtime;

/// <summary>
/// How the MCP (an AI assistant) talks to the running app. The app — the window or the tray
/// runner, whichever is running — is the only process that drives the strip; the MCP sends
/// it requests over a named pipe that only the same Windows user can open.
///
/// One request per connection: a JSON object on one line, answered by one JSON line.
/// Requests: <c>{"op":"status"}</c>, <c>{"op":"list"}</c>, <c>{"op":"show","path":…,"fps":…}</c>,
/// <c>{"op":"showProfile","profile":{…},"title":…}</c>, <c>{"op":"brightness","percent":…}</c>.
/// Answers: <c>{"ok":true,…}</c> or <c>{"ok":false,"error":"…"}</c>.
/// </summary>
public static class ControlChannel
{
    public static string PipeName => AppInfo.Id + ".Control";

    /// <summary>The answer while the person has not allowed AI control (read by the AI, so in English).</summary>
    public static readonly string NotAllowed =
        $"AI control is switched off. Ask the user to open {AppInfo.Name}, click \"AI 設計\" (AI design) " +
        "and turn on \"允許 AI 控制燈條\" (Allow AI to control the strip), then try again.";

    public static JsonObject Ok(JsonObject? body = null)
    {
        var o = body ?? new JsonObject();
        o["ok"] = true;
        return o;
    }

    public static JsonObject Fail(string error) => new() { ["ok"] = false, ["error"] = error };

    /// <summary>Send one request. Throws <see cref="TimeoutException"/> when nothing is listening.</summary>
    public static async Task<JsonObject> SendAsync(JsonObject request, int connectTimeoutMs = 1500,
        string? pipeName = null, CancellationToken ct = default)
    {
        using var pipe = new NamedPipeClientStream(".", pipeName ?? PipeName, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(connectTimeoutMs, ct).ConfigureAwait(false);
        using var reader = new StreamReader(pipe, new UTF8Encoding(false), leaveOpen: true);
        using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
        await writer.WriteLineAsync(request.ToJsonString().AsMemory(), ct).ConfigureAwait(false);
        string? line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
        return line is not null && JsonNode.Parse(line) is JsonObject answer
            ? answer
            : Fail("the app closed the connection without answering.");
    }
}

/// <summary>Listens on <see cref="ControlChannel.PipeName"/> and answers each request with a handler.</summary>
public sealed class ControlServer : IDisposable
{
    private readonly Func<JsonObject, Task<JsonObject>> _handler;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;

    /// <param name="pipeName">Only for tests: a private pipe instead of the app's.</param>
    public ControlServer(Func<JsonObject, Task<JsonObject>> handler, string? pipeName = null)
    {
        _handler = handler;
        _pipeName = pipeName ?? ControlChannel.PipeName;
    }

    public void Start() => _loop ??= Task.Run(() => LoopAsync(_cts.Token));

    private async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(_pipeName, PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(ct).ConfigureAwait(false);
                await ServeAsync(pipe, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception)
            {
                // A broken client must never stop the listener; pause briefly in case the pipe itself fails.
                try { await Task.Delay(200, ct).ConfigureAwait(false); } catch (OperationCanceledException) { break; }
            }
        }
    }

    private async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        using var reader = new StreamReader(pipe, new UTF8Encoding(false), leaveOpen: true);
        using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
        string? line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
        if (line is null) return;

        JsonObject answer;
        try
        {
            answer = JsonNode.Parse(line) is JsonObject request
                ? await _handler(request).ConfigureAwait(false)
                : ControlChannel.Fail("a request must be a JSON object.");
        }
        catch (Exception ex) { answer = ControlChannel.Fail(ex.Message); }
        await writer.WriteLineAsync(answer.ToJsonString().AsMemory(), ct).ConfigureAwait(false);
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _loop?.Wait(1000); } catch { }
        _cts.Dispose();
    }
}
