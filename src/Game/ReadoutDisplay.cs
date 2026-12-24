using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// The duel's read-outs: icons for the duel powers the game itself does not show, at the end of each fighter's own power row, the faded icons and the
/// damage total of your plays this turn (<see cref="TurnForecast"/>), and a list of what the opponent played last turn. The icons are pictures only. Giving the creature the real power would let the
/// game act on it a second time (ParryPower adds Sovereign Blade's block again, DemonFormPower gives Strength again).
/// </summary>
internal static partial class ReadoutDisplay
{
    private static readonly PowerRow Mine = new(), Theirs = new();
    private static PlayedTablet? _played;
    private static IReadOnlyList<Play>? _shownPlays;
    private static TurnResult? _watched;
    private static readonly DamageTotal Total = new();
    private static TurnForecast? _forecast;
    /// <summary>The preview, its number of plays and the end-of-turn plays the forecast was worked out from.</summary>
    private static (OpponentPreview? Preview, int Plays, IReadOnlyList<Play> TurnEnd) _forecastFor;
    private static ((OpponentPreview?, int, IReadOnlyList<Play>), int, int, Creature?)? _drawnFor;

    /// <summary>The game's own icon for this power shows an old number, so ours takes its place.</summary>
    internal static bool Replaced(PowerModel power) => Mine.Replaces(power) || Theirs.Replaces(power);

    /// <summary>What is spelled out beside the fighters right now, or null.</summary>
    internal static TurnForecast? Forecast => _forecast;

    internal static PlayedTablet? Tablet => _played?.Alive == true ? _played : null;

    public static void Reset()
    {
        FrameTiming.Flush();
        Mine.Reset(); Theirs.Reset(); Total.Reset(); _played?.Remove(); _played = null; _shownPlays = null; _watched = null; _forecast = null; _forecastFor = default; _drawnFor = default;
    }

    /// <summary>The playback of this result is over or was skipped: the played list may show its turn.</summary>
    public static void Watched(TurnResult? result) => _watched = result;

    public static void Update(IAdapterSession s)
    {
        long started = FrameTiming.Start();
        try
        {
            UpdateForecast(s);
            // The same board the health bars show: held at the start of the turn until it resolves.
            var self = HeldDisplay.Me ?? s.State[DuelBridge.Me];
            var opp = HeldDisplay.Opponent ?? s.State[1 - DuelBridge.Me];
            bool over = s.Phase == AdapterPhase.Over && !HeldDisplay.Playing;
            Mine.Update(DuelBridge.Local!, self, opp, over, _forecast?.Mine, _forecast?.FromTurnStart);
            Theirs.Update(DuelBridge.Opponent!, opp, self, over, _forecast?.Theirs);
            Total.Show(_forecast?.Damage ?? 0);
            // Not before the playback has shown them.
            // A net duel's result arrives some frames before its playback starts.
            if (!HeldDisplay.Playing && ReferenceEquals(s.LastResult, _watched)) ShowPlayed(s.LastPlayedAgainst(DuelBridge.Me));
        }
        catch (Exception e) { ModEntry.Log.Error("[duel] readout: " + e.Message); }
        finally { FrameTiming.Stop(started); }
    }

    /// <summary>Works the forecast out again after a play; it stays up while we wait for the opponent.</summary>
    private static void UpdateForecast(IAdapterSession s)
    {
        if (HeldDisplay.Opponent == null || HeldDisplay.Playing) { _forecast = null; _forecastFor = default; }
        else if (s.Phase == AdapterPhase.Planning && s.ActivePlayer == DuelBridge.Me && s.Preview is { } preview)
        {
            var turnEnd = DuelBridge.TurnEndForecast();
            if (preview != _forecastFor.Preview || preview.Plays.Count != _forecastFor.Plays || !SameEffects(turnEnd, _forecastFor.TurnEnd)
                || HeldDisplay.MyBlock == null)
            {
                _forecastFor = (preview, preview.Plays.Count, turnEnd);
                _forecast = TurnForecast.For(s, DuelBridge.Me, turnEnd);
                HeldDisplay.MyBlock = _forecast?.Block;
                if (_forecast != null) DuelBridge.Log($"preview: damage {_forecast.Damage}, block {_forecast.Block}");
            }
        }
        var drawn = (_forecastFor, DuelBridge.Local!.Powers.Count, DuelBridge.Opponent!.Powers.Count, OpponentLook.Osty);
        if (drawn == _drawnFor) return;
        _drawnFor = drawn;
        HeldDisplay.Redraw();
    }

    private static bool SameEffects(IReadOnlyList<Play> now, IReadOnlyList<Play> before)
    {
        if (now.Count != before.Count) return false;
        for (int i = 0; i < now.Count; i++)
            if (!now[i].Effects.SequenceEqual(before[i].Effects)) return false;
        return true;
    }

    private static void ShowPlayed(IReadOnlyList<Play>? plays)
    {
        if (plays == null) return;
        bool alive = _played?.Alive == true;
        if (alive && ReferenceEquals(plays, _shownPlays)) return;
        if (NCombatRoom.Instance is not { } room || NRun.Instance?.GlobalUi is not { } ui) return;
        if (!alive)
        {
            _played?.Remove();
            _played = new PlayedTablet(ui, room);
        }
        _played!.Show(PlayedList.Lines(plays));
        _shownPlays = plays;
        DuelBridge.Log("opponent played: " + (plays.Count == 0 ? "nothing" : string.Join(", ", plays.Select(PlayName))));
    }

    private static string PlayName(Play p) => PlayedTablet.PlayName(p) + (p.Has(PlayTraits.Potion) ? " (potion)" : "");
}
