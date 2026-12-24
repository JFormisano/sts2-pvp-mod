using Godot;
using Sts2Pvp.NetLink.Transport;

namespace Sts2Pvp.Game;

/// <summary>
/// "Friends hosting now" on the Join screen. It asks Steam again every two seconds while the screen is up, and rebuilds
/// the rows only when the answer changes, so a controller's focus stays put.
/// </summary>
internal static class FriendList
{
    private const double RefreshSeconds = 2;

    /// <param name="fallback">Takes the focus when the focused row goes and no other row is left.</param>
    public static void Add(Control content, Control fallback)
    {
        var heading = GameUi.Text("Friends hosting now", GameUi.ButtonSize, bold: true, centered: false);
        GameUi.OnScreen(content, heading, 530, 252, 860, 40);

        var none = GameUi.Full();
        content.AddChild(none);
        GameUi.OnScreen(none, GameUi.Text("None of your friends are hosting.", GameUi.ButtonSize, bold: true), 560, 390, 800, 40);
        GameUi.OnScreen(none, GameUi.Text("Ask a friend to host. They show up here,\nor you can accept their Steam invite."), 560, 440, 800, 70);

        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true,
        };
        GameUi.OnScreen(content, scroll, 530, 300, 860, 292); // three rows; more scroll
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 14);
        scroll.AddChild(rows);

        string? shown = null;
        var pictures = new Dictionary<ulong, Texture2D>(); // a picture is made once, not every two seconds
        Texture2D? Picture(ulong id)
        {
            if (pictures.TryGetValue(id, out var picture)) return picture;
            if ((picture = SteamInvites.Picture(id)) != null) pictures[id] = picture;
            return picture;
        }
        List<ulong> listed = new();
        void Refresh()
        {
            if (!content.IsVisibleInTree()) return;
            try
            {
                var friends = SteamInvites.HostingFriends().Select(f => (Friend: f, Picture: Picture(f.Id))).ToList();
                var now = string.Join("\n", friends.Select(f => $"{f.Friend.Id} {f.Picture != null} {f.Friend.Name}"));
                if (now == shown) return;
                shown = now;
                MatchFlow.Log($"friends hosting: {friends.Count}");

                var focused = rows.GetViewport().GuiGetFocusOwner();
                ulong? had = focused != null && rows.IsAncestorOf(focused) ? (ulong)focused.GetMeta("friend") : null;
                ulong? keep = had == null ? null
                    : FriendHosts.Refocus(listed, had.Value, friends.Select(f => f.Friend.Id).ToList());
                listed = friends.Select(f => f.Friend.Id).ToList();
                heading.Visible = scroll.Visible = friends.Count > 0; // before focusing: a hidden button can't take it
                none.Visible = friends.Count == 0;
                foreach (var old in rows.GetChildren()) { rows.RemoveChild(old); old.QueueFree(); }
                foreach (var (friend, picture) in friends)
                {
                    var join = Row(rows, friend, picture);
                    if (keep == friend.Id) join.GrabFocus();
                }
                if (had != null && keep == null) fallback.GrabFocus();
            }
            catch (Exception e) { ModEntry.Log.Error("[match] friend list: " + e); }
        }

        heading.Visible = scroll.Visible = none.Visible = false;
        var timer = new Godot.Timer { WaitTime = RefreshSeconds, Autostart = true };
        timer.Timeout += Refresh;
        content.AddChild(timer);
        content.VisibilityChanged += () => Callable.From(Refresh).CallDeferred();
    }

    /// <summary>One friend; returns the row's Join button.</summary>
    private static Button Row(Container rows, HostingFriend friend, Texture2D? picture)
    {
        var row = GameUi.RoundBox(GameUi.DarkBox, 6);
        row.CustomMinimumSize = new Vector2(860, 88);
        rows.AddChild(row);
        if (picture == null) GameUi.Place(row, GameUi.RoundBox(GameUi.Quiet, 28), 20, 16, 56, 56);
        else
        {
            var image = new TextureRect
            {
                Texture = picture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            GameUi.Place(row, image, 20, 16, 56, 56);
        }
        var name = GameUi.Text(friend.Name, GameUi.ButtonSize, bold: true, centered: false);
        name.ClipText = true;
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        GameUi.Place(row, name, 96, 8, 480, 40);
        GameUi.Place(row, GameUi.Text("Waiting for an opponent", GameUi.SmallSize, color: GameUi.Quiet, centered: false), 96, 46, 480, 30);
        var join = GameUi.TealButton("Join", () => MatchUi.JoinSteam(friend.Name, friend.Id));
        join.SetMeta("friend", friend.Id);
        GameUi.Place(row, join, 600, 14, 240, 60);
        return join;
    }
}
