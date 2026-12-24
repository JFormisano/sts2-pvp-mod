using Godot;
using MegaCrit.Sts2.Core.ControllerInput;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>The lobby's "Duel rules" stone: a row for each limit, with minus and plus for the host. Held, they repeat and speed
/// up; the host can also click the starting health and type it.</summary>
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
    private CustomDuelRules? _shown;
    private LineEdit? _health;
    private readonly Action _changed;

    /// <param name="changed">The host changed a setting. While nobody has joined, nothing else redraws the lobby.</param>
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
            if (host && id == RuleId.StartingHealth)
            {
                value.Visible = false; // the field over it shows the number
                _health = HealthField(y);
            }
            var minus = host ? Stepper("−", id, -1, 1654, y + 9) : null;
            var plus = host ? Stepper("+", id, 1, 1802, y + 9) : null;
            _rows.Add((id, value, minus, plus));
        }
        GameUi.OnScreen(Root, GameUi.Text(host ? "Your opponent sees these too." : "The host sets these.", GameUi.SmallSize, color: GameUi.Quiet),
            Left, 648, 590, 30);
    }

    private Button Stepper(string sign, RuleId id, int direction, float x, float y)
    {
        int repeats = 0;
        var timer = new Godot.Timer();
        var button = GameUi.TealButton(sign, () =>
        {
            if (repeats == 0) Change(_rules.Step(id, direction)); // after a hold, letting go adds nothing
            repeats = 0;
        });
        button.AddChild(timer);
        void Hold()
        {
            if (!timer.IsStopped()) return;
            repeats = 0;
            timer.Start(0.4);
        }
        timer.Timeout += () => GameUi.Press(() =>
        {
            if (button.Disabled) { timer.Stop(); return; }
            timer.WaitTime = 0.08;
            Change(_rules.Step(id, direction, CustomDuelRules.HoldAmount(id, repeats++)));
        });
        button.ButtonDown += Hold;
        button.ButtonUp += timer.Stop;
        button.FocusExited += timer.Stop;
        // A controller's select never presses a Godot button down (see GameUi), so it is watched here.
        button.GuiInput += e =>
        {
            if (e is not InputEventAction || !GameUi.UsingController) return;
            if (e.IsActionPressed(MegaInput.select) && !button.Disabled) Hold();
            else if (e.IsActionReleased(MegaInput.select)) timer.Stop();
        };
        button.AddThemeFontSizeOverride("font_size", GameUi.BodySize);
        return GameUi.OnScreen(Root, button, x, y, 44, 44);
    }

    private LineEdit HealthField(float y)
    {
        var field = GameUi.Field("", "", text => Change(_rules.WithTypedHealth(text)));
        var box = (StyleBoxFlat)field.GetThemeStylebox("normal").Duplicate();
        box.ContentMarginLeft = box.ContentMarginRight = 2;
        field.AddThemeStyleboxOverride("normal", box);
        field.AddThemeFontOverride("font", GameUi.Kreon(bold: true));
        field.AddThemeColorOverride("font_color", GameUi.Gold);
        field.Alignment = HorizontalAlignment.Center;
        field.MaxLength = 6; // "Normal"
        field.SelectAllOnFocus = true;
        field.FocusMode = Control.FocusModeEnum.Click; // a controller's directions go past it: it holds plus or minus instead
        field.TextSubmitted += _ => field.ReleaseFocus();
        field.FocusExited += () => field.Text = _rules.Text(RuleId.StartingHealth);
        return GameUi.OnScreen(Root, field, 1704, y + 9, 92, 44);
    }

    private void Change(CustomDuelRules rules)
    {
        MatchFlow.ChangeRules(rules);
        _changed();
    }

    // For the test driver.
    public Button? Button(RuleId id, int direction) => _rows.Where(r => r.Id == id).Select(r => direction < 0 ? r.Minus : r.Plus).FirstOrDefault();
    public int ButtonCount => _rows.Sum(r => (r.Minus != null ? 1 : 0) + (r.Plus != null ? 1 : 0));
    public LineEdit? Health => _health;
    public string Values => string.Join(" ", _rows.Select(r => r.Value.Text));

    public void Show(CustomDuelRules rules)
    {
        _rules = rules;
        if (rules == _shown) return; // called every frame in the lobby
        _shown = rules;
        foreach (var (id, value, minus, plus) in _rows)
        {
            var text = rules.Text(id);
            if (value.Text != text)
            {
                value.Text = text;
                // "Unlimited" is wider than the space between the buttons at the size of the numbers.
                value.AddThemeFontSizeOverride("font_size", text == "Unlimited" ? GameUi.SmallSize : GameUi.ButtonSize);
            }
            if (id == RuleId.StartingHealth && _health != null && !_health.HasFocus() && _health.Text != text) _health.Text = text;
            if (minus != null) minus.Disabled = rules.Step(id, -1) == rules;
            if (plus != null) plus.Disabled = rules.Step(id, 1) == rules;
        }
    }
}
