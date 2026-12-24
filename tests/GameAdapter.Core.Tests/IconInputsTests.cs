using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Xunit;

namespace Sts2Pvp.GameAdapter.Core.Tests;

/// <summary>The duel screen redraws its icons only when <see cref="DuelReadout.AddInputs"/> changes, so it must change with every answer.</summary>
public class IconInputsTests
{
    private static int Inputs(Fighter f, Fighter foe)
    {
        var hash = new HashCode();
        DuelReadout.AddInputs(ref hash, f, foe);
        return hash.ToHashCode();
    }

    private static string Answers(Fighter f, Fighter foe)
    {
        var pending = new[] { (Powers.Strength, 3), (Powers.Thorns, 2) };
        var relics = new[] { (Powers.Strength, 1) };
        return string.Join(",", DuelReadout.NeedingIcon(f, _ => null, foe)) + "|"
            + string.Join(",", DuelReadout.NotYetShown(pending, f, relics, p => f.Get(p) + 1)) + "|"
            + string.Join(",", new[] { Powers.Strength, Powers.PenNib, Powers.RedSkull }.Select(p => DuelReadout.FinalAmount(f, p)));
    }

    private static readonly string[] Names =
    {
        Powers.Strength, Powers.Thorns, Powers.PenNib, Powers.RedSkull, Powers.PaelsLegion, Powers.UndyingSigil, Powers.DieForYou,
    };

    [Fact]
    public void Inputs_change_whenever_an_icon_answer_does()
    {
        var random = new Random(1);
        var (f, foe) = (new Fighter(50), new Fighter(50));
        foreach (var name in Names) f.Set(name, 1);
        int changed = 0;
        for (int i = 0; i < 20_000; i++)
        {
            var (answers, inputs) = (Answers(f, foe), Inputs(f, foe));
            switch (random.Next(5))
            {
                case 0: f.Set(Names[random.Next(Names.Length)], random.Next(-1, 4)); break;
                case 1: f.Hp = random.Next(1, 51); break;
                case 2: f.MaxHp = random.Next(40, 90); break;
                case 3: foe.Hp = random.Next(1, 51); break;
                default: foe.Set(Powers.Doom, random.Next(0, 60)); break;
            }
            if (Answers(f, foe) == answers) continue;
            changed++;
            Assert.NotEqual(inputs, Inputs(f, foe));
        }
        Assert.True(changed > 2000, $"only {changed} steps changed an answer");
    }
}
