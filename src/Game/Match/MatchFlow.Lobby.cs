using System.Net;
using System.Net.Sockets;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace Sts2Pvp.Game;

internal sealed partial class MatchFlow
{
    // ---------------------------------------------------------------- lobby

    private static CancellationTokenSource? _connecting;
    public static bool Busy => Current != null || _connecting != null;
    /// <summary>The seed of the match being hosted, known before anyone has connected. Null when joining.</summary>
    public static string? HostSeed { get; private set; }
    /// <summary>The custom duel limits this player hosts with. Kept for a rematch and the next time they host.</summary>
    public static CustomDuelRules HostRules { get; private set; } = new();

    /// <summary>Host: change a limit in the lobby, before or after the other player has arrived.</summary>
    public static void ChangeRules(CustomDuelRules rules)
    {
        HostRules = rules;
        // A limit that leaves the host's own loadout over it takes the host's Ready back first.
        if (Current is { Match.LocalReady: true } f && f.Match.Mode == MatchMode.CustomDuel && LoadoutProblems(rules).Count > 0) f.Unready();
        Current?.Match.SetRules(rules);
    }

    /// <summary>Why the picked character's loadout can't be readied with these rules; empty if it can. The same check
    /// the duel itself makes. The test setting stands in for the builder and is not held back, so a refusal can be tested.</summary>
    public static IReadOnlyList<string> LoadoutProblems(CustomDuelRules rules) =>
        GameLoadouts.TestSwitchOn ? Array.Empty<string>()
            : GameLoadouts.Draft(PortraitRow.Picked.Id.Entry)?.Problems(rules, GameLoadouts.Name) ?? Array.Empty<string>();

    public bool LoadoutFits => Match.Mode != MatchMode.CustomDuel || LoadoutProblems(Match.Rules).Count == 0;

    /// <summary>Change character in the lobby, before or after the other player has arrived.</summary>
    public static void Pick(CharacterModel character)
    {
        PortraitRow.Picked = character;
        Current?.Match.PickCharacter(character.Id.Entry);
    }

    /// <param name="address">Null to host, else the host's address.</param>
    public static Task ConnectAsync(string? address, string? seed = null, bool autoReady = false, MatchMode mode = MatchMode.Full)
    {
        bool host = address == null;
        return ConnectAsync(host, host ? $"hosting on port {TcpTransport.DefaultPort}" : "joining", async ct => host
            ? await TcpTransport.AcceptAsync(TcpTransport.DefaultPort, ct)
            : await TcpTransport.ConnectAsync(address!, TcpTransport.DefaultPort, ct), seed, autoReady, SteamInvites.Available ? SteamInvites.MyName : "", mode);
    }

    /// <summary>The same match over Steam: null to host and invite a friend, else the Steam id of the friend who invited us.</summary>
    public static Task ConnectSteamAsync(ulong? inviter, string? seed = null, MatchMode mode = MatchMode.Full)
    {
        bool host = inviter == null;
        return ConnectAsync(host, host ? "hosting for a Steam friend" : "joining a Steam friend",
            ct => host ? SteamInvites.HostAsync(ct) : SteamInvites.JoinAsync(inviter!.Value, ct), seed, false, SteamInvites.MyName, mode);
    }

    private static async Task ConnectAsync(bool host, string what, Func<CancellationToken, Task<ITransport>> open,
        string? seed, bool autoReady, string name, MatchMode mode, RematchStart rematch = RematchStart.None)
    {
        if (Busy) return;
        if (rematch == RematchStart.None) GameLoadouts.ForgetDrafts(); // a rematch keeps what each player built
        var typed = string.IsNullOrWhiteSpace(seed) ? null : seed;
        HostSeed = host ? SeedHelper.CanonicalizeSeed(typed ?? SeedHelper.GetRandomSeed()) : null;
        FrameHook.Install();
        var cts = _connecting = new CancellationTokenSource();
        try
        {
            Log(what);
            ITransport transport = await open(cts.Token);
            if (cts.IsCancellationRequested) { transport.Close(); return; }
            var character = PortraitRow.Picked.Id.Entry; // may have changed while we waited
            var net = new NetSession(transport, host, new SessionOptions
            {
                PlayerName = name,
                Character = character,
                GameVersion = LinkGameVersion,
                ModVersion = LinkModVersion,
                Seed = HostSeed ?? "",
                Mode = mode,
                Rules = host ? HostRules.Encode() : null, // may have changed while we waited
                Rematch = rematch,
            });
            Current = new MatchFlow(new NetMatchSession(net, pools: GameLoadouts.Pool), host, autoReady, typed);
            if (transport is SteamTransport steam) Current.FriendName = SteamInvites.FriendName(steam.Peer);
            Log($"connected as {(host ? "host" : "client")}, playing {character}");
            Current.Match.Start();
        }
        catch (OperationCanceledException) { Log("connecting cancelled"); }
        catch (Exception e)
        {
            if (cts.IsCancellationRequested) { Log("connecting cancelled"); return; }
            Log("connecting failed: " + e.Message);
            MatchUi.ShowConnectFailed(e.Message);
        }
        finally { if (_connecting == cts) _connecting = null; cts.Dispose(); }
    }

    public static void CancelLobby()
    {
        var connecting = _connecting;
        _connecting = null; // free at once: the cancelled attempt finishes on a later frame
        connecting?.Cancel();
        if (Current is { _runStarted: false }) Close();
    }

    public static IEnumerable<string> LocalAddresses()
    {
        try { return Dns.GetHostAddresses(Dns.GetHostName()).Where(a => a.AddressFamily == AddressFamily.InterNetwork).Select(a => a.ToString()).ToList(); }
        catch (SocketException) { return Array.Empty<string>(); }
    }
}
