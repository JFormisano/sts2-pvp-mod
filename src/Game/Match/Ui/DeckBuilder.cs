using Godot;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// "Build your loadout": the Cards, Relics and Potions tabs, each a <see cref="BuilderPage"/>. They only change a
/// <see cref="LoadoutDraft"/>, which holds the rules. Of the opponent it shows their character and nothing else.
/// </summary>
internal sealed class DeckBuilder
{
    private const float TabLeft = 330, TabPitch = 320;

    private sealed record Tab(Button Button, Panel Back, Label Name, Label Count);

    public Control Root { get; } = GameUi.Full();
    public CharacterModel Character { get; }
    public LoadoutDraft Draft { get; }
    public CustomDuelRules Rules { get; private set; }
    private CharacterModel? _opponent;

    private readonly Label _against, _againstName;
    private readonly Tab[] _tabs = new Tab[3];
    private readonly BuilderPage?[] _pages = new BuilderPage?[3];
    private readonly Control _pageLayer = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private int _current;
    private Control? _tipOwner;
    private NHoverTipSet? _tip;

    public DeckBuilder(Node layer, CharacterModel character, LoadoutDraft draft, CustomDuelRules rules, Action back)
    {
        Character = character;
        Draft = draft;
        Rules = rules;
        Root.MouseFilter = Control.MouseFilterEnum.Stop;
        layer.AddChild(Root);
        GameUi.DropFocus();
        AddBackground();
        _pageLayer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Root.AddChild(_pageLayer);

        GameUi.OnScreen(Root, GameUi.Text(character.Title.GetFormattedText(), 27, bold: true, color: GameUi.Gold, centered: false), 34, 22, 290, 34);
        _against = GameUi.OnScreen(Root, GameUi.Text("against", GameUi.SmallSize, color: GameUi.Quiet, centered: false), 34, 58, 80, 30);
        _againstName = GameUi.OnScreen(Root, GameUi.Text("", GameUi.SmallSize, color: GameUi.Rival, centered: false), 114, 58, 210, 30);
        _against.Visible = false;

        string[] names = { "Cards", "Relics", "Potions" };
        for (int i = 0; i < names.Length; i++) _tabs[i] = AddTab(i, names[i]);
        for (int i = 0; i < _tabs.Length; i++)
        {
            var b = _tabs[i].Button;
            b.FocusNeighborLeft = b.GetPathTo(_tabs[Math.Max(0, i - 1)].Button);
            b.FocusNeighborRight = b.GetPathTo(_tabs[Math.Min(_tabs.Length - 1, i + 1)].Button);
            b.FocusNeighborTop = b.GetPathTo(b);
        }

        GameUi.AddBackRibbon(Root, back);
        var kept = GameUi.Text("Back to the lobby.\nYour loadout is kept.", GameUi.SmallSize, color: GameUi.Quiet, centered: false);
        GameUi.OnScreen(Root, kept, 34, 846, 280, 60);

        Select(0);
        if (GameUi.UsingController) Callable.From(FocusFirst).CallDeferred();
    }

    /// <summary>Every frame: the host may change a limit, and the opponent may arrive or pick someone else.</summary>
    public void Show(CustomDuelRules rules, CharacterModel? opponent)
    {
        if (opponent?.Id != _opponent?.Id)
        {
            _opponent = opponent;
            _against.Visible = opponent != null;
            _againstName.Text = opponent?.Title.GetFormattedText() ?? "";
        }
        if (rules == Rules) return;
        Rules = rules;
        Refresh();
    }

    public void Refresh()
    {
        ShowTabs();
        _pages[_current]?.Refresh();
    }

