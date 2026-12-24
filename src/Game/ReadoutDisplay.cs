using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// The duel's read-outs: icons for the duel powers the game itself does not show, at the end of each fighter's own power row, the faded icons and the
/// damage total of your plays this turn (<see cref="TurnForecast"/>), and a list of what the opponent played last turn. The icons are pictures only. Giving the creature the real power would let the
/// game act on it a second time (ParryPower adds Sovereign Blade's block again, DemonFormPower gives Strength again).
/// </summary>
internal static class ReadoutDisplay
{
    private static readonly PowerRow Mine = new(), Theirs = new();
    private static PlayedTablet? _played;
    private static IReadOnlyList<Play>? _shownPlays;
    private static TurnResult? _watched;
    private static readonly DamageTotal Total = new();
    private static TurnForecast? _forecast;
    /// <summary>The preview, its number of plays and the end-of-turn plays the forecast was worked out from.</summary>
    private static (OpponentPreview? Preview, int Plays, IReadOnlyList<Play> TurnEnd) _forecastFor;
    private static ((OpponentPreview?, int, IReadOnlyList<Play>), int, int, Creature?) _drawnFor;

    /// <summary>The game's own icon for this power shows an old number, so ours takes its place.</summary>
    internal static bool Replaced(PowerModel power) => Mine.Replaces(power) || Theirs.Replaces(power);

    /// <summary>What is spelled out beside the fighters right now, or null.</summary>
    internal static TurnForecast? Forecast => _forecast;

    internal static PlayedTablet? Tablet => _played?.Alive == true ? _played : null;

    public static void Reset()
    {
        FrameTiming.Flush();
        Mine.Reset(); Theirs.Reset(); Total.Reset(); _played?.Remove(); _played = null; _shownPlays = null; _watched = null; _forecast = null; _forecastFor = default; _drawnFor = default;
    }

    /// <summary>The playback of this result is over or was skipped: the played list may show its turn.</summary>
    public static void Watched(TurnResult? result) => _watched = result;

    public static void Update(IAdapterSession s)
    {
        long started = FrameTiming.Start();
        try
        {
            UpdateForecast(s);
            // The same board the health bars show: held at the start of the turn until it resolves.
            var self = HeldDisplay.Me ?? s.State[DuelBridge.Me];
            var opp = HeldDisplay.Opponent ?? s.State[1 - DuelBridge.Me];
            bool over = s.Phase == AdapterPhase.Over && !HeldDisplay.Playing;
            Mine.Update(DuelBridge.Local!, self, opp, over, _forecast?.Mine, _forecast?.FromTurnStart);
            Theirs.Update(DuelBridge.Opponent!, opp, self, over, _forecast?.Theirs);
            Total.Show(_forecast?.Damage ?? 0);
            // Not before the playback has shown them.
            // A net duel's result arrives some frames before its playback starts.
            if (!HeldDisplay.Playing && ReferenceEquals(s.LastResult, _watched)) ShowPlayed(s.LastPlayedAgainst(DuelBridge.Me));
        }
        catch (Exception e) { ModEntry.Log.Error("[duel] readout: " + e.Message); }
        finally { FrameTiming.Stop(started); }
    }

    /// <summary>Works the forecast out again after a play; it stays up while we wait for the opponent.</summary>
    private static void UpdateForecast(IAdapterSession s)
    {
        if (HeldDisplay.Opponent == null || HeldDisplay.Playing) { _forecast = null; _forecastFor = default; }
        else if (s.Phase == AdapterPhase.Planning && s.ActivePlayer == DuelBridge.Me && s.Preview is { } preview)
        {
            var turnEnd = DuelBridge.TurnEndForecast();
            if (preview != _forecastFor.Preview || preview.Plays.Count != _forecastFor.Plays || !SameEffects(turnEnd, _forecastFor.TurnEnd)
                || HeldDisplay.MyBlock == null)
            {
                _forecastFor = (preview, preview.Plays.Count, turnEnd);
                _forecast = TurnForecast.For(s, DuelBridge.Me, turnEnd);
                HeldDisplay.MyBlock = _forecast?.Block;
                if (_forecast != null) DuelBridge.Log($"preview: damage {_forecast.Damage}, block {_forecast.Block}");
            }
        }
        var drawn = (_forecastFor, DuelBridge.Local!.Powers.Count, DuelBridge.Opponent!.Powers.Count, OpponentLook.Osty);
        if (drawn == _drawnFor) return;
        _drawnFor = drawn;
        HeldDisplay.Redraw();
    }

    private static bool SameEffects(IReadOnlyList<Play> now, IReadOnlyList<Play> before)
    {
        if (now.Count != before.Count) return false;
        for (int i = 0; i < now.Count; i++)
            if (!now[i].Effects.SequenceEqual(before[i].Effects)) return false;
        return true;
    }

