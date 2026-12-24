using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>The Cards tab's list on the right: the deck, with a row's upgrade and remove buttons.</summary>
internal sealed partial class CardPage
{
    protected override (int, int, bool) Count
    {
        get
        {
            int count = _draft.Cards.Count;
            return (count, Builder.Rules.MaxDeck, count < Builder.Rules.MinDeck || count > Builder.Rules.MaxDeck);
        }
    }

    protected override IReadOnlyList<string> Problems() => _draft.CardProblems(Builder.Rules, GameLoadouts.CardName);

    public override void Refresh()
    {
        base.Refresh();
        var rules = Builder.Rules;
        _atLeast.Text = $"at least {rules.MinDeck}";
        _mark.Visible = rules.MinDeck < rules.MaxDeck;
        _mark.OffsetLeft = PanelLeft + 36 + 328f * rules.MinDeck / rules.MaxDeck - 960;
        _mark.OffsetRight = _mark.OffsetLeft + 4;
        _upgradeCount.Text = OfLimit(_draft.Upgrades, rules.MaxUpgrades);
        _upgradeCount.AddThemeColorOverride("font_color", _draft.Upgrades > rules.MaxUpgrades ? GameUi.Rival : new Color("8CF04A"));
    }

    /// <summary>"3 / 5", or just "3" where the host set no limit.</summary>
    private static string OfLimit(int have, int limit) => limit == CustomDuelRules.Unlimited ? have.ToString() : $"{have} / {limit}";

    private IEnumerable<LoadoutCard> Listed
    {
        get
        {
            var order = _cells.Select((c, i) => (c.Model.Id.Entry, i)).ToDictionary(x => x.Entry, x => x.i);
            // The starter deck reads Strike, Defend, then the character's own; added cards follow as the grid lists them.
            int Rank(string id) =>
                !_draft.Pool.StarterDeck.Contains(id) ? 3
                : GameLoadouts.Card(id)?.Tags is not { } tags ? 2
                : tags.Contains(CardTag.Strike) ? 0 : tags.Contains(CardTag.Defend) ? 1 : 2;
            return _draft.Cards.Distinct()
                .OrderBy(c => Rank(c.Id)).ThenBy(c => order.GetValueOrDefault(c.Id, int.MaxValue)).ThenBy(c => c.Upgraded);
        }
    }

    public override string RowNames => string.Join(", ", Listed.Select(c => GameLoadouts.CardName(c.Id) + (c.Upgraded ? "+" : "")));

    protected override void FillRows(VBoxContainer list)
    {
        int index = 0;
        foreach (var card in Listed) AddCardRow(list, card, index++);
    }

    private void AddCardRow(VBoxContainer list, LoadoutCard card, int index)
    {
        var row = new Control { CustomMinimumSize = new Vector2(354, 46), MouseFilter = Control.MouseFilterEnum.Pass };
        list.AddChild(row);
        if (index % 2 == 0) GameUi.Place(row, GameUi.RoundBox(new Color(new Color("0C161D"), 0.32f), 6), 0, 0, 350, 46);
        var model = GameLoadouts.Card(card.Id);
        if (model != null)
        {
            GameUi.Place(row, new TextureRect
            {
                Texture = model.EnergyIcon, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore,
            }, 4, 5, 36, 36);
            var cost = model.EnergyCost.CostsX ? "X" : Math.Max(0, model.EnergyCost.Canonical).ToString();
            GameUi.Place(row, GameUi.Text(cost, GameUi.SmallSize, bold: true), 4, 8, 36, 30);
        }
        var name = GameUi.Text(GameLoadouts.CardName(card.Id) + (card.Upgraded ? "+" : ""), GameUi.SmallSize, bold: true,
            color: card.Upgraded ? new Color("8CF04A") : GameUi.Cream, centered: false);
        name.ClipText = true;
        GameUi.Place(row, name, 49, 8, 168, 30);
        int copies = _draft.Copies(card);
        if (copies > 1) GameUi.Place(row, GameUi.Text("x" + copies, GameUi.SmallSize, bold: true, color: GameUi.Gold), 218, 8, 46, 30);

        var upgrade = SmallButton(new Color("3E7F2B"), () => Change(() =>
        {
            if (card.Upgraded) _draft.UndoUpgrade(card.Id);
            else _draft.Upgrade(card.Id, Builder.Rules);
        }));
        upgrade.Disabled = !card.Upgraded && !_draft.CanUpgrade(card.Id, Builder.Rules);
        if (card.Upgraded) DrawUndo(upgrade);
        else DrawUp(upgrade);
        if (upgrade.Disabled) upgrade.Modulate = new Color(1, 1, 1, 0.35f);
        GameUi.Place(row, upgrade, 270, 5, 36, 36);
        var remove = MinusButton(() => _draft.Remove(card));
        GameUi.Place(row, remove, 311, 5, 36, 36);
        AddRow(card, upgrade, remove);
    }

    // The game's font has no arrows, so the two are drawn.
    private static void DrawUp(Button b) =>
        b.AddChild(new Polygon2D { Color = GameUi.Cream, Polygon = new Vector2[] { new(18, 9), new(28, 26), new(8, 26) } });

    private static void DrawUndo(Button b)
    {
        var arc = new Line2D { Width = 4, DefaultColor = GameUi.Cream };
        for (int i = 0; i <= 16; i++) arc.AddPoint(new Vector2(18, 19) + Vector2.FromAngle(Mathf.DegToRad(-90 + i * 17)) * 8);
        b.AddChild(arc);
        b.AddChild(new Polygon2D { Color = GameUi.Cream, Polygon = new Vector2[] { new(10, 11), new(19, 5), new(19, 17) } });
    }
}
