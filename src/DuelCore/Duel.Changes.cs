using System;
using System.Collections.Generic;
using System.Linq;

namespace Sts2Pvp.DuelCore
{
    public sealed partial class Duel
    {
        /// <summary>Notes the step, and the play, behind the events added since <paramref name="from"/>.</summary>
        private static void Mark(List<DuelEvent> ev, int from, Phase stage, int by = -1, int play = -1)
        {
            for (int i = from; i < ev.Count; i++)
                if (ev[i].Stage == Phase.None) ev[i] = ev[i] with { Stage = stage, By = by, PlayIndex = play };
        }

        /// <summary>Intangible: no single hit or HP loss takes more than 1.</summary>
        private static int CapHpLoss(Fighter f, int amount) => f.Get(Powers.Intangible) > 0 && amount > 1 ? 1 : amount;

        private static void LoseHpNow(DuelState s, int p, int amount, bool ownTurn, List<DuelEvent> ev, Phase phase = Phase.None)
        {
            var f = s[p];
            int lost = CapHpLoss(f, amount);
            int through = f.Lose(lost);
            if (!ownTurn) f.Incoming += lost;
            ev.Add(new DuelEvent(EventKind.LoseHp, p, lost, null, phase));
            OnHpLost(s, p, through, ownTurn, ev);
        }

        /// <summary>Powers that answer lost HP. <paramref name="ownTurn"/>: the owner's own cards, powers or Poison, not the opponent's.</summary>
        private static void OnHpLost(DuelState s, int p, int lost, bool ownTurn, List<DuelEvent> ev)
        {
            var f = s[p];
            if (lost <= 0) return;
            if (f.Get(Powers.SelfFormingClay) > 0) f.AddPower(Powers.BlockNextTurn, 3);
            if (!ownTurn) return;
            if (f.Get(Powers.Rupture) > 0) f.AddPower(Powers.Strength, f.Get(Powers.Rupture));
            if (f.Get(Powers.Inferno) > 0) f.InfernoDue.Add(f.Get(Powers.Inferno));
            Tongue(f, p, lost, ev);
        }

        private static void Tongue(Fighter f, int p, int lost, List<DuelEvent> ev)
        {
            if (lost <= 0 || f.TongueUsed || f.Hp <= 0 || f.Get(Powers.DemonTongue) <= 0) return;
            f.TongueUsed = true;
            int healed = Math.Min(lost, f.MaxHp - f.Hp);
            f.Hp += healed;
            ev.Add(new DuelEvent(EventKind.Heal, p, healed));
        }

        private static bool IsAttack(Play play) => play.Has(PlayTraits.Attack) || play.Effects.Any(x => x is Damage { Unpowered: false });

        private static bool IsBlockPower(ApplyPower ap) => ap.Target == PowerTarget.Self &&
            ap.Power is Powers.Shadowmeld or Powers.Fasten or Powers.Parry or Powers.Unmovable or Powers.ToricToughness;

        private static bool IsDebuff(string power) =>
            power is Powers.Vulnerable or Powers.Weak or Powers.Frail or Powers.Poison or Powers.Doom or Powers.Strangle
                or Powers.Oblivion or Powers.Hang or Powers.Conqueror or Powers.Demise or Powers.SicEm or Powers.Debilitate or Powers.Shrink;

        private static bool IsDexterity(Effect e) =>
            e is ApplyPower { Power: Powers.Dexterity or Powers.TempDexterity or Powers.BeltBuckle, Target: PowerTarget.Self };

        private static IEnumerable<Effect> Flatten(IReadOnlyList<Play> plays, Phase phase)
        {
            foreach (var play in plays)
                foreach (var e in play.Effects)
                    if (e.Timing == Timing.Later && e.Phase == phase) yield return e;
        }

