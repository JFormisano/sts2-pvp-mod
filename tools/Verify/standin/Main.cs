using Godot;
using Sts2Pvp.Game.Verify;
using Sts2Pvp.GameAdapter.Verify;

/// <summary>One of each thing the door has to deal with. What happens to them shows in the "log" label and in state.</summary>
public partial class Main : Control
{
    private readonly Label _log = new() { Text = "nothing yet", Position = new(40, 40) };
    private readonly SortedDictionary<string, object> _facts = new() { ["clicks"] = 0, ["scroll"] = 0, ["pad"] = "" };

    private void Say(string text) { _log.Text = text; _facts["last"] = text; }

    public override void _Ready()
    {
        new HarmonyLib.Harmony("standin").PatchAll(typeof(Main).Assembly);
        AddChild(_log);
        var layer = new CanvasLayer { Layer = 5, Offset = new(100, 0) }; // places inside a moved layer
        AddChild(layer);
        layer.AddChild(Button("Host", new(300, 200), () => { _facts["clicks"] = (int)_facts["clicks"] + 1; Say("pressed Host"); }));
        AddChild(Button("Twin", new(300, 320), () => Say("pressed Twin 1")));
        AddChild(Button("Twin", new(700, 320), () => Say("pressed Twin 2")));
        var off = Button("Ready", new(300, 440), () => Say("pressed Ready"));
        off.Disabled = true;
        AddChild(off);

        AddChild(Button("Buried", new(1400, 200), () => Say("pressed Buried")));
        AddChild(new ColorRect { Position = new(1380, 180), Size = new(400, 120), Color = Colors.DarkRed }); // on top of it
        var ghost = Button("Ghost", new(1400, 440), () => { });
        ghost.Modulate = new(1, 1, 1, 0);
        AddChild(ghost);

        var hover = new Label { Text = "Hover me", Position = new(300, 560), MouseFilter = MouseFilterEnum.Stop };
        hover.MouseEntered += () => Say("tip is up");
        hover.MouseExited += () => Say("tip is gone");
        AddChild(hover);

        var field = new LineEdit { PlaceholderText = "Random", Position = new(300, 640), Size = new(300, 60) };
        field.TextChanged += t => _facts["field"] = t;
        AddChild(field);

        AddChild(new Card("Strike", new(300, 800), (from, to) => Say($"dropped Strike at {to.X:0},{to.Y:0}")));
        AddChild(new Goal { Position = new(1300, 700) });

        var wheel = new Label { Text = "Wheel", Position = new(700, 560), MouseFilter = MouseFilterEnum.Stop };
        wheel.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true } b) _facts["scroll"] = (int)_facts["scroll"] + (b.ButtonIndex == MouseButton.WheelDown ? 1 : b.ButtonIndex == MouseButton.WheelUp ? -1 : 0); };
        AddChild(wheel);

        InputMap.AddAction("controller_d_pad_up");
        if (DoorSetting.Parse(OS.GetEnvironment(DoorSetting.Variable)) is not { } setting) return;
        var door = new VerifyDoor(GetTree(), setting);
        door.Screen.Units.Add("Card");
        door.Screen.Units.Add("Goal");
        door.Screen.Name = c => c is Goal ? "opponent" : null;
        door.On("hello", _ => Task.FromResult<object?>(new { Build = "0.0.0-standin.000000", Pid = System.Environment.ProcessId, SavedRun = false }));
        door.On("state", _ => Task.FromResult<object?>(_facts));
        door.On("give", a => { Say("gave " + a[1]); return Task.FromResult<object?>("gave " + a[1]); });
        door.Open();
        if (OS.GetEnvironment("STS2PVP_LOGFILE") is { Length: > 0 } log) File.AppendAllText(log, "[duel] RESOLVED turn=1 hash=aa\n[match] open\n");
    }

    public override void _Input(InputEvent e)
    {
        if (e.IsActionPressed("controller_d_pad_up")) _facts["pad"] = "up";
        if (e is InputEventKey { Pressed: true, Keycode: Key.F9 }) _facts["key"] = "F9";
    }

    private static Button Button(string text, Vector2 at, Action pressed)
    {
        var b = new Button { Text = text, Position = at, Size = new(240, 70) };
        b.Pressed += pressed;
        return b;
    }
}

/// <summary>Like a card in the hand: the texts are on one child, and another child takes the mouse. It drifts while hovered.</summary>
public partial class Card : Control
{
    public Control Hitbox { get; } = new() { Size = new(160, 200) };
    private bool _held;

    public Card(string name, Vector2 at, Action<Vector2, Vector2> dropped)
    {
        Position = at;
        var face = new Control { MouseFilter = MouseFilterEnum.Ignore };
        face.AddChild(new Label { Text = "1" });
        face.AddChild(new Label { Text = name, Position = new(30, 30) });
        AddChild(face);
        AddChild(Hitbox);
        Hitbox.MouseEntered += () => CreateTween().TweenProperty(this, "position:y", at.Y - 30, 0.1);
        Hitbox.GuiInput += e =>
        {
            if (e is not InputEventMouseButton { ButtonIndex: MouseButton.Left } b) return;
            if (b.Pressed) _held = true;
            else if (_held) { _held = false; dropped(at, GetViewport().GetMousePosition()); } // MousePatches
        };
    }
}

public partial class Goal : Control
{
    public Control Hitbox { get; } = new() { Size = new(200, 200) };
    public Goal() => AddChild(Hitbox);
}
