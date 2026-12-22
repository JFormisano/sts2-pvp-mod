using System;
using System.Collections.Generic;
using System.Linq;

namespace Sts2Pvp.DuelCore
{
    /// <summary>What a calculated amount reads off the duel.</summary>
    public enum FormulaSource { TargetDoom, TargetVulnerable, TargetDebuffs, TargetPoison, OwnCurrentBlock, OstyHp, OstyMaxHp, OwnMaxHp }

    /// <summary>Base + Per for every <see cref="Step"/> of whatever <see cref="Source"/> counts.</summary>
    public sealed record Formula(FormulaSource Source, int Base, int Per, int Step = 1);

    public static class Formulas
    {
        /// <summary>
        /// Fixes a play's calculated amounts from the planning player's preview at this point in their queue: the start of the turn
        /// plus their own earlier plays. Nothing the opponent does in the hidden turn changes them.
        /// </summary>
        public static Play Fix(Play play, Fighter self, Fighter target)
        {
            if (play.Effects.All(e => e.Formula == null)) return play;
            return play with { Effects = play.Effects.Select(e => Fix(e, self, target)).ToList() };
        }

        private static Effect Fix(Effect e, Fighter self, Fighter target)
        {
            if (e.Formula is not { } f) return e;
            int counted = f.Source switch
            {
                FormulaSource.TargetDoom => target.Doom,
                FormulaSource.TargetVulnerable => target.Vulnerable,
                FormulaSource.TargetPoison => target.Poison,
                FormulaSource.TargetDebuffs => Debuffs.Count(p => target.Get(p) > 0) + (target.Strength < 0 ? 1 : 0),
                FormulaSource.OwnCurrentBlock => self.Block,
                FormulaSource.OwnMaxHp => self.MaxHp,
                FormulaSource.OstyHp => self.OstyAlive ? self.OstyHp!.Value : 0,
                FormulaSource.OstyMaxHp => self.OstyAlive ? self.OstyMaxHp : 0,
                _ => 0,
            };
            int n = f.Base + f.Per * (counted / Math.Max(1, f.Step));
            return e switch
            {
                Damage d => d with { Base = n, Formula = null },
                GainBlock b => b with { Amount = n, Formula = null },
                ApplyPower p => p with { Amount = n, Formula = null },
                Heal h => h with { Amount = n, Formula = null },
                _ => e,
            };
        }

        private static readonly IReadOnlyList<string> Debuffs = new[]
        {
            Powers.Vulnerable, Powers.Weak, Powers.Frail, Powers.Poison, Powers.Doom, Powers.Strangle, Powers.Oblivion,
            Powers.Hang, Powers.Conqueror, Powers.Demise, Powers.SicEm, Powers.Debilitate, Powers.Shrink,
        };
    }
}
