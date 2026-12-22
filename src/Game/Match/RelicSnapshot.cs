using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace Sts2Pvp.Game;

/// <summary>Each relic's own counters and flags, taken before a duel and put back after it, so a duel never advances them.</summary>
internal sealed class RelicSnapshot
{
    private const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private readonly RelicModel _relic;
    private readonly RelicStatus _status;
    private readonly List<(FieldInfo Field, object? Value)> _fields;
    private readonly List<(PropertyInfo Property, object? Value)> _saved;

    private RelicSnapshot(RelicModel relic)
    {
        _relic = relic;
        _status = relic.Status;
        _fields = relic.GetType().GetFields(Own).Where(f => !f.IsInitOnly).Select(f => (f, f.GetValue(relic))).ToList();
        _saved = relic.GetType().GetProperties(Own)
            .Where(p => p.CanRead && p.CanWrite && p.IsDefined(typeof(SavedPropertyAttribute)))
            .Select(p => (p, p.GetValue(relic))).ToList();
    }

    /// <summary>A Lizard Tail used in a duel stays used, so it is left out.</summary>
    public static List<RelicSnapshot> Take(IEnumerable<RelicModel> relics) =>
        relics.Where(r => r is not LizardTail).Select(r => new RelicSnapshot(r)).ToList();

    public void Restore()
    {
        foreach (var (field, value) in _fields) field.SetValue(_relic, value);
        // The setters also refresh the relic's description and counter.
        foreach (var (property, value) in _saved) property.SetValue(_relic, value);
        _relic.Status = _status;
        AccessTools.Method(typeof(RelicModel), "InvokeDisplayAmountChanged").Invoke(_relic, null);
    }

    public override string ToString() =>
        $"{_relic.Id.Entry}({string.Join(",", _saved.Select(s => s.Property.GetValue(_relic)))})";
}
