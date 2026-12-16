using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Tryb lokalnego sterowania oraz Steam Remote Play Together wybierany w Menu Głównym (MainMenuController).
/// </summary>
public enum CoopInputMode
{
    SharedKeyboard,
    KeyboardAndGamepad,
    TwoGamepads,
    SteamRemotePlayAuto
}

/// <summary>
/// Tryb sesji sieciowej (lokalny co-op, Steam Remote Play Together, Steam Online P2P/NGO lub LAN).
/// </summary>
public enum CoopNetworkMode
{
    Local,
    LanHost,
    LanClient,
    SteamRemotePlayTogether,
    SteamOnlineHost,
    SteamOnlineClient
}

/// <summary>
/// Interfejs-furtka (architecture hook) pod przyszłą integrację sieciowego co-opa (Unity Netcode for GameObjects,
/// SteamNetworkingSockets, Mirror lub FishNet).
///
/// JAK EDYTOWAĆ W PRZYSZŁOŚCI:
/// - Zaimplementuj ten interfejs w adapterze sieciowym i przypisz go do CoopSessionConfig.RegisteredNetworkTransport.
/// - MainMenuController, CoopNet i systemy rozgrywki automatycznie zaczną przesyłać ramki wejścia oraz zdarzenia!
/// </summary>
public interface ICoopNetworkTransport
{
    bool IsConnected { get; }
    string StatusMessage { get; }
    bool StartLanHost(ushort port);
    bool JoinLanHost(string ipAddress, ushort port);
    bool StartSteamLobbyHost(int maxPlayers);
    bool JoinSteamLobby(ulong lobbyId);
    void SendInputFrame(CoopPlayerInputFrame frame);
    void SendNetEvent(CoopNetEvent netEvent);
    void Disconnect();
}

/// <summary>
/// Przechowuje aktywną konfigurację sesji co-op (tryb sterowania, Steam Remote Play Together z Hot-Plugiem padów,
/// zamiana ról P1/P2, parametry Steam/LAN) i aplikuje ją bezpośrednio do Player1 i Player2 na scenie.
///
/// JAK DZIAŁA:
/// - Zapisuje wybrany tryb w PlayerPrefs, aby gra pamiętała preferencje graczy między uruchomieniami.
/// - Tryb 'SteamRemotePlayAuto' automatycznie dostosowuje sterowanie na żywo do liczby podłączonych padów:
///   * 0 padów  -> P1 WASD + P2 Strzałki (wspólna klawiatura przez Remote Play)
///   * 1 pad    -> P1 Klawiatura (Host) + P2 Pad #1 (Gość Remote Play — lub zamienione!)
///   * 2+ pady  -> P1 Pad #1 (Host) + P2 Pad #2 (Gość Remote Play)
/// - W trybie prawdziwego Online (SteamOnlineHost / SteamOnlineClient) respektuje własność graczy z CoopNet.IsLocalPlayer().
/// </summary>
public static class CoopSessionConfig
{
    private const string PrefInputMode = "Coop_InputMode";
    private const string PrefSwapKeyPad = "Coop_SwapKeyPad";
    private const string PrefAutoHotPlug = "Coop_AutoHotPlug";
    private const string PrefLanIp = "Coop_LanIp";
    private const string PrefLanPort = "Coop_LanPort";

    private static bool _loaded;

    public static CoopInputMode InputMode { get; set; } = CoopInputMode.SteamRemotePlayAuto;
    public static bool SwapKeyboardAndGamepad { get; set; } = false;
    public static bool AutoBindGamepadOnHotPlug { get; set; } = true;

    // Furtka sieciowa (Steam Remote Play Together / Steam Online / LAN Co-op)
    public static CoopNetworkMode NetworkMode { get; set; } = CoopNetworkMode.Local;
    public static string LanIpAddress { get; set; } = "127.0.0.1";
    public static ushort LanPort { get; set; } = 7777;
    public static ICoopNetworkTransport RegisteredNetworkTransport { get; set; }

    public static void LoadSavedSettings()
    {
        if (_loaded) return;
        _loaded = true;

        if (PlayerPrefs.HasKey(PrefInputMode))
        {
            InputMode = (CoopInputMode)Mathf.Clamp(PlayerPrefs.GetInt(PrefInputMode, (int)CoopInputMode.SteamRemotePlayAuto), 0, 3);
        }

        SwapKeyboardAndGamepad = PlayerPrefs.GetInt(PrefSwapKeyPad, 0) == 1;
        AutoBindGamepadOnHotPlug = PlayerPrefs.GetInt(PrefAutoHotPlug, 1) == 1;
        LanIpAddress = PlayerPrefs.GetString(PrefLanIp, "127.0.0.1");
        LanPort = (ushort)Mathf.Clamp(PlayerPrefs.GetInt(PrefLanPort, 7777), 1024, 65535);
    }

    public static void SaveSettings()
    {
        PlayerPrefs.SetInt(PrefInputMode, (int)InputMode);
        PlayerPrefs.SetInt(PrefSwapKeyPad, SwapKeyboardAndGamepad ? 1 : 0);
        PlayerPrefs.SetInt(PrefAutoHotPlug, AutoBindGamepadOnHotPlug ? 1 : 0);
        PlayerPrefs.SetString(PrefLanIp, string.IsNullOrWhiteSpace(LanIpAddress) ? "127.0.0.1" : LanIpAddress.Trim());
        PlayerPrefs.SetInt(PrefLanPort, LanPort);
        PlayerPrefs.Save();
    }

