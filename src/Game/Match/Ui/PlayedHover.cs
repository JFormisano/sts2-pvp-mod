using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// What the selected line of the played list stands for: the game's own card in the opponent's version with its keyword
/// tips, or a potion's tip beside its line. Its node is above the relics, unlike the tablet.
/// </summary>
internal sealed class PlayedHover
{
    // From the right edge of a 1920 wide screen: the card stays put even when the tablet slides down.
    private const float CardFromRight = 1920 - 1464, CardTop = 88, CardWide = 266;
    private const float TipFromRight = 1920 - 1236, TipTop = 104, TipWide = 222;

    private readonly Control _root = GameUi.Full();
    private NCard? _card;
    /// <summary>The tips' owner: a new one each time, so the game's hooks on it go when it does.</summary>
    private Control? _owner;

    public void AddTo(NGlobalUi ui)
    {
        ui.AddChild(_root);
        // The relics and the version text are drawn after the screens in this UI, so sitting under the screens would put
        // the card under them too. Over a screen is no worry: the tablet drops its selection as soon as one covers it.
        Node[] below = { ui.RelicInventory, ui.DebugInfo };
        ui.MoveChild(_root, below.Max(node =>
        {
            while (node.GetParent() != ui) node = node.GetParent();
            return node.GetIndex();
        }) + 1);
    }

    public void Show(PlayedLine line, float tabletLeft, float lineTop)
    {
        try
        {
            if (!GodotObject.IsInstanceValid(_root) || !_root.IsInsideTree()) return;
            float screen = _root.GetViewportRect().Size.X;
            if (line.Potion)
            {
                if (ModelDb.AllPotions.FirstOrDefault(m => m.Id.Entry == line.Play.Label) is { } potion)
                    Tips(potion.HoverTips, new Vector2(tabletLeft - TipWide - 6, lineTop));
                return;
            }
            if (Card(line) is not { } model || NCard.Create(model) is not { } card) return;
            _card = card;
            float scale = CardWide / NCard.defaultSize.X;
            card.Scale = Vector2.One * scale;
            card.Position = new Vector2(screen - CardFromRight, CardTop) + NCard.defaultSize * scale / 2; // a card sits on its middle
            _root.AddChild(card);
            card.UpdateVisuals(PileType.None, CardPreviewMode.Normal);
            Tips(model.HoverTips, new Vector2(screen - TipFromRight, TipTop));
        }
        catch (Exception e) { ModEntry.Log.Error("[duel] played card: " + e); }
    }

    public void Clear()
    {
        if (_owner != null && GodotObject.IsInstanceValid(_owner)) { NHoverTipSet.Remove(_owner); _owner.QueueFree(); }
        _owner = null;
        _card?.QueueFreeSafely(); // cards are pooled: this hands it back
        _card = null;
    }

    public void Free()
    {
        if (!GodotObject.IsInstanceValid(_root)) return;
        Clear();
        _root.QueueFree();
    }

    private static CardModel? Card(PlayedLine line)
    {
        var id = line.Play.CardId;
        var card = id == null ? null : ModelDb.AllCards.FirstOrDefault(c => c.Id.Entry == id)?.ToMutable();
        if (card == null || !line.Upgraded || !card.IsUpgradable) return card;
        card.UpgradeInternal();
        card.FinalizeUpgradeInternal();
        return card;
    }

    /// <summary>The keyword tips only: a tip that is itself a card has nowhere to go here.</summary>
    private void Tips(IEnumerable<IHoverTip> tips, Vector2 at)
    {
        var words = tips.OfType<HoverTip>().Cast<IHoverTip>().ToList();
        if (words.Count == 0) return;
        _owner = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.AddChild(_owner);
        if (NHoverTipSet.CreateAndShow(_owner, words) is not { } set) return;
        var column = set.GetNode<Control>("textHoverTipContainer");
        foreach (var tip in column.GetChildren().OfType<Control>())
        {
            tip.CustomMinimumSize = new Vector2(TipWide, 0);
            tip.Size = new Vector2(TipWide, 0);
        }
        column.Size = new Vector2(TipWide, column.Size.Y);
        // Should the game's tip refuse to be that narrow, shrink it as a whole instead.
        float wide = column.GetChildren().OfType<Control>().Max(c => c.Size.X);
        if (wide > TipWide + 8) column.Scale = Vector2.One * (TipWide / wide);
        column.GlobalPosition = at;
    }
}