    public void Select(int index)
    {
        ClearTip();
        _current = index;
        for (int i = 0; i < _pages.Length; i++)
            if (_pages[i] is { } other) other.Root.Visible = i == index;
        if (_pages[index] == null)
        {
            var tab = _tabs[index].Button;
            var page = index == 0 ? (BuilderPage)new CardPage(this, _pageLayer, tab) : new ItemPage(this, _pageLayer, tab, relics: index == 1);
            _pages[index] = page;
            page.Start();
        }
        else _pages[index]!.Refresh();
        ShowTabs();
    }

    public void FocusForPad()
    {
        var focused = Root.GetViewport().GuiGetFocusOwner();
        if (focused == null || !Root.IsAncestorOf(focused)) FocusFirst();
    }

    private void FocusFirst()
    {
        if (GodotObject.IsInstanceValid(Root)) _pages[_current]?.FocusFirst();
    }

    public void Close()
    {
        ClearTip();
        if (!GodotObject.IsInstanceValid(Root)) return;
        foreach (var page in _pages) page?.Release();
        Root.QueueFree();
    }

    /// <summary>A controller's shoulder buttons change tab. They reach whichever control is focused, so every one is hooked.</summary>
    public void HookShoulders(Control control) => control.GuiInput += e =>
    {
        if (e is not InputEventAction || !GameUi.UsingController) return;
        int step = e.IsActionPressed(MegaInput.viewDeckAndTabLeft) ? -1
            : e.IsActionPressed(MegaInput.viewExhaustPileAndTabRight) ? 1 : 0;
        if (step == 0 || _current + step < 0 || _current + step >= _tabs.Length) return;
        control.AcceptEvent();
        GameUi.Press(() => Callable.From(() =>
        {
            if (!GodotObject.IsInstanceValid(Root)) return;
            Select(_current + step);
            FocusFirst();
        }).CallDeferred());
    };

    // ---------------------------------------------------------------- tabs