    /// <summary>
    /// Konfiguruje komponenty PlayerController (Player1 i Player2) zgodnie z wybranym trybem sterowania i siecią.
    /// </summary>
    public static void ApplyToScenePlayers()
    {
        PlayerController[] players = Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        int padCount = Gamepad.all.Count;

        for (int i = 0; i < players.Length; i++)
        {
            PlayerController pc = players[i];
            if (pc == null) continue;

            bool isP1 = pc.PlayerNumber == 1 || pc.gameObject.name == "Player1";

            // W pełnym trybie Online (Klient-Serwer / Steam P2P) lokalny sprzęt steruje WYŁĄCZNIE własną postacią!
            if (CoopNet.IsOnlineClientServerSession)
            {
                bool ownedLocally = CoopNet.IsLocalPlayer(isP1 ? 1 : 2);
                if (!ownedLocally)
                {
                    pc.ApplyInputProfile(useKeyboard: false, PlayerController.GamepadAssignmentMode.Disabled, 0);
                }
                else
                {
                    pc.ApplyInputProfile(
                        useKeyboard: true,
                        padCount > 0 ? PlayerController.GamepadAssignmentMode.FixedIndex : PlayerController.GamepadAssignmentMode.Disabled,
                        0);
                }
                continue;
            }

            switch (InputMode)
            {
                case CoopInputMode.SharedKeyboard:
                    pc.ApplyInputProfile(useKeyboard: true, PlayerController.GamepadAssignmentMode.Disabled, 0);
                    break;

                case CoopInputMode.KeyboardAndGamepad:
                    if (!SwapKeyboardAndGamepad)
                    {
                        if (isP1) pc.ApplyInputProfile(useKeyboard: true, PlayerController.GamepadAssignmentMode.Disabled, 0);
                        else pc.ApplyInputProfile(useKeyboard: false, PlayerController.GamepadAssignmentMode.FixedIndex, 0);
                    }
                    else
                    {
                        if (isP1) pc.ApplyInputProfile(useKeyboard: false, PlayerController.GamepadAssignmentMode.FixedIndex, 0);
                        else pc.ApplyInputProfile(useKeyboard: true, PlayerController.GamepadAssignmentMode.Disabled, 0);
                    }
                    break;

                case CoopInputMode.TwoGamepads:
                    pc.ApplyInputProfile(useKeyboard: false, PlayerController.GamepadAssignmentMode.FixedIndex, isP1 ? 0 : 1);
                    break;

                case CoopInputMode.SteamRemotePlayAuto:
                    // Inteligentny profil pod Steam Remote Play Together — automatycznie dopasowuje się do liczby padów!
                    if (padCount >= 2)
                    {
                        // Host na Pad #1 (+ zapasowa klawiatura dla wygody), Gość na Pad #2
                        if (isP1) pc.ApplyInputProfile(useKeyboard: true, PlayerController.GamepadAssignmentMode.FixedIndex, 0);
                        else pc.ApplyInputProfile(useKeyboard: false, PlayerController.GamepadAssignmentMode.FixedIndex, 1);
                    }
                    else if (padCount == 1)
                    {
                        // Host na klawiaturze, Gość Remote Play na jedynym padzie (lub zamienione przyciskiem Swap)
                        if (!SwapKeyboardAndGamepad)
                        {
                            if (isP1) pc.ApplyInputProfile(useKeyboard: true, PlayerController.GamepadAssignmentMode.Disabled, 0);
                            else pc.ApplyInputProfile(useKeyboard: true, PlayerController.GamepadAssignmentMode.FixedIndex, 0);
                        }
                        else
                        {
                            if (isP1) pc.ApplyInputProfile(useKeyboard: true, PlayerController.GamepadAssignmentMode.FixedIndex, 0);
                            else pc.ApplyInputProfile(useKeyboard: true, PlayerController.GamepadAssignmentMode.Disabled, 0);
                        }
                    }
                    else
                    {
                        // 0 padów: bezproblemowa dzielona klawiatura WASD + Strzałki
                        pc.ApplyInputProfile(useKeyboard: true, PlayerController.GamepadAssignmentMode.Disabled, 0);
                    }
                    break;
            }
        }
    }

    public static string GetReadableControlSummary()
    {
        int pads = Gamepad.all.Count;
        switch (InputMode)
        {
            case CoopInputMode.SharedKeyboard:
                return L.Get("ctrl.shared_kb");
            case CoopInputMode.KeyboardAndGamepad:
                return !SwapKeyboardAndGamepad
                    ? L.Get("ctrl.kb_pad_normal")
                    : L.Get("ctrl.kb_pad_swap");
            case CoopInputMode.TwoGamepads:
                return L.Get("ctrl.two_pads");
            case CoopInputMode.SteamRemotePlayAuto:
                if (pads >= 2) return L.Get("ctrl.rpt_2pads");
                if (pads == 1) return !SwapKeyboardAndGamepad
                    ? L.Get("ctrl.rpt_1pad_normal")
                    : L.Get("ctrl.rpt_1pad_swap");
                return L.Get("ctrl.rpt_0pads");
            default:
                return string.Empty;
        }
    }
}
