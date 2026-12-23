using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// The duel's read-outs: an icon row under each fighter for the duel powers the game itself does not show, the faded icons and the
/// damage total of your plays this turn (<see cref="TurnForecast"/>), and a list of what the opponent played last turn. The icons are pictures only. Giving the creature the real power would let the
/// game act on it a second time (ParryPower adds Sovereign Blade's block again, DemonFormPower gives Strength again).
/// </summary>
internal static class ReadoutDisplay
{
    private static readonly PowerRow Mine = new(), Theirs = new();
    private static Label? _played;
    private static IReadOnlyList<Play>? _shownPlays;
    private static readonly DamageTotal Total = new();
    private static TurnForecast? _forecast;
    private static object? _forecastFor;
    private static object? _drawnFor;

    /// <summary>What is spelled out beside the fighters right now, or null.</summary>
    internal static TurnForecast? Forecast => _forecast;

    public static void Reset()
    {
        Mine.Reset(); Theirs.Reset(); Total.Reset(); _played = null; _shownPlays = null; _forecast = null; _forecastFor = null; _drawnFor = null;
    }

    public static void Update(IAdapterSession s)
    {
        try
        {
            UpdateForecast(s);
            // The same board the health bars show: held at the start of the turn until it resolves.
            var self = HeldDisplay.Me ?? s.State[DuelBridge.Me];
            var opp = HeldDisplay.Opponent ?? s.State[1 - DuelBridge.Me];
            bool over = s.Phase == AdapterPhase.Over && !HeldDisplay.Playing;
            Mine.Show(DuelBridge.Local!, self, opp, over, _forecast?.Mine);
            Theirs.Show(DuelBridge.Opponent!, opp, self, over, _forecast?.Theirs);
            Total.Show(_forecast?.Damage ?? 0);
            Mine.LogIcons(DuelBridge.Local!);
            Theirs.LogIcons(DuelBridge.Opponent!);
            // Not before the playback has shown them.
            if (!HeldDisplay.Playing) ShowPlayed(s.LastPlayedAgainst(DuelBridge.Me));
        }
        catch (Exception e) { ModEntry.Log.Error("[duel] readout: " + e.Message); }
    }

    /// <summary>Works the forecast out again after a play; it stays up while we wait for the opponent.</summary>
    private static void UpdateForecast(IAdapterSession s)
    {
        if (HeldDisplay.Opponent == null || HeldDisplay.Playing) { _forecast = null; _forecastFor = null; }
        else if (s.Phase == AdapterPhase.Planning && s.ActivePlayer == DuelBridge.Me && s.Preview is { } preview)
        {
            var turnEnd = DuelBridge.TurnEndForecast();
            var key = (preview, preview.Plays.Count, string.Join(";", turnEnd.Select(p => string.Join(",", p.Effects))));
            if (!key.Equals(_forecastFor) || HeldDisplay.MyBlock == null)
            {
                _forecastFor = key;
                _forecast = TurnForecast.For(s, DuelBridge.Me, turnEnd);
                HeldDisplay.MyBlock = _forecast?.Block;
                if (_forecast != null) DuelBridge.Log($"preview: damage {_forecast.Damage}, block {_forecast.Block}");
            }
        }
        var drawn = (_forecastFor, DuelBridge.Local!.Powers.Count, DuelBridge.Opponent!.Powers.Count, OpponentLook.Osty);
        if (drawn.Equals(_drawnFor)) return;
        _drawnFor = drawn;
        HeldDisplay.Redraw();
    }

    private static void ShowPlayed(IReadOnlyList<Play>? plays)
    {
        if (plays == null) return;
        bool alive = _played != null && GodotObject.IsInstanceValid(_played);
        if (alive && ReferenceEquals(plays, _shownPlays)) return;
        var room = NCombatRoom.Instance;
        if (room == null) return;
        if (!alive)
        {
            // A narrow column on the right edge: the opponent, mirroring the player, can reach x = 1735 on a 1920 wide screen.
            _played = new Label { AnchorLeft = 1, AnchorRight = 1, OffsetLeft = -176, OffsetRight = -4, OffsetTop = 220, AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore };
            _played.AddThemeFontSizeOverride("font_size", 18);
            room.AddChild(_played);
        }
        const int max = 15;
        var lines = plays.Take(max).Select(PlayName).ToList();
        if (plays.Count > max) lines.Add($"+{plays.Count - max} more");
        _played!.Text = "Opponent played\nlast turn:\n" + (lines.Count == 0 ? "nothing" : string.Join("\n", lines));
        _shownPlays = plays;
        DuelBridge.Log("opponent played: " + (plays.Count == 0 ? "nothing" : string.Join(", ", plays.Select(PlayName))));
    }

    /// <summary>A card's label is its title already; a potion's is its id.</summary>
    private static string PlayName(Play p)
    {
        if (!p.Has(PlayTraits.Potion)) return p.Label;
        var potion = ModelDb.AllPotions.FirstOrDefault(m => m.Id.Entry == p.Label);
        return (potion?.Title.GetFormattedText() ?? p.Label) + " (potion)";
    }

    /// <summary>The icon row of one fighter. Rebuilt only when what it shows changes.</summary>
    private sealed class PowerRow
    {
        private HFlowContainer? _row;
        private string _shown = "", _icons = "";

        public void Reset() { _row = null; _shown = ""; _icons = ""; }

