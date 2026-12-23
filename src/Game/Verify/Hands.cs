using Godot;
using Sts2Pvp.GameAdapter.Verify;

namespace Sts2Pvp.Game.Verify;

/// <summary>
/// A player's mouse, keyboard and controller, as events fed in where Godot takes the real ones. So a click lands on whatever is
/// really under the mouse, hover effects run, and nothing here calls a button's code. The PC's own mouse does not move.
/// </summary>
internal sealed class Hands(SceneTree tree, ScreenReader screen)
{
    /// <summary>Where this mouse is, once it has been used.</summary>
    public static Vector2? Mouse { get; private set; }
    private Vector2 _at = new(5, 5);

    public async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    /// <summary>Puts the mouse on something once it has stopped moving, and makes sure nothing else is in front of it.</summary>
    public async Task<string> HoverAsync(string name, bool mustBeOn = false)
    {
        var locator = Locator.Parse(name);
        if (locator.Kind == Locator.By.Place)
        {
            await MoveAsync(new Vector2(locator.X, locator.Y));
            return Under()?.GetPath().ToString() ?? "nothing";
        }
        string problem = "";
        for (var until = Time.GetTicksMsec() + 3000; Time.GetTicksMsec() < until; await Frames(3))
        {
            var seen = Find(locator);
            if (mustBeOn && !seen.Item.Enabled) { problem = "it is switched off"; continue; }
            var before = seen.Item;
            await Frames(2);
            if (!GodotObject.IsInstanceValid(seen.Hit)) { problem = "it went away"; continue; }
            seen = Find(locator);
            if (Math.Abs(seen.Item.X - before.X) + Math.Abs(seen.Item.Y - before.Y) > 1) { problem = "it keeps moving"; continue; }
            var owner = Owner(seen);
            // Fanned cards and wide labels can have their middle covered, so a few places are tried, as a player would.
            foreach (var part in new[] { 0.5f, 0.25f, 0.1f, 0.75f })
            {
                await MoveAsync(new Vector2(seen.Item.X + seen.Item.Width * part, seen.Item.Y + seen.Item.Height * 0.5f));
                var under = Under();
                if (under != null && GodotObject.IsInstanceValid(owner) && (under == owner || owner.IsAncestorOf(under))) return Locator.Describe(seen.Item);
                problem = under == null ? "the mouse finds nothing there" : $"{under.GetType().Name} /{tree.Root.GetPathTo(under)} is in front of it";
            }
        }
        throw new LocatorException($"Can't get the mouse onto '{name}': {problem}.");
    }

    public async Task<string> ClickAsync(string name, MouseButton button = MouseButton.Left)
    {
        var what = await HoverAsync(name, mustBeOn: true);
        await ButtonAsync(button, true);
        await ButtonAsync(button, false);
        return what;
    }

    public async Task<string> DragAsync(string from, string to)
    {
        var what = await HoverAsync(from, mustBeOn: true);
        await ButtonAsync(MouseButton.Left, true);
        try
        {
            var goal = Locator.Parse(to);
            for (int step = 1; step <= 20; step++) // the goal can move while something is held
            {
                var end = goal.Kind == Locator.By.Place ? new Vector2(goal.X, goal.Y) : Middle(Find(goal).Item);
                await MoveAsync(_at.Lerp(end, 1f / (21 - step)), frames: 1);
            }
            await Frames(10);
        }
        finally { await ButtonAsync(MouseButton.Left, false); }
        return what;
    }

    public async Task ScrollAsync(string name, int notches)
    {
        await HoverAsync(name);
        for (int i = 0; i < Math.Abs(notches); i++)
        {
            var wheel = notches > 0 ? MouseButton.WheelDown : MouseButton.WheelUp;
            await ButtonAsync(wheel, true, 1);
            await ButtonAsync(wheel, false, 2);
        }
    }

    public async Task TypeAsync(string text)
    {
        foreach (var letter in text)
        {
            Key(Godot.Key.None, letter, true);
            Key(Godot.Key.None, letter, false);
            await Frames(1);
        }
    }

    /// <summary>A key by Godot's name for it: Enter, Escape, Backspace, Up, F9, E.</summary>
    public async Task KeyAsync(string name)
    {
        var key = OS.FindKeycodeFromString(name);
        if (key == Godot.Key.None) throw new LocatorException($"No key is called '{name}'. Try Enter, Escape, Backspace, Up or a letter.");
        await NeedFocusAsync();
        Key(key, '\0', true);
        await Frames(3);
        Key(key, '\0', false);
        await Frames(3);
    }

    /// <summary>A controller button as the game hears it from Steam: an action with the button's name.</summary>
    public async Task PadAsync(string action)
    {
        if (!InputMap.HasAction(action)) throw new LocatorException($"The game has no controller action '{action}'.");
        await NeedFocusAsync();
        foreach (var pressed in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = pressed });
            await Frames(4);
        }
    }

    // ----------------------------------------------------------------

    private static Vector2 Middle(ScreenItem i) => new(i.X + i.Width / 2, i.Y + i.Height / 2);

    private ScreenReader.Seen Find(Locator locator)
    {
        var all = screen.Read();
        var item = locator.Pick(all.Select(s => s.Item));
        return all.First(s => ReferenceEquals(s.Item, item));
    }

    private Control? Under() => tree.Root.GuiGetHoveredControl();

    /// <summary>What takes the mouse for this item: itself, or for a text the thing it is written on.</summary>
    private static Control Owner(ScreenReader.Seen seen)
    {
        if (seen.Item.Clickable) return seen.Control;
        Control owner = seen.Control;
        while (owner.MouseFilter == Control.MouseFilterEnum.Ignore && owner.GetParent() is Control parent) owner = parent;
        return owner;
    }

    /// <summary>The game ignores keys and controllers in a window that is not in front.</summary>
    private async Task NeedFocusAsync()
    {
        if (DisplayServer.WindowIsFocused()) return;
        DisplayServer.WindowMoveToForeground();
        for (var until = Time.GetTicksMsec() + 2000; Time.GetTicksMsec() < until; await Frames(1))
            if (DisplayServer.WindowIsFocused()) return;
        throw new LocatorException("This copy's window is not in front, and the game ignores keys and controllers then.");
    }

    private async Task MoveAsync(Vector2 to, int frames = 2)
    {
        var window = tree.Root.GetFinalTransform();
        Vector2 at = window * to, moved = at - window * _at;
        Mouse = _at = to;
        // The game goes back from controller to mouse on a motion with some speed.
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = moved, Velocity = moved * 60, ButtonMask = _held });
        await Frames(frames);
    }

    private MouseButtonMask _held;

    private async Task ButtonAsync(MouseButton button, bool down, int frames = 3)
    {
        var at = tree.Root.GetFinalTransform() * _at;
        if (button == MouseButton.Left) _held = down ? MouseButtonMask.Left : 0;
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = button, Pressed = down, Position = at, GlobalPosition = at, ButtonMask = _held, Factor = 1 });
        await Frames(frames);
    }

    private static void Key(Key key, char letter, bool down) =>
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = down ? letter : 0, Pressed = down });
}
