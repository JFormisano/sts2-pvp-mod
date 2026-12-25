using Godot;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

internal sealed partial class PlayedTablet
{
    /// <summary>One line: its highlight, and the flask that marks a potion.</summary>
    private sealed class PlayedRow : Control
    {
        public PlayedLine Line { get; }
        private bool _selected;

        public PlayedRow(PlayedLine line)
        {
            Line = line;
            Draw += DrawRow;
        }

        public bool Selected
        {
            set { _selected = value; QueueRedraw(); }
        }

        private void DrawRow()
        {
            if (_selected)
            {
                var box = new Rect2(1, 1, Size.X - 2, Size.Y - 2);
                DrawRect(box, new Color("41616F"));
                DrawRect(box, GameUi.Gold, filled: false, width: 2);
            }
            if (!Line.Potion) return;
            Vector2[] flask = { new(11, 9), new(17, 9), new(17, 15), new(22, 25), new(20, 27), new(8, 27), new(6, 25), new(11, 15) };
            DrawColoredPolygon(flask, GameUi.Gold);
            DrawLine(new Vector2(9, 8), new Vector2(19, 8), GameUi.Gold, 2);
        }
    }
}