    private static void ShowPlayed(IReadOnlyList<Play>? plays)
    {
        if (plays == null) return;
        bool alive = _played?.Alive == true;
        if (alive && ReferenceEquals(plays, _shownPlays)) return;
        if (NCombatRoom.Instance is not { } room || NRun.Instance?.GlobalUi is not { } ui) return;
        if (!alive)
        {
            _played?.Remove();
            _played = new PlayedTablet(ui, room);
        }
        _played!.Show(PlayedList.Lines(plays));
        _shownPlays = plays;
        DuelBridge.Log("opponent played: " + (plays.Count == 0 ? "nothing" : string.Join(", ", plays.Select(PlayName))));
    }

    private static string PlayName(Play p) => PlayedTablet.PlayName(p) + (p.Has(PlayTraits.Potion) ? " (potion)" : "");

    /// <summary>
    /// The duel's icons for one fighter. They sit in the game's own power row, after its icons, so a fighter has one row.
    /// Worked out again only when something it reads changes; placed every frame, as the game moves its row.
    /// </summary>
    private sealed class PowerRow
    {
        private Control? _row;
        private NPowerContainer? _game;
        /// <summary><see cref="Inputs"/> as they were when the row was last worked out.</summary>
        private int? _workedOutFor;
        private string _shown = "";
        private string _icons = "";
        /// <summary>The chips as built, each with its power; a faded one (still to come) takes no game icon's place.</summary>
        private readonly List<(Control Node, string Key, bool Pending)> _chips = new();
        private HashSet<PowerModel> _replaced = new();
        private float _iconWidth;

        public void Reset() { _row = null; _game = null; _workedOutFor = null; _shown = ""; _icons = ""; _chips.Clear(); _replaced.Clear(); }

        public bool Replaces(PowerModel power) => _replaced.Contains(power);

        public void Update(Creature creature, Fighter f, Fighter foe, bool over, IReadOnlyList<(string Power, int Amount)>? pending,
            IReadOnlyList<(string Power, int Amount)>? fromTurnStart = null)
        {
            if (_game == null || !GodotObject.IsInstanceValid(_game))
                _game = NCombatRoom.Instance?.GetCreatureNode(creature) is { } node ? Find(node) : null;
            int? inputs = _game == null ? null : Inputs(_game, creature, f, foe, over, pending, fromTurnStart);
            if (inputs != null && inputs == _workedOutFor) { Place(); return; }
            // Stays null if the row could not be built, so the next frame tries again.
            _workedOutFor = Show(creature, f, foe, over, pending, fromTurnStart) ? inputs : null;
            LogIcons(creature);
        }

        /// <summary>
        /// Everything <see cref="Show"/> and <see cref="LogIcons"/> read, as one number. Reading it allocates next to nothing,
        /// which working the row out every frame did not.
        /// </summary>
        private int Inputs(NPowerContainer game, Creature creature, Fighter f, Fighter foe, bool over,
            IReadOnlyList<(string Power, int Amount)>? pending, IReadOnlyList<(string Power, int Amount)>? fromTurnStart)
        {
            var hash = new HashCode();
            DuelReadout.AddInputs(ref hash, f, foe);
            hash.Add(HeldDisplay.Opponent != null); // held, the drawn amounts are the fighter's, not the creature's
            hash.Add(over);
            hash.Add(RuntimeHelpers.GetHashCode(pending));
            hash.Add(RuntimeHelpers.GetHashCode(fromTurnStart));
            hash.Add(_row != null && GodotObject.IsInstanceValid(_row));
            var powers = creature.Powers;
            int count = 0;
            foreach (var power in powers) { hash.Add(RuntimeHelpers.GetHashCode(power)); hash.Add(power.Amount); count++; }
            hash.Add(count);
            // The game's own icons, which come, go and hide on their own time (a removed one fades out first).
            for (int i = 0, n = game.GetChildCount(); i < n; i++)
            {
                if (game.GetChild(i) is not NPower icon) continue;
                hash.Add(icon.GetInstanceId());
                hash.Add(icon.Visible);
                hash.Add(icon.IsQueuedForDeletion());
                hash.Add(icon.Model.Amount);
            }
            return hash.ToHashCode();
        }

        /// <summary>
        /// Logs what is drawn by a fighter whenever it changes, and where each icon comes from: the game's own power icons (which can
        /// outlive their power) or this read-out.
        /// </summary>
        private void LogIcons(Creature creature)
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

