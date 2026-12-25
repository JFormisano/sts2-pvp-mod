using MegaCrit.Sts2.Core.Nodes;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

internal sealed partial class MatchFlow
{
    private async Task ShowResultAsync(MatchResult r)
    {
        if (r.Reason is MatchEndReason.FinalDuel or MatchEndReason.Tiebreaker) await Task.Delay(1500); // let the last turn be seen
        for (var until = Godot.Time.GetTicksMsec() + 40_000; HeldDisplay.Playing && !_closed && Godot.Time.GetTicksMsec() < until;)
            await Task.Delay(50);
        if (_closed) return;
        if (_runStarted) MatchUi.ShowMatchResult(this, r, () => _ = LeaveAsync(), () => _ = RematchAsync());
        else { var friend = FriendName; Close(); MatchUi.ShowNotStarted(r.Detail, friend); }
    }

    private async Task LeaveAsync()
    {
        await NGame.Instance!.ReturnToMainMenuAfterRun(); // cleans up the run, which closes the match
        if (Current == this) Close();                     // unless the run never got that far
    }

    /// <summary>Leave the finished run and open a new lobby over the same link.</summary>
    private async Task RematchAsync()
    {
        if (Match.TakeRematchLink() is not { } link) { await LeaveAsync(); return; } // the link dropped as Rematch was pressed
        Log($"rematch: {link.Start}");
        var friend = FriendName;
        var mode = Match.Mode; // read before the old match goes
        try { await LeaveAsync(); }
        catch (Exception e)
        {
            ModEntry.Log.Error("[match] leaving for the rematch failed: " + e);
            link.Transport.Close();
            return;
        }
        if (Busy) { link.Transport.Close(); return; }
        MatchUi.ShowRematchLobby(friend, _isHost ? mode : null);
        _ = ConnectAsync(_isHost, "rematch over the same link", _ => Task.FromResult(link.Transport), _typedSeed, _autoReady,
            SteamInvites.Available ? SteamInvites.MyName : "", mode, link.Start);
        MatchUi.ShowLobbySeed(HostSeed);
    }
}
