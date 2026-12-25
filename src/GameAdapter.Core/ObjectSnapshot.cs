using System.Collections;
using System.Reflection;

namespace Sts2Pvp.GameAdapter;

/// <summary>
/// An object's own fields and marked properties, taken now and put back later. Game-free, so the copying can be tested.
/// </summary>
public sealed class ObjectSnapshot
{
    private const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private readonly object _target;
    private readonly List<(FieldInfo Field, object? Value)> _fields;
    private readonly List<(PropertyInfo Property, object? Value)> _saved;

    public ObjectSnapshot(object target, Type savedMarker)
    {
        _target = target;
        _fields = target.GetType().GetFields(Own).Where(f => !f.IsInitOnly).Select(f => (f, f.GetValue(target))).ToList();
        _saved = target.GetType().GetProperties(Own)
            .Where(p => p.CanRead && p.CanWrite && p.IsDefined(savedMarker))
            .Select(p => (p, Copy(p.GetValue(target)))).ToList();
    }

    public void Restore()
    {
        foreach (var (field, value) in _fields) field.SetValue(_target, value);
        // The setters also refresh whatever the object shows of these values.
        foreach (var (property, value) in _saved) property.SetValue(_target, value);
    }

    /// <summary>
    /// A list or array is copied, or the snapshot would be the object's own list: Pael's Tooth's setter empties its
    /// list before filling it from the value given, which left it with no cards.
    /// </summary>
    private static object? Copy(object? value) => value switch
    {
        Array array => array.Clone(),
        IList list when list.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(List<>)
            => Activator.CreateInstance(type, list),
        _ => value,
    };

    /// <summary>The marked properties' values as they are now, for the log.</summary>
    public override string ToString() => string.Join(",", _saved.Select(s => s.Property.GetValue(_target)));
}