        /// <returns>False if there is something to show and no game row to show it in yet.</returns>
        private bool Show(Creature creature, Fighter f, Fighter foe, bool over, IReadOnlyList<(string Power, int Amount)>? pending,
            IReadOnlyList<(string Power, int Amount)>? fromTurnStart)
        {
            if (over) SettleGameIcons(creature, f);
            // Powers the creature really has (StateSync's, or one the game applied itself) already have an icon.
            // Compare with what the game's icons read, not the preview underneath them.
            var real = HeldDisplay.AsDrawn(() => creature.Powers.GroupBy(p => Key(p.Id.Entry)).ToDictionary(g => g.Key, g => g.Sum(p => p.Amount)));
            int? GameShows(string name) => real.TryGetValue(Key(name), out var amount) ? amount : null;
            var powers = DuelReadout.NeedingIcon(f, GameShows, foe);
            var none = Array.Empty<(string Power, int Amount)>();
            var coming = DuelReadout.NotYetShown(pending ?? none, f, fromTurnStart ?? none, GameShows);
            var keys = powers.Select(p => Key(p.Power)).ToHashSet();
            var replaced = creature.Powers.Where(p => keys.Contains(Key(p.Id.Entry))).ToHashSet();
            if (!replaced.SetEquals(_replaced))
            {
                _replaced = replaced;
                HeldDisplay.Redraw(); // hides the game's icons we now stand in for, and brings back the others
            }
            var text = string.Join(",", powers.Select(p => $"{p.Power} {p.Amount}").Concat(coming.Select(p => $"{p.Power} {p.Amount:+0;-0}")));
            bool alive = _row != null && GodotObject.IsInstanceValid(_row);
            if (text == _shown && (text.Length == 0 || alive)) { Place(); return true; }
            if (_game is not { } game) return false; // not there yet: try again next frame
            if (!alive)
            {
                _row = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
                game.AddChild(_row);
            }
            foreach (var child in _row!.GetChildren()) { _row.RemoveChild(child); child.QueueFree(); }
            _chips.Clear();
            foreach (var (power, amount) in powers) Add(power, amount.ToString(), pending: false);
            foreach (var (power, amount) in coming) Add(power, amount.ToString("+0;-0"), pending: true);
            _shown = text;
            Place();
            DuelBridge.Log($"duel powers on {(creature == DuelBridge.Local ? "me" : "opponent")}: {(text.Length == 0 ? "none" : text)}");
            return true;
        }

        private static NPowerContainer? Find(Node parent) =>
            parent as NPowerContainer ?? parent.GetChildren().Select(Find).FirstOrDefault(found => found != null);

        private void Add(string power, string amount, bool pending)
        {
            var chip = Chip(power, amount, out _iconWidth);
            if (pending) chip.Modulate = new Color(1, 1, 1, 0.55f); // faded until the turn resolves
            _row!.AddChild(chip);
            _chips.Add((chip, Key(power), pending));
        }

        /// <summary>A replaced game icon's chip takes its place; the rest carry on after the game's last icon.</summary>
        private void Place()
        {
            if (_chips.Count == 0 || _row == null || !GodotObject.IsInstanceValid(_row) || _row.GetParent() is not NPowerContainer game) return;
            var icons = game.GetChildren().OfType<NPower>().Where(i => !i.IsQueuedForDeletion()).ToList();
            // An icon still waiting for the turn to resolve is hidden at the end of the row: ours may use its place.
            int next = icons.FindLastIndex(i => i.Visible || Replaces(i.Model)) + 1;
            float width = icons.Count > 0 ? icons[0].Size.X : _iconWidth;
            foreach (var (chip, key, pending) in _chips)
            {
                if (!pending && icons.FirstOrDefault(i => Replaces(i.Model) && Key(i.Model.Id.Entry) == key) is { } old)
                    chip.Position = old.Position;
                else
                {
                    var (column, row) = DuelReadout.RowSlot(next++, width, game.Size.X, icons.Count);
                    chip.Position = new Vector2(column * width, row * width);
                }
            }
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

        /// <summary>One icon, made from the game's own power icon so that both look alike.</summary>
        private static Control Chip(string power, string amount, out float width)
        {
            var (icon, title) = Look(power);
            var game = PreloadManager.Cache.GetScene(SceneHelper.GetScenePath("combat/power")).Instantiate<Control>();
            var picture = game.GetNode<TextureRect>("%Icon");
            var number = game.GetNode<MegaLabel>("%AmountLabel");
            width = Math.Max(game.Size.X, game.CustomMinimumSize.X);
            // Nothing here may take the mouse: the row sits by the fighter and would block targeting. So no hover text either.
            var chip = new Control { Size = new Vector2(width, width), MouseFilter = Control.MouseFilterEnum.Ignore };
            foreach (var part in new Control[] { picture, number })
            {
                part.Owner = null;
                part.GetParent().RemoveChild(part);
                part.MouseFilter = Control.MouseFilterEnum.Ignore;
                chip.AddChild(part);
            }
            game.Free();
            picture.Texture = icon;
            // A power with no picture in the game is named instead.
            number.Text = icon == null ? $"{title} {amount}" : amount;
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
