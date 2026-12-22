using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>Makes the two game creatures show a DuelCore <see cref="Fighter"/> (HP, block and the powers DuelCore models). DuelCore is the truth; the game just displays it.</summary>
internal static class StateSync
{
    /// <summary>
    /// Set inside a sync, and only there (it follows the sync's own async calls): what the sync and the hooks it wakes do is display,
    /// never part of a card being played at the same moment.
    /// </summary>
    internal static readonly AsyncLocal<bool> Syncing = new();

    /// <summary>How far <see cref="ShowAtStart"/> moved your HP without telling the game's hooks.</summary>
    private static int _unannouncedHp;

    /// <summary>
    /// While the duel is being set up: both fighters' HP and the opponent's Osty, shown through the Battle Start banner.
    /// Sets the numbers directly, so no hook runs before combat has begun; the first sync tells them (Meat on the Bone).
    /// </summary>
    public static void ShowAtStart(DuelState state)
    {
        var (self, opp) = (state[DuelBridge.Me], state[1 - DuelBridge.Me]);
        var me = DuelBridge.Local!;
        int before = me.CurrentHp;
        me.SetMaxHpInternal(self.MaxHp);
        me.SetCurrentHpInternal(self.Hp);
        _unannouncedHp = me.CurrentHp - before;
        TakeBackRedSkull(me, before);
        var c = DuelBridge.Opponent!;
        c.SetMaxHpInternal(opp.MaxHp);
        c.SetCurrentHpInternal(opp.Hp);
        OpponentLook.ShowOsty(opp);
        DuelBridge.Log($"at start: you {me.CurrentHp}/{me.MaxHp} (was {before}), opponent {c.CurrentHp}/{c.MaxHp} HP, Osty {(opp.OstyAlive ? opp.OstyHp.ToString() : "none")}");
    }

    /// <summary>Removes it directly: the relic's own removal is blocked in a duel, and the turn 1 sync comes after the banner.</summary>
    private static void TakeBackRedSkull(Creature me, int runHp)
    {
        var skull = me.Player!.Relics.FirstOrDefault(r => r.Id.Entry == "RED_SKULL");
        int given = DuelReadout.RedSkullRunStrength(skull != null, runHp, me.MaxHp);
        if (given == 0) return;
        skull!.Status = RelicStatus.Normal;
        if (me.Powers.OfType<StrengthPower>().FirstOrDefault() is not { } strength) return;
        if (strength.Amount == given) strength.RemoveInternal(); else strength.SetAmount(strength.Amount - given, silent: true);
    }

    public static Task ApplyTruthAsync(DuelState state)
    {
        var (self, opp) = (state[DuelBridge.Me], state[1 - DuelBridge.Me]);
        // Before a tiebreaker both can be at 0 HP while the fight goes on.
        return DuelBridge.Session is NetDuelSession { TiebreakerPending: true } ? ApplyAsync(NotDead(self), NotDead(opp)) : ApplyAsync(self, opp);
    }

    /// <summary>During planning: show the result of your own queued plays (the preview opponent) on both creatures.</summary>
    public static Task ApplyPreviewAsync()
    {
        var p = DuelBridge.Session?.Preview;
        if (p == null) return Task.CompletedTask;
        // A preview can be lethal; showing 0 HP would kill the creature for real before the turn resolves.
        var opponent = NotDead(p.Opponent);
        // Their block this turn is unknown, so a preview can't say Osty dies: he stays a target until the turn resolves.
        if (DuelBridge.Session!.State[1 - DuelBridge.Me].OstyAlive && !opponent.OstyAlive) opponent.OstyHp = 1;
        return ApplyAsync(NotDead(p.Self), opponent);
    }

    private static Fighter NotDead(Fighter f)
    {
        var c = f.Clone();
        if (c.Hp < 1) c.Hp = 1;
        return c;
    }

    private static async Task ApplyAsync(Fighter self, Fighter opp)
    {
        Syncing.Value = true; // set in an async method, so the caller never sees it
        try
        {
            await Show(DuelBridge.Local!, self);
            await Show(DuelBridge.Opponent!, opp);
            OpponentLook.ShowOsty(opp);
        }
        catch (Exception e) { ModEntry.Log.Error("[duel] state sync failed: " + e); }
    }

    private static async Task Show(Creature c, Fighter f)
    {
        if (c.MaxHp != f.MaxHp) await CreatureCmd.SetMaxHp(c, f.MaxHp);
        if (f.Hp <= 0 && MatchFlow.InDuel) c.SetCurrentHpInternal(0); // shown, not killed: the run goes on after a match duel
        else if (c.CurrentHp != f.Hp) await CreatureCmd.SetCurrentHp(c, Math.Max(f.Hp, 0));
        if (c == DuelBridge.Local && _unannouncedHp != 0 && CombatManager.Instance.IsInProgress)
        {
            int delta = _unannouncedHp;
            _unannouncedHp = 0;
            await Hook.AfterCurrentHpChanged(c.Player!.RunState, c.CombatState, c, delta);
        }
        if (f.OstyAlive && c.Player is { IsOstyAlive: true, Osty: { } osty })
        {
            if (osty.MaxHp != f.OstyMaxHp) osty.SetMaxHpInternal(f.OstyMaxHp);
            if (osty.CurrentHp != f.OstyHp) osty.SetCurrentHpInternal(f.OstyHp!.Value);
        }
        int dBlock = f.Block - c.Block;
        if (dBlock > 0) c.GainBlockInternal(dBlock); else if (dBlock < 0) c.LoseBlockInternal(-dBlock);
        await Power<StrengthPower>(c, f, Powers.Strength);
        await Power<DexterityPower>(c, f, Powers.Dexterity);
        await Power<VulnerablePower>(c, f, Powers.Vulnerable);
        await Power<WeakPower>(c, f, Powers.Weak);
        await Power<FrailPower>(c, f, Powers.Frail);
        await Power<PoisonPower>(c, f, Powers.Poison);
        await Power<DoomPower>(c, f, Powers.Doom);
        await Power<BarricadePower>(c, f, Powers.Barricade);
    }

    private static async Task Power<T>(Creature c, Fighter f, string name) where T : PowerModel
    {
        int have = c.GetPowerAmount<T>();
        int want = f.Get(name);
        if (have != want)
            await PowerCmd.Apply<T>(new ThrowingPlayerChoiceContext(), c, want - have, c, null, silent: true);
    }
}
