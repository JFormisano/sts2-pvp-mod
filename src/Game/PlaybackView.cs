using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// Plays a resolved turn out on screen (<see cref="DuelPlayback"/>) before the board jumps to the result: block, self powers,
/// then the attacks, with the opponent's cards shown and a Skip button. It only moves what is drawn (<see cref="HeldDisplay"/>)
/// and plays animations; no hook runs and nothing about the duel changes.
/// STS2PVP_PLAYBACK = full, fast or off; test drivers get fast unless it is set.
/// </summary>
internal static class PlaybackView
{
    /// <summary>A turn longer than this jumps to the result, so neither player can be kept waiting.</summary>
    private const double LongestSeconds = 30;
    private const double PhaseGap = 0.5;

    private static double Pace => System.Environment.GetEnvironmentVariable("STS2PVP_PLAYBACK")?.ToLowerInvariant() switch
    {
        "off" => 0,
        "fast" => 0.05,
        "full" => 1,
        _ => Autoplay.Enabled || MatchAutoplay.Enabled ? 0.05 : 1,
    };

    /// <summary>Returns once the turn has been watched or skipped. A failure only costs the animation.</summary>
    public static async Task PlayAsync(IAdapterSession s)
    {
        Run? run = null;
        try
        {
            double pace = Pace;
            if (pace <= 0 || DuelPlayback.For(s.LastResult!, s.State, DuelBridge.Me) is not { } playback) return;
            if (playback.Phases.Count == 0 && playback.Dead.Count == 0) return;
            if (NCombatRoom.Instance?.Ui is not { } ui || DuelBridge.Local == null || DuelBridge.Opponent == null) return;
            // The game's "Enemy Turn" banner can still be fading; only the playback's banners belong on screen.
            foreach (var banner in NCombatRoom.Instance.GetChildren().OfType<NEnemyTurnBanner>()) banner.Visible = false;
            run = new Run(s, pace, ui);
            await run.PlayAsync(playback);
        }
        catch (Exception e)
        {
            ModEntry.Log.Error("[duel] playback: " + e);
            if (Autoplay.Enabled) Autoplay.NoteFault("playback: " + e.Message);
        }
        finally { run?.Close(); }
    }

    private sealed class Run
    {
        private readonly IAdapterSession _s;
        private readonly double _pace;
        private readonly Control _root = GameUi.Full();
        private readonly Label _banner;
        private readonly ulong _started = Time.GetTicksMsec();
        private Control? _shown;
        private bool _skipped;

        public Run(IAdapterSession s, double pace, Node ui)
        {
            _s = s; _pace = pace;
            _banner = GameUi.TextAt(_root, 0, 250, 1920, "", 96, bold: true, color: GameUi.Gold);
            var skip = GameUi.TealButton("Skip", () => _skipped = true);
            GameUi.OnScreen(_root, skip, 1560, 780, 200, 70);
            ui.AddChild(_root);
            if (GameUi.UsingController) skip.CallDeferred(Control.MethodName.GrabFocus);
        }

        public void Close()
        {
            if (!GodotObject.IsInstanceValid(_root)) return;
            Show(null);
            _root.QueueFree();
        }

        private bool Stopped => _skipped || DuelBridge.Aborted || DuelBridge.Session != _s || !GodotObject.IsInstanceValid(_root)
            || Time.GetTicksMsec() - _started > LongestSeconds * 1000;

        private async Task WaitAsync(double seconds)
        {
            var until = Time.GetTicksMsec() + (ulong)(seconds * _pace * 1000);
            do await Task.Delay(20);
            while (!Stopped && Time.GetTicksMsec() < until);
        }

        private Fighter Mine(DuelState state) => state[DuelBridge.Me];
        private Fighter Theirs(DuelState state) => state[1 - DuelBridge.Me];
        private static Creature Of(int player) => player == DuelBridge.Me ? DuelBridge.Local! : DuelBridge.Opponent!;

        private void Draw(DuelState board)
        {
            HeldDisplay.ShowPlayback(Mine(board), Theirs(board));
            ReadoutDisplay.Update(_s);
        }

        public async Task PlayAsync(DuelPlayback playback)
        {
            DuelBridge.Log("playback: " + string.Join(", ", playback.Phases.Select(p => $"{p.Stage} {p.Beats.Count}")));
            Draw(playback.Start);
            foreach (var phase in playback.Phases)
            {
                if (Stopped) break;
                _banner.Text = phase.Stage switch { Phase.Block => "Block", Phase.SelfPower => "Powers", _ => "Attack" };
                if (Autoplay.Enabled)
                {
                    Autoplay.Shot($"turn{_s.Turn}-{phase.Stage}-banner", 0.3);
                    Autoplay.Shot($"turn{_s.Turn}-{phase.Stage}-step", 0.9);
                }
                await WaitAsync(0.6);
                _banner.Text = "";
                // Long chains go faster.
                double step = Math.Clamp(6.0 / phase.Beats.Count, 0.12, 0.6);
                foreach (var beat in phase.Beats)
                {
                    if (Stopped) break;
                    foreach (var cue in beat.Cues) Act(phase.Stage, cue, beat);
                    foreach (var e in beat.Events) Effect(e, beat.After);
                    Draw(beat.After);
                    await WaitAsync(step);
                }
                Show(null);
                await WaitAsync(PhaseGap);
            }
            // Before a tiebreaker the fight goes on, so nobody falls.
            if (!Stopped && playback.Dead.Count > 0 && _s is not NetDuelSession { TiebreakerPending: true }) await FallAsync(playback);
            DuelBridge.Log(_skipped ? "playback skipped" : "playback done");
        }

