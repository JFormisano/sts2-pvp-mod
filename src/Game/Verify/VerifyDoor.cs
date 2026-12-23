using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Godot;
using Sts2Pvp.GameAdapter.Verify;

namespace Sts2Pvp.Game.Verify;

/// <summary>
/// TEST-ONLY. The connection the verification CLI drives the game through (.claude/skills/verify). Closed unless STS2PVP_VERIFY=port:token is
/// set. It listens on this PC only (127.0.0.1) and answers nothing without the token. Knows Godot only: what belongs to this game is
/// added by <see cref="GameVerify"/>, so tools/Verify/standin can test all of this without the game.
/// </summary>
internal sealed class VerifyDoor
{
    public delegate Task<object?> Handler(string[] args);

    private readonly DoorSetting _setting;
    private readonly ConcurrentQueue<(DoorRequest Request, TaskCompletionSource<DoorReply> Reply)> _waiting = new();
    private readonly Dictionary<string, Handler> _handlers = new();
    private bool _busy;

    public ScreenReader Screen { get; }
    public Hands Hands { get; }

    public VerifyDoor(SceneTree tree, DoorSetting setting)
    {
        _setting = setting;
        Screen = new ScreenReader(tree);
        Hands = new Hands(tree, Screen);
        var camera = new Camera(tree);
        On("look", _ => Now(Screen.Read().Select(s => s.Item)));
        On("hover", async a => await Hands.HoverAsync(a[0]));
        On("click", async a => await Hands.ClickAsync(a[0]));
        On("rightclick", async a => await Hands.ClickAsync(a[0], MouseButton.Right));
        On("drag", async a => await Hands.DragAsync(a[0], a[1]));
        On("scroll", async a => { await Hands.ScrollAsync(a[0], int.Parse(a[1])); return null; });
        On("type", async a => { await Hands.TypeAsync(a[0]); return null; });
        On("key", async a => { await Hands.KeyAsync(a[0]); return null; });
        On("pad", async a => { await Hands.PadAsync(a[0]); return null; });
        On("shot", async a => { await camera.ShotAsync(a[0]); return null; });
        On("film", a => { camera.StartFilm(a[0]); return Now(null); });
        On("cut", async _ => await camera.StopFilmAsync());
        On("quit", _ => { tree.CreateTimer(0.3).Timeout += () => tree.Quit(); return Now(null); });
        tree.ProcessFrame += Frame;
    }

    public void On(string command, Handler handler) => _handlers[command] = handler;
    private static Task<object?> Now(object? data) => Task.FromResult(data);

    public void Open()
    {
        var listener = new TcpListener(IPAddress.Loopback, _setting.Port);
        listener.Start();
        _ = Task.Run(async () =>
        {
            while (true) { var client = await listener.AcceptTcpClientAsync(); _ = Task.Run(() => ServeAsync(client)); }
        });
    }

    private async Task ServeAsync(TcpClient client)
    {
        try
        {
            using var _ = client;
            using var reader = new StreamReader(client.GetStream());
            await using var writer = new StreamWriter(client.GetStream());
            DoorReply reply;
            if (JsonSerializer.Deserialize<DoorRequest>(await reader.ReadLineAsync() ?? "null") is not { } request || request.Token != _setting.Token)
                reply = new(false, "Wrong token.");
            else
            {
                var done = new TaskCompletionSource<DoorReply>(TaskCreationOptions.RunContinuationsAsynchronously);
                _waiting.Enqueue((request, done));
                reply = await done.Task;
            }
            await writer.WriteLineAsync(JsonSerializer.Serialize(reply));
        }
        catch (Exception e) when (e is IOException or JsonException or SocketException) { } // the CLI gave up, or something else knocked
    }

    /// <summary>Commands run on the game's thread, one at a time, in the order they came.</summary>
    private void Frame()
    {
        if (_busy || !_waiting.TryDequeue(out var next)) return;
        _busy = true;
        _ = RunAsync(next.Request, next.Reply);
    }

    private async Task RunAsync(DoorRequest request, TaskCompletionSource<DoorReply> done)
    {
        DoorReply reply;
        try
        {
            reply = _handlers.TryGetValue(request.Command, out var handler)
                ? new(true, null, JsonSerializer.SerializeToElement(await handler(request.Args)))
                : new(false, $"The game does not know '{request.Command}'. Is this an older build?");
        }
        catch (LocatorException e) { reply = new(false, e.Message); }
        catch (Exception e) { reply = new(false, $"{request.Command} broke in the game: {e}"); }
        _busy = false;
        done.SetResult(reply);
    }
}
