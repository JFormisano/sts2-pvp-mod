using System;
using System.Collections.Generic;
using System.Linq;

namespace Sts2Pvp.DuelCore
{
    public sealed partial class Duel
    {
        private sealed partial class Resolution
        {
            private void EndOfTurnStep(bool[] deadAfterChains)
            {
                // Step 5: end of turn. Doom first, then sudden-death HP loss, then debuffs count down, then final death check.
                for (int p = 0; p < 2; p++)
                {
                    var f = s[p];
                    if (s.Takes(p) && f.DoomLethal) { ev.Add(new DuelEvent(EventKind.DoomKill, p, f.Doom)); f.Kill(); }
                }
                int sd = s.IsExtraTurn ? 0 : rules.SuddenDeathHpLoss(s.ClockTurn);
                if (sd > 0)
                    for (int p = 0; p < 2; p++)
                    {
                        int loss = CapHpLoss(s[p], sd); // Intangible caps every HP loss, sudden death included
                        s[p].Hp = Math.Max(0, s[p].Hp - loss);
                        ev.Add(new DuelEvent(EventKind.SuddenDeathHpLoss, p, loss));
                    }
                for (int p = 0; p < 2; p++)
                {
                    if (!s.Takes(p)) continue;
                    var f = s[p];
                    if (f.Get(Powers.Demise) > 0) LoseHpNow(s, p, f.Get(Powers.Demise), true, ev);
                }
                // Both sides' Demise comes before any hit, so a revive or heal between them can't depend on the seat.
                AnswerLosses(s, ev);
                for (int p = 0; p < 2; p++)
                {
                    if (!s.Takes(p)) continue;
                    var f = s[p];
                    if (f.Get(Powers.TheBomb) == 1) PowerHit(s, 1 - p, 40, ev);
                    if (f.Get(Powers.TheBomb) > 0) f.AddPower(Powers.TheBomb, -1);
                }
                SettleOsty(s, ev);
                OweExtraTurns();
                CountDownAll();
                var final = Verdict(s);
                // Step 4 already reported anyone dead by then; report only new deaths from step 5.
                for (int p = 0; p < 2; p++)
                    if (s[p].IsDead && !deadAfterChains[p]) ev.Add(new DuelEvent(EventKind.Death, p));
                if (stopOnDeath) s.Outcome = final;
            }

            private void OweExtraTurns()
            {
                // Extra turns (Ambergris, Pael's Eye): what was drunk this turn is owed now, and one owed turn is played next, as in the base game.
                for (int p = 0; p < 2; p++)
                {
                    var f = s[p];
                    // Pael's Eye adds nothing to an extra turn already coming: in the base game the one turn uses both up.
                    if (f.Get(Powers.PaelsEye) > 0 && f.Get(Powers.ExtraTurnLater) + f.Get(Powers.ExtraTurnDue) == 0) f.Set(Powers.ExtraTurnLater, 1);
                    f.Set(Powers.PaelsEye, 0);
                    f.AddPower(Powers.ExtraTurnDue, f.Get(Powers.ExtraTurnLater));
                    f.Set(Powers.ExtraTurnLater, 0);
                    if (f.Get(Powers.ExtraTurnDue) > 0 && !f.IsDead) { s.OweExtraTurn(p); f.AddPower(Powers.ExtraTurnDue, -1); }
                }
            }

            private void CountDownAll()
            {
                // Weak, Vulnerable and Frail tick once a round, so not between a turn and the extra turn that follows it.
                bool roundOver = !s.ExtraNext(0) && !s.ExtraNext(1);
                for (int p = 0; p < 2; p++)
                    if (s.Takes(p)) CountDown(s[p], p, ev, roundOver);
                    else
                    {
                        // Their turn didn't happen: only what ends with the other side's turn goes.
                        foreach (var gone in new[] { Powers.Strangle, Powers.Oblivion, Powers.SicEm }) s[p].Set(gone, 0);
                        if (roundOver) { CountDownDebuffs(s[p], p, ev); s[p].Fresh.Clear(); }
                    }
            }
        }
    }
}
