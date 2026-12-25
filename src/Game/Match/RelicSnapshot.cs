using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Saves.Runs;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>Each relic's own counters and flags, taken before a duel and put back after it, so a duel never advances them.</summary>
internal sealed class RelicSnapshot
{
    private readonly RelicModel _relic;
    private readonly RelicStatus _status;
    private readonly ObjectSnapshot _values;

    private RelicSnapshot(RelicModel relic)
    {
        _relic = relic;
        _status = relic.Status;
        _values = new ObjectSnapshot(relic, typeof(SavedPropertyAttribute));
    }

    /// <summary>A Lizard Tail used in a duel stays used, so it is left out.</summary>
    public static List<RelicSnapshot> Take(IEnumerable<RelicModel> relics) =>
        relics.Where(r => r is not LizardTail).Select(r => new RelicSnapshot(r)).ToList();

    public void Restore()
    {
        _values.Restore();
        _relic.Status = _status;
        AccessTools.Method(typeof(RelicModel), "InvokeDisplayAmountChanged").Invoke(_relic, null);
    }

    // The counter the relic shows is logged too: it is how many cards Pael's Tooth holds.
    public override string ToString() =>
        $"{_relic.Id.Entry}({_values}{(_relic.ShowCounter ? $" shows {_relic.DisplayAmount}" : "")})";
}