        private static void ApplyBlock(Fighter f, int p, GainBlock block, DuelRules rules, List<DuelEvent> ev, int times = 1)
        {
            double v = block.Amount + (block.Unpowered ? 0 : f.Dexterity);
            if (f.Frail > 0 && !block.Unpowered) v *= rules.FrailMultiplier;
            if (!block.Unpowered)
            {
                if (f.Get(Powers.NoBlock) > 0) v = 0;
                v *= 1 << Math.Min(f.Get(Powers.Shadowmeld), 8);
            }
            int gained = Math.Max(0, (int)Math.Floor(v)) * times;
            f.Block += gained;
            ev.Add(new DuelEvent(EventKind.GainBlock, p, gained, null, Phase.Block));
        }

        private static void ApplySelf(DuelState s, int p, Effect e, List<DuelEvent> ev)
        {
            var f = s[p];
            switch (e)
            {
                case ApplyPower ap when ap.Power == Powers.FlexPotion:
                    ApplyPowerTo(f, p, Powers.Strength, ap.Amount, ev, Phase.SelfPower);
                    f.AddPower(Powers.FlexPotion, ap.Amount); break;
                case ApplyPower ap when ap.Power == Powers.BeltBuckle:
                    if (f.Get(Powers.BeltBuckle) > 0) break;
                    f.Set(Powers.BeltBuckle, 1);
                    ApplySelf(s, p, ap with { Power = Powers.TempDexterity }, ev); break;
                case ApplyPower ap when ap.Power == Powers.TempDexterity:
                    ApplyPowerTo(f, p, Powers.Dexterity, ap.Amount, ev, Phase.SelfPower);
                    f.AddPower(Powers.TempDexterity, ap.Amount); break;
                case ApplyPower ap: ApplyPowerTo(f, p, ap.Power, ap.Amount, ev, Phase.SelfPower); break;
                case LoseHp l: LoseHpNow(s, p, Math.Max(0, l.Amount), ownTurn: true, ev, Phase.SelfPower); break;
                case Heal { Formula: { Source: FormulaSource.OwnMaxHp } share }: // a percentage heal that was never fixed
                    ApplySelf(s, p, new Heal(share.Base + share.Per * (f.MaxHp / share.Step)), ev); break;
                case Heal h:
                    int healed = Math.Max(0, Math.Min(h.Amount, f.MaxHp - f.Hp));
                    f.Hp += healed;
                    ev.Add(new DuelEvent(EventKind.Heal, p, healed, null, Phase.SelfPower)); break;
                case HealOsty ho when f.OstyAlive:
                    int mended = Math.Max(0, Math.Min(ho.Amount, f.OstyMaxHp - f.OstyHp!.Value));
                    f.OstyHp += mended;
                    ev.Add(new DuelEvent(EventKind.Heal, p, mended, "Osty", Phase.SelfPower)); break;
                case KillOsty when f.OstyAlive:
                    f.OstyHp = 0;
                    ev.Add(new DuelEvent(EventKind.Felled, p, 0, "Osty", Phase.SelfPower)); break;
                case SummonOsty so:
                    f.OstyMaxHp = f.OstyAlive ? f.OstyMaxHp + so.Hp : so.Hp;
                    f.OstyHp = f.OstyAlive ? f.OstyHp!.Value + so.Hp : so.Hp;
                    f.Set(Powers.DieForYou, 1);
                    ev.Add(new DuelEvent(EventKind.OstySummoned, p, so.Hp, null, Phase.SelfPower)); break;
            }
        }

        private static void ApplyPowerTo(Fighter f, int p, string power, int amount, List<DuelEvent> ev, Phase phase)
        {
            f.AddPower(power, amount);
            ev.Add(new DuelEvent(EventKind.PowerChanged, p, amount, power, phase));
        }

        /// <summary>Remembers Strength taken for a turn, so it comes back, and not before that turn is over.</summary>
        private static void NoteSap(Fighter f, int amount)
        {
            f.AddPower(Powers.StrengthSap, amount);
            f.Fresh[Powers.StrengthSap] = (f.Fresh.TryGetValue(Powers.StrengthSap, out var had) ? had : 0) + amount;
        }
    }
}
