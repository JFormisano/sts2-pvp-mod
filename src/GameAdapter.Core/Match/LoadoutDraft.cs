namespace Sts2Pvp.GameAdapter;

/// <summary>
/// The loadout a player is building for one character. It starts as the starter deck with no relics or potions added. The host's limits stop it from growing
/// past them, but a limit the host lowers afterwards takes nothing away: <see cref="Problems"/> says what to change.
/// </summary>
public sealed class LoadoutDraft
{
    private readonly List<LoadoutCard> _cards = new();
    private readonly List<string> _relics = new();
    private readonly List<string> _potions = new();
    // The lobby asks every frame whether the build fits, so the answer is kept until the build or the rules change.
    private (CustomDuelRules Rules, Func<string, string>? Name, IReadOnlyList<string> Problems)? _checked;

    public LoadoutDraft(LoadoutPool pool)
    {
        Pool = pool;
        Reset();
    }

    public LoadoutPool Pool { get; }
    public IReadOnlyList<LoadoutCard> Cards => _cards;
    /// <summary>The relics on top of the starting one, in the order they were picked.</summary>
    public IReadOnlyList<string> Relics => _relics;
    /// <summary>In the order they were added; the same potion may be there more than once.</summary>
    public IReadOnlyList<string> Potions => _potions;
    public int Upgrades => _cards.Count(c => c.Upgraded);
    public int Copies(string id) => _cards.Count(c => c.Id == id);
    public int Copies(LoadoutCard card) => _cards.Count(c => c == card);

    public bool IsStarter => _cards.All(c => !c.Upgraded)
        && _cards.Select(c => c.Id).OrderBy(id => id, StringComparer.Ordinal)
            .SequenceEqual(Pool.StarterDeck.OrderBy(id => id, StringComparer.Ordinal));

    /// <summary>What goes into the duel; null is the untouched starter deck with nothing added.</summary>
    public CustomLoadout? Loadout => IsStarter && _relics.Count == 0 && _potions.Count == 0
        ? null : new CustomLoadout(_cards.ToList(), _relics.ToList(), _potions.ToList());

    public IReadOnlyList<string> Problems(CustomDuelRules rules, Func<string, string>? name = null)
    {
        if (_checked is not { } last || last.Rules != rules || last.Name != name)
            _checked = last = (rules, name, LoadoutCheck.Problems(Loadout, Pool, rules, name));
        return last.Problems;
    }

    private void Changed() => _checked = null;

    public IReadOnlyList<string> CardProblems(CustomDuelRules rules, Func<string, string>? name = null) =>
        LoadoutCheck.CardProblems(_cards, Pool, rules, name);

    public IReadOnlyList<string> RelicProblems(CustomDuelRules rules, Func<string, string>? name = null) =>
        LoadoutCheck.RelicProblems(_relics, Pool, rules, name);

    public IReadOnlyList<string> PotionProblems(CustomDuelRules rules, Func<string, string>? name = null) =>
        LoadoutCheck.PotionProblems(_potions, Pool, rules, name);

    /// <summary>Drops the relic if it is picked, else picks it. False if it can't be picked.</summary>
    public bool ToggleRelic(string id, CustomDuelRules rules)
    {
        if (_relics.Remove(id)) { Changed(); return true; }
        if (!Pool.Relics.Contains(id) || Pool.StartingRelics.Contains(id) || _relics.Count >= rules.MaxRelics) return false;
        _relics.Add(id);
        Changed();
        return true;
    }

    public void ClearRelics()
    {
        _relics.Clear();
        Changed();
    }

    public bool AddPotion(string id, CustomDuelRules rules)
    {
        if (!Pool.Potions.Contains(id) || _potions.Count >= rules.MaxPotions) return false;
        _potions.Add(id);
        Changed();
        return true;
    }

    public void RemovePotionAt(int index)
    {
        _potions.RemoveAt(index);
        Changed();
    }

    public void ClearPotions()
    {
        _potions.Clear();
        Changed();
    }

    /// <summary>Puts the starter deck back. Relics and potions are left as they are.</summary>
    public void Reset()
    {
        _cards.Clear();
        _cards.AddRange(Pool.StarterDeck.Select(id => new LoadoutCard(id)));
        Changed();
    }

    /// <summary>One more copy, not upgraded. False if the card or the deck is at its limit.</summary>
    public bool Add(string id, CustomDuelRules rules)
    {
        if (!Pool.Cards.ContainsKey(id) || _cards.Count >= rules.MaxDeck || Copies(id) >= Pool.CopyLimit(id, rules)) return false;
        _cards.Add(new LoadoutCard(id));
        Changed();
        return true;
    }

    public bool Remove(LoadoutCard card)
    {
        if (!_cards.Remove(card)) return false;
        Changed();
        return true;
    }

    public bool CanUpgrade(string id, CustomDuelRules rules) =>
        Upgrades < rules.MaxUpgrades && Pool.Cards.GetValueOrDefault(id) && _cards.Contains(new LoadoutCard(id));

    public bool Upgrade(string id, CustomDuelRules rules) => CanUpgrade(id, rules) && Swap(new LoadoutCard(id), true);

    public bool UndoUpgrade(string id) => Swap(new LoadoutCard(id, true), false);

    private bool Swap(LoadoutCard card, bool upgraded)
    {
        int at = _cards.IndexOf(card);
        if (at < 0) return false;
        _cards[at] = card with { Upgraded = upgraded };
        Changed();
        return true;
    }
}
