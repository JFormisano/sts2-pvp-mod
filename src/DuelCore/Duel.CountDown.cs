using System;
using System.Collections.Generic;
using System.Linq;

namespace Sts2Pvp.DuelCore
{
    public sealed partial class Duel
    {
        private static void CountDownDebuffs(Fighter f, int p, List<DuelEvent> ev)
        {
            foreach (var name in new[] { Powers.Weak, Powers.Vulnerable, Powers.Frail, Powers.Conqueror, Powers.Shrink, Powers.Debilitate })
            {
                int stacks = f.Get(name);
                if (stacks <= 0) continue;
                f.Fresh.TryGetValue(name, out int fresh);
                if (stacks - fresh > 0)
                {
                    f.Set(name, stacks - 1);
                    ev.Add(new DuelEvent(EventKind.PowerChanged, p, -1, name));
                    if (stacks - 1 == 0) ev.Add(new DuelEvent(EventKind.PowerExpired, p, 0, name));
                }
            }
        }

        private static void CountDown(Fighter f, int p, List<DuelEvent> ev, bool roundOver)
        {
            if (roundOver) CountDownDebuffs(f, p, ev);
            int regen = f.Get(Powers.Regen);
            if (regen > 0 && !f.IsDead)
            {
                int healed = Math.Max(0, Math.Min(regen, f.MaxHp - f.Hp));
                f.Hp += healed;
                ev.Add(new DuelEvent(EventKind.Heal, p, healed));
                f.Set(Powers.Regen, regen - 1);
            }
            f.Set(Powers.FlameBarrier, 0);
            f.Set(Powers.Shadowmeld, 0);
            f.Set(Powers.Strangle, 0);
            f.Set(Powers.Oblivion, 0);
            f.Set(Powers.SicEm, 0);
            f.Set(Powers.Monologue, 0);
            foreach (var timed in new[] { Powers.Colossus, Powers.NoBlock, Powers.Reflect })
                if (f.Get(timed) > 0) f.AddPower(timed, -1);
            int dex = f.Get(Powers.TempDexterity);
            if (dex > 0) { f.AddPower(Powers.Dexterity, -dex); f.Set(Powers.TempDexterity, 0); }
            f.Set(Powers.BeltBuckle, 0);
            f.Fresh.TryGetValue(Powers.StrengthSap, out int newSap);
            int oldSap = f.Get(Powers.StrengthSap) - newSap;
            if (oldSap > 0) { f.AddPower(Powers.Strength, oldSap); f.Set(Powers.StrengthSap, newSap); }
            int flex = f.Get(Powers.FlexPotion);
            if (flex > 0) { f.AddPower(Powers.Strength, -flex); f.Set(Powers.FlexPotion, 0); }
            if (f.Get(Powers.Intangible) > 0) f.Set(Powers.Intangible, f.Get(Powers.Intangible) - 1);
            if (roundOver) f.Fresh.Clear();
            else foreach (var other in f.Fresh.Keys.Where(k => !Powers.IsDurationDebuff(k)).ToList()) f.Fresh.Remove(other);
        }
    }
}