        private async Task FallAsync(DuelPlayback playback)
        {
            Draw(_s.State); // Doom, sudden death and the rest of the turn's end are not shown: only what they leave
            foreach (var player in playback.Dead)
            {
                var creature = Of(player);
                if (NCombatRoom.Instance?.GetCreatureNode(creature) is not { } node) continue;
                if (playback.Doomed.Contains(player) && HarmonyLib.AccessTools.Method(typeof(DoomPower), "PlayVfx")?.Invoke(null, new object[] { creature }) is Task doom)
                {
                    await doom;
                    if (!creature.IsPlayer) continue; // Doom takes a monster's body with it
                }
                if (creature.Player is { } body) SfxCmd.PlayDeath(body);
                node.SetAnimationTrigger("Dead");
            }
            await WaitAsync(1.5);
        }

        private void Act(Phase stage, PlayCue cue, PlaybackBeat beat)
        {
            var creature = Of(cue.Player);
            bool hits = beat.Events.Any(e => e.Player != cue.Player && e.Kind is EventKind.DamageBlocked or EventKind.DamageToHp or EventKind.DamageToOsty);
            // The opponent is drawn by a monster's animator, which has no power-up pose.
            Animate(creature, hits ? "Attack" : stage == Phase.SelfPower && creature.IsPlayer ? "PowerUp" : "Cast");
            if (cue.Player != DuelBridge.Me && DuelPlayback.IsPlayed(cue.Play)) Show(cue.Play);
        }

        private static void Animate(Creature creature, string trigger) => TaskHelper.RunSafely(CreatureCmd.TriggerAnim(creature, trigger, 0f));

        private void Effect(DuelEvent e, DuelState after)
        {
            if (e.Player < 0 || e.Amount <= 0) return;
            var creature = Of(e.Player);
            var vfx = creature.GetVfxContainer();
            switch (e.Kind)
            {
                case EventKind.GainBlock:
                    SfxCmd.Play("event:/sfx/block_gain");
                    VfxCmd.PlayOnCreatureCenter(creature, "vfx/vfx_block");
                    break;
                case EventKind.Heal:
                    SfxCmd.Play("event:/sfx/heal");
                    VfxCmd.PlayOnCreatureCenter(creature, "vfx/vfx_cross_heal");
                    break;
                case EventKind.DamageBlocked:
                    SfxCmd.Play(after[e.Player].Block > 0 ? "event:/sfx/block_hit" : "event:/sfx/block_break");
                    Add(vfx, NBlockSparkVfx.Create(creature));
                    Add(vfx, NDamageBlockedVfx.Create(creature));
                    break;
                case EventKind.DamageToHp or EventKind.LoseHp:
                    Add(vfx, NDamageNumVfx.Create(creature, e.Amount, requireInteractable: false));
                    Add(vfx, NHitSparkVfx.Create(creature, requireInteractable: false));
                    Animate(creature, "Hit");
                    break;
                case EventKind.DamageToOsty:
                    var osty = e.Player == DuelBridge.Me ? DuelBridge.Local!.Player?.Osty : OpponentLook.Osty;
                    if (osty == null) break;
                    Add(vfx, NDamageNumVfx.Create(osty, e.Amount, requireInteractable: false));
                    Animate(osty, "Hit");
                    break;
                case EventKind.OstySummoned when e.Player != DuelBridge.Me:
                    OpponentLook.ShowOsty(after[e.Player]);
                    break;
            }
        }

        private static void Add(Node? parent, Node? child)
        {
            if (child == null) return;
            if (parent != null) parent.AddChildSafely(child);
            else child.QueueFree();
        }

        /// <summary>The opponent's card or potion in the middle of the screen, in place of the last one; null takes it away.</summary>
        private void Show(Play? play)
        {
            if (_shown != null && GodotObject.IsInstanceValid(_shown)) _shown.QueueFreeSafely();
            _shown = null;
            if (play?.CardId is not { } id) return;
            if (play.Has(PlayTraits.Potion))
            {
                if (ModelDb.AllPotions.FirstOrDefault(p => p.Id.Entry == id) is not { } potion) return;
                var box = new VBoxContainer { Position = new Vector2(960, 380), MouseFilter = Control.MouseFilterEnum.Ignore };
                box.AddChild(new TextureRect
                {
                    Texture = potion.Image, CustomMinimumSize = new Vector2(160, 160), MouseFilter = Control.MouseFilterEnum.Ignore,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                });
                box.AddChild(GameUi.Text(potion.Title.GetFormattedText(), 34, bold: true));
                _root.AddChild(box);
                _shown = box;
                return;
            }
            if (ModelDb.AllCards.FirstOrDefault(c => c.Id.Entry == id) is not { } model) return;
            var card = model.ToMutable();
            if (play.Has(PlayTraits.Upgraded))
            {
                card.UpgradeInternal();
                card.FinalizeUpgradeInternal();
            }
            if (NCard.Create(card) is not { } node) return;
            _root.AddChild(node);
            node.UpdateVisuals(PileType.None, CardPreviewMode.Normal);
            node.MouseFilter = Control.MouseFilterEnum.Ignore;
            node.Position = new Vector2(1060, 500); // a card is placed by its middle
            node.Scale = Vector2.One * 0.8f;
            _shown = node;
        }
    }
}
