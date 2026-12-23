using Godot;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>The lobby's "Duel rules" stone: a row for each limit, with minus and plus for the host.</summary>
internal sealed class RulesPanel
{
    private const float Left = 1296, Top = 112, FirstRow = 200, RowHeight = 62;

    private static readonly (RuleId Id, string Name)[] Rows =
    {
        (RuleId.MaxDeck, "Deck size, at most"), (RuleId.MinDeck, "Deck size, at least"), (RuleId.MaxCopies, "Copies of a card"),
        (RuleId.MaxUpgrades, "Upgraded cards"), (RuleId.MaxRelics, "Relics"), (RuleId.MaxPotions, "Potions"),
        (RuleId.StartingHealth, "Starting health"),
    };

    public Control Root { get; } = GameUi.Full();
    private readonly List<(RuleId Id, Label Value, Button? Minus, Button? Plus)> _rows = new();
    private CustomDuelRules _rules = new();
    private readonly Action _changed;

    /// <param name="changed">The host pressed minus or plus. While nobody has joined, nothing else redraws the lobby.</param>
    public RulesPanel(Control parent, bool host, Action changed)
    {
        _changed = changed;
        parent.AddChild(Root);
        GameUi.OnScreen(Root, GameUi.Stone(), Left, Top, 590, 600);
        GameUi.OnScreen(Root, GameUi.Text("Duel rules", GameUi.TitleSize, bold: true, color: GameUi.Gold), Left, 140, 590, 46);
        for (int i = 0; i < Rows.Length; i++)
        {
            var (id, name) = Rows[i];
            float y = FirstRow + i * RowHeight;
            GameUi.OnScreen(Root, GameUi.Text(name, GameUi.BodySize, bold: true, centered: false), 1336, y + 13, 300, 36);
            var value = GameUi.Text("", GameUi.ButtonSize, bold: true, color: GameUi.Gold);
            GameUi.OnScreen(Root, value, 1699, y + 11, 102, 40);
            var minus = host ? Stepper("−", id, -1, 1654, y + 9) : null;
            var plus = host ? Stepper("+", id, 1, 1802, y + 9) : null;
            _rows.Add((id, value, minus, plus));
        }
        GameUi.OnScreen(Root, GameUi.Text(host ? "Your opponent sees these too." : "The host sets these.", GameUi.SmallSize, color: GameUi.Quiet),
            Left, 648, 590, 30);
    }

    private Button Stepper(string sign, RuleId id, int direction, float x, float y)
    {
        var button = GameUi.TealButton(sign, () =>
        {
            MatchFlow.ChangeRules(_rules.Step(id, direction));
            _changed();
        });
        button.AddThemeFontSizeOverride("font_size", GameUi.BodySize);
        return GameUi.OnScreen(Root, button, x, y, 44, 44);
    }

    // For the test driver.
    public Button? Button(RuleId id, int direction) => _rows.Where(r => r.Id == id).Select(r => direction < 0 ? r.Minus : r.Plus).FirstOrDefault();
    public int ButtonCount => _rows.Sum(r => (r.Minus != null ? 1 : 0) + (r.Plus != null ? 1 : 0));
    public string Values => string.Join(" ", _rows.Select(r => r.Value.Text));

    public void Show(CustomDuelRules rules)
    {
        _rules = rules;
        foreach (var (id, value, minus, plus) in _rows)
        {
            var text = rules.Text(id);
            if (value.Text != text) value.Text = text;
            if (minus != null) minus.Disabled = rules.Step(id, -1) == rules;
            if (plus != null) plus.Disabled = rules.Step(id, 1) == rules;
        }
    }
}