        /// <summary>
        /// Logs what is drawn by a fighter whenever it changes, and where each icon comes from: the game's own power icons (which can
        /// outlive their power) or this read-out.
        /// </summary>
        public void LogIcons(Creature creature)
        {
            if (NCombatRoom.Instance?.GetCreatureNode(creature) is not { } node) return;
            // As drawn, not the preview underneath.
            var game = HeldDisplay.AsDrawn(() => Drawn(node).Where(i => i.Visible).Select(i => $"{i.Model.Id.Entry} {i.Model.Amount}{(creature.Powers.Contains(i.Model) ? "" : " (left over, not on the creature)")}").ToList());
            var text = $"game [{string.Join(", ", game)}], duel [{_shown}]";
            if (text == _icons) return;
            _icons = text;
            DuelBridge.Log($"icons on {(creature == DuelBridge.Local ? "me" : "opponent")}: {text}");
        }

        private static IEnumerable<NPower> Drawn(Node parent) =>
            parent.GetChildren().SelectMany(c => c is NPower power ? (power.IsQueuedForDeletion() ? Enumerable.Empty<NPower>() : new[] { power }) : Drawn(c));

        public void Show(Creature creature, Fighter f, Fighter foe, bool over, IReadOnlyList<(string Power, int Amount)>? pending)
        {
            if (over) SettleGameIcons(creature, f);
            // Powers the creature really has (StateSync's, or one the game applied itself) already have an icon.
            // Compare with what the game's icons read, not the preview underneath them.
            var real = HeldDisplay.AsDrawn(() => creature.Powers.GroupBy(p => Key(p.Id.Entry)).ToDictionary(g => g.Key, g => g.Sum(p => p.Amount)));
            var powers = DuelReadout.NeedingIcon(f, name => real.TryGetValue(Key(name), out var amount) ? amount : null, foe);
            var coming = pending ?? Array.Empty<(string Power, int Amount)>();
            var text = string.Join(",", powers.Select(p => $"{p.Power} {p.Amount}").Concat(coming.Select(p => $"{p.Power} {p.Amount:+0;-0}")));
            bool alive = _row != null && GodotObject.IsInstanceValid(_row);
            if (text == _shown && (text.Length == 0 || alive)) return;
            var node = NCombatRoom.Instance?.GetCreatureNode(creature);
            if (node == null) return; // not there yet: try again next frame
            if (!alive)
            {
                _row = new HFlowContainer { Position = new Vector2(-150, 150), Size = new Vector2(300, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
                node.AddChild(_row);
            }
            foreach (var child in _row!.GetChildren()) { _row.RemoveChild(child); child.QueueFree(); }
            foreach (var (power, amount) in powers) _row.AddChild(Chip(power, amount.ToString()));
            foreach (var (power, amount) in coming)
            {
                var chip = Chip(power, amount.ToString("+0;-0"));
                chip.Modulate = new Color(1, 1, 1, 0.55f); // faded until the turn resolves
                _row.AddChild(chip);
            }
            _shown = text;
            DuelBridge.Log($"duel powers on {(creature == DuelBridge.Local ? "me" : "opponent")}: {(text.Length == 0 ? "none" : text)}");
        }

        /// <summary>The fight is over, so nothing acts on these powers any more: a relic's (Gorget) may still read its old number.</summary>
        private static void SettleGameIcons(Creature creature, Fighter f)
        {
            foreach (var power in creature.Powers.ToList())
            {
                if (DuelReadout.FinalAmount(f, Key(power.Id.Entry)) is not { } want || want == power.Amount) continue;
                if (want == 0) power.RemoveInternal(); else power.SetAmount(want, silent: true);
            }
        }

        private static Control Chip(string power, string amount)
        {
            var (icon, title) = Look(power);
            // Nothing here may take the mouse: the row sits by the fighter and would block targeting. So no hover text either.
            var chip = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            if (icon != null)
                chip.AddChild(new TextureRect
                {
                    Texture = icon, CustomMinimumSize = new Vector2(36, 36), MouseFilter = Control.MouseFilterEnum.Ignore,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                });
            var label = new Label { Text = icon == null ? $"{title} {amount}" : amount, MouseFilter = Control.MouseFilterEnum.Ignore };
            label.AddThemeFontSizeOverride("font_size", 20);
            chip.AddChild(label);
            return chip;
        }

        /// <summary>The picture and name for a duel power: the game's power of that name, else its relic, else the name alone.</summary>
        private static (Texture2D? Icon, string Title) Look(string power)
        {
            // Duel stacks named differently from anything in the game.
            var key = Key(power switch
            {
                Powers.StrengthSap => "DarkShackles",
                Powers.TempDexterity => "Anticipate",
                Powers.ExtraTurnLater or Powers.ExtraTurnDue => "Ambergris",
                Powers.Vitruvian => "VitruvianMinion",
                _ => power,
            });
            if (ModelDb.AllPowers.FirstOrDefault(p => Key(p.Id.Entry) == key) is { } model) return (model.Icon, model.Title.GetFormattedText());
            if (ModelDb.AllRelics.FirstOrDefault(r => Key(r.Id.Entry) == key) is { } relic) return (relic.Icon, relic.Title.GetFormattedText());
            return (null, power);
        }

        private static string Key(string id)
        {
            var s = id.Replace("_", "").ToUpperInvariant();
            return s.EndsWith("POWER", StringComparison.Ordinal) && s.Length > 5 ? s[..^5] : s;
        }
    }
}
