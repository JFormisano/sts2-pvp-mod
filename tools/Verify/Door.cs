using System.Net.Sockets;
using System.Text.Json;
using Sts2Pvp.GameAdapter.Verify;

namespace Sts2Pvp.Verify;

/// <summary>The CLI's end of the connection to one copy of the game.</summary>
internal static class Door
{
    public static JsonElement Ask(int port, string token, string command, params string[] args) => Ask(port, token, TimeSpan.FromSeconds(60), command, args);

    public static JsonElement Ask(int port, string token, TimeSpan patience, string command, params string[] args)
    {
        string? line;
        try
        {
            using var client = new TcpClient();
            client.Connect("127.0.0.1", port);
            client.ReceiveTimeout = (int)patience.TotalMilliseconds;
            using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
            using var reader = new StreamReader(client.GetStream());
            writer.WriteLine(JsonSerializer.Serialize(new DoorRequest(token, command, args)));
            line = reader.ReadLine();
        }
        catch (Exception e) when (e is SocketException or IOException) { throw new DoorClosedException($"This copy of the game does not answer ({e.Message})."); }
        if (line == null) throw new DoorClosedException("This copy of the game hung up without an answer.");
        var reply = JsonSerializer.Deserialize<DoorReply>(line)!;
        return reply.Ok ? reply.Data ?? default : throw new VerifyException(reply.Error ?? "The game refused without saying why.");
    }
}

internal sealed class DoorClosedException(string message) : Exception(message);
