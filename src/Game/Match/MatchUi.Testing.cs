using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.Game;

/// <summary>What the old test scripts drive: a match started from the environment, and presses on a popup.</summary>
internal static partial class MatchUi
{
    /// <summary>TEST: STS2PVP_MATCH=host or join:&lt;ip&gt;, with optional STS2PVP_CHARACTER, STS2PVP_SEED and (host) STS2PVP_MODE=duel. Readies up by itself.</summary>
    public static void StartFromEnvironment()
    {
        var setting = MatchFlow.Setting!;
        bool join = setting.StartsWith("join:");
        if (!join && setting != "host") { MatchFlow.Log($"STS2PVP_MATCH={setting} not understood: use host or join:<ip>"); return; }
        var wanted = System.Environment.GetEnvironmentVariable("STS2PVP_CHARACTER");
        var characters = PortraitRow.Characters;
        PortraitRow.Picked = PortraitRow.ById(wanted);
        _ = ConnectSoonAsync(join ? setting[5..] : null, System.Environment.GetEnvironmentVariable("STS2PVP_SEED"), autoReady: true);
    }

    private static async Task ConnectSoonAsync(string? address, string? seed, bool autoReady)
    {
        try { await OpenPagesAndConnectAsync(address, seed, autoReady); }
        catch (Exception e) { ModEntry.Log.Error("[match] test start: " + e); }
    }

    private static async Task OpenPagesAndConnectAsync(string? address, string? seed, bool autoReady)
    {
        await Task.Delay(4000); // the menu is still fading in
        MatchAutoplay.Shot("menu");
        MenuScreens.Show(MenuScreens.Page.Pvp);
        await Task.Delay(1000);
        MatchAutoplay.Shot("pvp");
        var mode = System.Environment.GetEnvironmentVariable("STS2PVP_MODE") == "duel" ? MatchMode.CustomDuel : MatchMode.Full;
        if (address == null)
        {
            MenuScreens.Show(MenuScreens.Page.HostMode);
            await Task.Delay(1000);
            MatchAutoplay.Shot("mode");
            MenuScreens.ShowHost(mode);
        }
        else MenuScreens.Show(MenuScreens.Page.Join);
        await Task.Delay(1000);
        MatchAutoplay.Shot("setup");
        Connect(address, seed, autoReady, mode);
        await Task.Delay(1500);
        MatchAutoplay.Shot("lobby");
        if (LobbyCheck.Enabled && address == null) await LobbyCheck.Alone();
    }

    /// <summary>For the test driver: press the open popup's button.</summary>
    public static bool PressPrimary()
    {
        if (_popup?.Primary is not { } button) return false;
        button.EmitSignal(NClickableControl.SignalName.Released, button);
        return true;
    }

    /// <summary>For the test driver: press the open popup's red button.</summary>
    public static bool PressRed()
    {
        if (_popup?.Red is not { } button) return false;
        button.EmitSignal(NClickableControl.SignalName.Released, button);
        return true;
    }
}