    private Tab AddTab(int index, string name)
    {
        var button = BuilderPage.Clear(new Button(), GameUi.Cream);
        var back = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore, ShowBehindParent = true };
        back.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        button.AddChild(back);
        var line = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        line.AddThemeConstantOverride("separation", 12);
        line.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var label = GameUi.Text(name, GameUi.ButtonSize, bold: true);
        var count = GameUi.Text("", GameUi.BodySize, bold: true);
        label.VerticalAlignment = count.VerticalAlignment = VerticalAlignment.Center;
        line.AddChild(label);
        line.AddChild(count);
        button.AddChild(line);
        button.Pressed += () => GameUi.Press(() => Select(index));
        HookShoulders(button);
        GameUi.OnScreen(Root, button, TabLeft + index * TabPitch, 24, 300, 72);
        return new Tab(button, back, label, count);
    }

    /// <summary>The selected tab has a gold border; a count turns red when that part does not fit.</summary>
    private void ShowTabs()
    {
        var counts = new[]
        {
            (Draft.Cards.Count, Rules.MaxDeck, Draft.CardProblems(Rules)),
            (Draft.Relics.Count, Rules.MaxRelics, Draft.RelicProblems(Rules)),
            (Draft.Potions.Count, Rules.MaxPotions, Draft.PotionProblems(Rules)),
        };
        for (int i = 0; i < _tabs.Length; i++)
        {
            bool on = i == _current;
            var (have, limit, problems) = counts[i];
            _tabs[i].Back.AddThemeStyleboxOverride("panel",
                BuilderPage.Style(new Color(on ? "2B4453" : "22363F"), on ? GameUi.Gold : new Color("182833"), 4, 12));
            _tabs[i].Name.AddThemeColorOverride("font_color", on ? GameUi.Gold : GameUi.Quiet);
            _tabs[i].Count.Text = $"{have} / {limit}";
            _tabs[i].Count.AddThemeColorOverride("font_color", problems.Count > 0 ? new Color("FF8069") : GameUi.Cream);
        }
    }

    /// <summary>Down from any tab, selected or not, goes into the page on screen.</summary>
    public void LinkTabsDown(Control to)
    {
        foreach (var tab in _tabs) tab.Button.FocusNeighborBottom = tab.Button.GetPathTo(to);
    }

    // ---------------------------------------------------------------- hover tips

    public void Tip(Control owner, IEnumerable<IHoverTip> tips, bool toTheRight)
    {
        ClearTip();
        var list = tips.ToList();
        if (list.Count == 0) return;
        var set = NHoverTipSet.CreateAndShow(owner, list, toTheRight ? HoverTipAlignment.Right : HoverTipAlignment.Left);
        if (set == null) return;
        _tipOwner = owner;
        _tip = set;
        set.Reparent(Root); // the game puts tips under its own screens, which this one covers
    }

    public void ClearTip(Control? of = null)
    {
        if (_tipOwner == null || of != null && of != _tipOwner) return;
        if (GodotObject.IsInstanceValid(_tipOwner)) NHoverTipSet.Remove(_tipOwner);
        if (_tip != null && GodotObject.IsInstanceValid(_tip)) _tip.QueueFree();
        _tipOwner = null;
        _tip = null;
    }

    /// <summary>The menu behind, blurred and dimmed.</summary>
    private void AddBackground()
    {
        var shader = new Shader
        {
            Code = "shader_type canvas_item;\n"
                 + "uniform sampler2D screen : hint_screen_texture, filter_linear_mipmap;\n"
                 + "void fragment() { COLOR = vec4(mix(textureLod(screen, SCREEN_UV, 3.5).rgb, vec3(0.047, 0.086, 0.114), 0.72), 1.0); }\n",
        };
        var back = GameUi.Box(Colors.White);
        back.Material = new ShaderMaterial { Shader = shader };
        back.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Root.AddChild(back);
    }

    // ---------------------------------------------------------------- for the test driver

    private CardPage? CardTab => _pages[0] as CardPage;
    private ItemPage? Items => _pages[_current] as ItemPage;
    public string RowNames => _pages[_current]?.RowNames ?? "";
    public IReadOnlyList<string> ShownCards => CardTab?.ShownCards ?? Array.Empty<string>();
    public IReadOnlyList<string> ShownItems => Items?.ShownItems ?? Array.Empty<string>();
    public Button? CardButton(string id) => CardTab?.CardButton(id);
    public Button? UpgradeButton(string id, bool upgraded = false) => CardTab?.UpgradeButton(id, upgraded);
    public Button? RemoveButton(string id, bool upgraded = false) => CardTab?.RemoveButton(id, upgraded);
    public Button? ItemButton(string id) => Items?.ItemButton(id);
    public Button? ItemRemoveButton(string id) => Items?.RemoveButton(id);
    public Button TabButton(int index) => _tabs[index].Button;
    public Button? BottomButton => _pages[_current]?.Bottom;
    public LineEdit? Search => _pages[_current]?.Search;
    public Button? Filter(int index) => _pages[_current]?.FilterAt(index);
    public Button? CostFilter(int index) => CardTab?.CostFilter(index);
    public int DrawnCards => CardTab?.DrawnCards ?? 0;
    public string Counts =>
        $"deck {Draft.Cards.Count}/{Rules.MaxDeck}, upgraded {Draft.Upgrades}/{Rules.MaxUpgrades}, rows {_pages[_current]?.RowCount}, "
        + $"relics {Draft.Relics.Count}/{Rules.MaxRelics}, potions {Draft.Potions.Count}/{Rules.MaxPotions}";
    public void ScrollTo(int y) => _pages[_current]?.ScrollTo(y);
    public IEnumerable<Control> Buttons => _tabs.Select(t => (Control)t.Button).Concat(_pages[_current]?.Buttons ?? Enumerable.Empty<Control>());
    public Control? FirstControl => _pages[_current]?.FirstControl;
    public string Warnings => _pages[_current]?.Warnings ?? "";
    public void FocusLastRow() => _pages[_current]?.FocusLastRow();
}
