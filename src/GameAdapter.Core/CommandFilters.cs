namespace Sts2Pvp.GameAdapter;

/// <summary>Game classes (by type name) whose hooks can change the board outside any card or potion play.</summary>
public static class OutsidePlayTriggers
{
    public static readonly string[] Relics = { "TheAbacus", "CharonsAshes", "ForgottenSoul", "GalacticDust", "MiniRegent", "Regalite", "Tingsha", "ToughBandages" };
    public static readonly string[] Powers = { "FeelNoPainPower", "SmokestackPower", "SpeedsterPower", "CorrosiveWavePower", "ArsenalPower", "PillarOfCreationPower", "BlackHolePower", "ChildOfTheStarsPower" };
}

/// <summary>Removes recorded commands that the duel already handles another way.</summary>
public static class CommandFilters
{
    /// <summary>
    /// Gaining a potion inside a card makes Belt Buckle take its Dexterity back. The duel only ever gives it for one turn at a time,
    /// so that loss must not be recorded, or it would stay.
    /// </summary>
    public static IReadOnlyList<GameCommand> WithoutBeltBuckleLoss(IReadOnlyList<GameCommand> commands, bool holdsBuckle)
    {
        if (!holdsBuckle) return commands;
        var list = commands.ToList();
        int i = list.FindIndex(c => c.Kind == CommandKind.ApplyPower && c.Target == CommandTarget.Self && c.Amount == -2
            && c.PowerId != null && c.PowerId.Replace("_", "").StartsWith("Dexterity", StringComparison.OrdinalIgnoreCase));
        if (i >= 0) list.RemoveAt(i);
        return list;
    }

    /// <summary>
    /// Using your last potion makes Belt Buckle give its Dexterity inside that potion's use. The duel adds Belt Buckle itself
    /// (<see cref="Coverage.RelicTriggers"/>), so the recorded copy is dropped.
    /// </summary>
    public static IReadOnlyList<GameCommand> WithoutBeltBuckle(string potionId, IReadOnlyList<GameCommand> commands, bool holdsBuckle, int potionsLeft)
    {
        if (!holdsBuckle || potionsLeft > 0) return commands;
        bool IsBuckle(GameCommand c) => c.Kind == CommandKind.ApplyPower && c.Target == CommandTarget.Self && c.Amount == 2
            && c.PowerId != null && c.PowerId.Replace("_", "").StartsWith("Dexterity", StringComparison.OrdinalIgnoreCase);
        var matches = commands.Where(IsBuckle).ToList();
        // A Dexterity Potion's own gain looks the same, so keep that one.
        int keep = potionId.Equals("DEXTERITY_POTION", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        if (matches.Count <= keep) return commands;
        var list = commands.ToList();
        list.RemoveAt(list.FindLastIndex(IsBuckle));
        return list;
    }
}
