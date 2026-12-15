using UnityEngine;

/// <summary>
/// Tryb lokalnego sterowania wybierany w Menu Głównym (MainMenuController).
/// </summary>
public enum CoopInputMode
{
    SharedKeyboard,
    KeyboardAndGamepad,
    TwoGamepads
}

/// <summary>
/// Tryb sesji (lokalny co-op lub furtka pod przyszły multiplayer LAN / Online).
/// </summary>
public enum CoopNetworkMode
{
    Local,
    LanHost,
    LanClient
}

/// <summary>
/// Interfejs-furtka (architecture hook) pod przyszłą integrację sieciowego co-opa (np. Unity Netcode for GameObjects, Mirror lub FishNet po LAN).
///
/// JAK EDYTOWAĆ W PRZYSZŁOŚCI:
/// - Zaimplementuj ten interfejs w skrypcie sieciowym i przypisz go do CoopSessionConfig.RegisteredNetworkTransport.
/// - MainMenuController automatycznie wywoła StartLanHost / JoinLanHost bez konieczności przepisywania UI!
/// </summary>
public interface ICoopNetworkTransport
{
    bool IsConnected { get; }
    string StatusMessage { get; }
    bool StartLanHost(ushort port);
    bool JoinLanHost(string ipAddress, ushort port);
    void Disconnect();
}

/// <summary>
/// Przechowuje aktywną konfigurację sesji co-op (wybrany tryb sterowania, zamiana ról P1/P2, parametry LAN)
/// i aplikuje ją bezpośrednio do Player1 i Player2 na scenie.
///
/// JAK DZIAŁA:
/// - Zapisuje wybrany tryb w PlayerPrefs, aby gra pamiętała preferencje graczy między uruchomieniami.
/// - Metoda ApplyToScenePlayers() wyszukuje PlayerController na scenie i wywołuje ApplyInputProfile(...).
///
/// JAK EDYTOWAĆ:
/// - Aby zmienić domyślny tryb przy pierwszym uruchomieniu gry, zmień wartość początkową 'InputMode'.
/// - Aby podpiąć prawdziwy transport LAN, przypisz swój adapter do 'RegisteredNetworkTransport'.
/// </summary>
public static class CoopSessionConfig
{
    private const string PrefInputMode = "Coop_InputMode";
    private const string PrefSwapKeyPad = "Coop_SwapKeyPad";
    private const string PrefLanIp = "Coop_LanIp";
    private const string PrefLanPort = "Coop_LanPort";

    private static bool _loaded;

    public static CoopInputMode InputMode { get; set; } = CoopInputMode.SharedKeyboard;
    public static bool SwapKeyboardAndGamepad { get; set; } = false;

    // Furtka sieciowa (LAN / Online Co-op)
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
            InputMode = (CoopInputMode)Mathf.Clamp(PlayerPrefs.GetInt(PrefInputMode, 0), 0, 2);
        }

        SwapKeyboardAndGamepad = PlayerPrefs.GetInt(PrefSwapKeyPad, 0) == 1;
        LanIpAddress = PlayerPrefs.GetString(PrefLanIp, "127.0.0.1");
        LanPort = (ushort)Mathf.Clamp(PlayerPrefs.GetInt(PrefLanPort, 7777), 1024, 65535);
    }

    public static void SaveSettings()
    {
        PlayerPrefs.SetInt(PrefInputMode, (int)InputMode);
        PlayerPrefs.SetInt(PrefSwapKeyPad, SwapKeyboardAndGamepad ? 1 : 0);
        PlayerPrefs.SetString(PrefLanIp, string.IsNullOrWhiteSpace(LanIpAddress) ? "127.0.0.1" : LanIpAddress.Trim());
        PlayerPrefs.SetInt(PrefLanPort, LanPort);
        PlayerPrefs.Save();
    }

    /// <summary>
    /// Konfiguruje komponenty PlayerController (Player1 i Player2) zgodnie z wybranym trybem sterowania.
    /// </summary>
    public static void ApplyToScenePlayers()
    {
        PlayerController[] players = Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        for (int i = 0; i < players.Length; i++)
        {
            PlayerController pc = players[i];
            if (pc == null) continue;

            bool isP1 = pc.PlayerNumber == 1 || pc.gameObject.name == "Player1";
            switch (InputMode)
            {
                case CoopInputMode.SharedKeyboard:
                    // Obaj gracze na jednej klawiaturze (WASD + Strzałki), pady wyłączone.
                    pc.ApplyInputProfile(useKeyboard: true, PlayerController.GamepadAssignmentMode.Disabled, 0);
                    break;

                case CoopInputMode.KeyboardAndGamepad:
                    if (!SwapKeyboardAndGamepad)
                    {
                        // P1 = Klawiatura (WASD), P2 = Kontroler 0
                        if (isP1) pc.ApplyInputProfile(useKeyboard: true, PlayerController.GamepadAssignmentMode.Disabled, 0);
                        else pc.ApplyInputProfile(useKeyboard: false, PlayerController.GamepadAssignmentMode.FixedIndex, 0);
                    }
                    else
                    {
                        // Zamienione: P1 = Kontroler 0, P2 = Klawiatura (Strzałki)
                        if (isP1) pc.ApplyInputProfile(useKeyboard: false, PlayerController.GamepadAssignmentMode.FixedIndex, 0);
                        else pc.ApplyInputProfile(useKeyboard: true, PlayerController.GamepadAssignmentMode.Disabled, 0);
                    }
                    break;

                case CoopInputMode.TwoGamepads:
                    // P1 = Kontroler 0, P2 = Kontroler 1 (klawiatura zostaje wyłączona, by nie przeszkadzała).
                    pc.ApplyInputProfile(useKeyboard: false, PlayerController.GamepadAssignmentMode.FixedIndex, isP1 ? 0 : 1);
                    break;
            }
        }
    }

    public static string GetReadableControlSummary()
    {
        switch (InputMode)
        {
            case CoopInputMode.SharedKeyboard:
                return "P1 Kuro: WASD / Space / L-Shift / E   |   P2 Shiro: Arrows / R-Shift / R-Ctrl / Enter";
            case CoopInputMode.KeyboardAndGamepad:
                return !SwapKeyboardAndGamepad
                    ? "P1 Kuro: Keyboard (WASD)   |   P2 Shiro: Gamepad #1 (Stick + A / RT / B / Y)"
                    : "P1 Kuro: Gamepad #1 (Stick + A / RT / B / Y)   |   P2 Shiro: Keyboard (Arrows)";
            case CoopInputMode.TwoGamepads:
                return "P1 Kuro: Gamepad #1   |   P2 Shiro: Gamepad #2";
            default:
                return string.Empty;
        }
    }
}
