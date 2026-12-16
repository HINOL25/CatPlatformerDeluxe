using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Serializowalna ramka wejścia jednego gracza (Input Snapshot) gotowa do przesyłania przez Steam Networking / Unity NGO.
/// W trybie Local i Steam Remote Play Together gracze czytają lokalny sprzęt; w przyszłym trybie Steam Online Host
/// klient P2 wysyła tę strukturę na serwer, a Host symuluje obie postacie autorytatywnie bez rozjazdów fizyki!
/// </summary>
[Serializable]
public struct CoopPlayerInputFrame
{
    public int sequenceTick;
    public int playerNumber;
    public float moveX;
    public float moveY;
    public bool jumpHeld;
    public bool jumpPressed;
    public bool dashPressed;
    public bool interactPressed;
    public bool shootHeld;
    public float aimX;
    public float aimY;
    public int cycleArrowDir;
}

/// <summary>
/// Rodzaje autorytatywnych zdarzeń świata replikowanych między Hostem a Klientem w architekturze Netcode.
/// </summary>
public enum CoopNetEventKind
{
    CheckpointActivated,
    ShrineClaimed,
    ShopItemPurchased,
    BossPhaseChanged,
    BossDefeated,
    CoinCollected,
    WallBroken,
    FlammableBurned,
    DoorStateChanged,
    TorchStateChanged,
    MirrorRotated,
    SwitchToggled,
    PlayerRevived,
    PartyRespawned,
    Custom
}

/// <summary>
/// Autorytatywna koperta zdarzenia sieciowego (RPC / Event Bus) używana przez wszystkie kluczowe systemy gry.
/// </summary>
[Serializable]
public struct CoopNetEvent
{
    public CoopNetEventKind kind;
    public string targetPersistentId;
    public int intValue;
    public float floatValue;
    public Vector2 vecValue;
    public string stringValue;

    public static CoopNetEvent Create(CoopNetEventKind kind, string targetId = "", int intVal = 0, float floatVal = 0f, Vector2 vecVal = default, string strVal = "")
    {
        return new CoopNetEvent
        {
            kind = kind,
            targetPersistentId = targetId ?? string.Empty,
            intValue = intVal,
            floatValue = floatVal,
            vecValue = vecVal,
            stringValue = strVal ?? string.Empty
        };
    }
}

/// <summary>
/// Standardowy kontrakt dla obiektów świata (drzwi, bossowie, sklepy, mechanizmy), które mogą serializować
/// i odtwarzać swój stan po sieci (Steam P2P / Unity Netcode for GameObjects).
/// </summary>
public interface INetSyncable
{
    string NetPersistentId { get; }
    string CaptureNetState();
    void ApplyNetState(string statePayload);
}

/// <summary>
/// Mostek integracyjny pod Steamworks (Steamworks.NET / Facepunch.Steamworks) obsługujący zarówno
/// Steam Remote Play Together (zaproszenie znajomego + wykrywanie sesji strumieniowania),
/// jak i natywne Steam Lobbies pod pełny Netcode (SteamNetworkingSockets).
///
/// JAK PODPIĄĆ PRAWDZIWY STEAMWORKS W PRZYSZŁOŚCI:
/// 1. Dodaj pakiet Steamworks.NET (lub Facepunch.Steamworks) do projektu Unity.
/// 2. Utwórz jedną klasę implementującą ISteamCoopBridge (wywołującą SteamFriends.ActivateGameOverlayRemotePlayTogetherInviteDialog,
///    SteamRemotePlay.GetSessionCount oraz SteamMatchmaking.CreateLobby / JoinLobby).
/// 3. Przypisz instancję do CoopNet.SteamBridge = new SteamworksCoopBridge(); — całe UI i logika gry zadziałają natychmiast!
/// </summary>
public interface ISteamCoopBridge
{
    bool IsSteamInitialized { get; }
    string LocalPersonaName { get; }
    bool IsRemotePlaySessionActive { get; }
    int RemotePlayGuestCount { get; }
    string LastStatusMessage { get; }

    bool OpenRemotePlayInviteOverlay();
    bool CreateSteamLobby(int maxPlayers);
    bool JoinSteamLobby(ulong lobbyId);
    void LeaveSteamLobby();
    void Tick();
}

/// <summary>
/// Domyślny, bezpieczny mostek offline (działa bez zainstalowanego SDK Steamworks i bez błędów kompilacji).
/// Pozwala w 100% testować przepływ Steam Remote Play Together oraz konfigurację lobby już teraz.
/// </summary>
public sealed class OfflineSteamCoopBridge : ISteamCoopBridge
{
    public bool IsSteamInitialized => false;
    public string LocalPersonaName => Environment.UserName;
    public bool IsRemotePlaySessionActive => CoopSessionConfig.NetworkMode == CoopNetworkMode.SteamRemotePlayTogether;
    public int RemotePlayGuestCount => Mathf.Max(0, Gamepad.all.Count - 1);
    public string LastStatusMessage { get; private set; } = "";

    public OfflineSteamCoopBridge()
    {
        LastStatusMessage = L.Get("steam.status_offline_ready");
    }

    public bool OpenRemotePlayInviteOverlay()
    {
        LastStatusMessage = L.Get("steam.status_invite_hint");
        return false;
    }

    public bool CreateSteamLobby(int maxPlayers)
    {
        LastStatusMessage = L.Format("steam.status_lobby_stub", maxPlayers);
        return false;
    }

    public bool JoinSteamLobby(ulong lobbyId)
    {
        LastStatusMessage = $"[Steam Lobby Stub] Dołączanie do lobby #{lobbyId} wymaga aktywnego adaptera Steamworks.NET w CoopNet.SteamBridge.";
        return false;
    }

    public void LeaveSteamLobby()
    {
        LastStatusMessage = "Opuszczono lobby Steam.";
    }

    public void Tick() { }
}

/// <summary>
/// Centralna fasada Netcode & Steam Remote Play Together dla CAŁEJ gry.
///
/// ZASADA ARCHITEKTONICZNA (OBOWIĄZUJĄCA W OBECNYM I PRZYSZŁYM KODZIE):
/// - Każda mutacja autorytatywnego stanu świata (zapis JSON, przyznanie monet, zakup w sklepie, obrażenia/fazy bossa,
///   aktywacja kapliczki/checkpointu, niszczenie ścian) sprawdza 'CoopNet.IsAuthoritative' i emituje 'CoopNet.BroadcastEvent(...)'.
/// - Odczyt lokalnego sprzętu gracza (klawiatura/pad) sprawdza 'CoopNet.IsLocalPlayer(playerNumber)'.
/// - W trybie Local i Steam Remote Play Together: IsAuthoritative == true oraz IsLocalPlayer(1 & 2) == true!
/// - W przyszłym pełnym Steam Online (Host/Client): Host ma IsAuthoritative == true i przyjmuje ramki wejścia
///   klienta P2 przez SubmitRemoteInputFrame(...), a Klient wysyła swój input i odbiera zdarzenia przez OnNetEventReceived.
/// </summary>
public static class CoopNet
{
    private static ISteamCoopBridge _steamBridge = new OfflineSteamCoopBridge();
    private static readonly Dictionary<int, CoopPlayerInputFrame> RemoteInputs = new Dictionary<int, CoopPlayerInputFrame>();
    private static readonly Dictionary<int, float> RemoteInputTimestamps = new Dictionary<int, float>();
    private static readonly Dictionary<string, INetSyncable> Syncables = new Dictionary<string, INetSyncable>();
    private static int _nextRuntimeNetId = 1000;

    public static event Action<CoopNetEvent> OnNetEventReceived;

    public static ISteamCoopBridge SteamBridge
    {
        get => _steamBridge ?? (_steamBridge = new OfflineSteamCoopBridge());
        set => _steamBridge = value ?? new OfflineSteamCoopBridge();
    }

    /// <summary>
    /// Który numer gracza (1 = Kuro, 2 = Shiro) należy do lokalnej maszyny w trybie Online Host/Client.
    /// W trybie Local i Steam Remote Play Together oba koty są sterowane lokalnie przez Host.
    /// </summary>
    public static int LocalOwnedPlayerNumber { get; set; } = 1;

    /// <summary>
    /// Prawda dla trybów autorytatywnych (Local, Steam Remote Play Together, Steam Online Host, LAN Host).
    /// Fałsz wyłącznie na zdalnym Kliencie (SteamOnlineClient / LanClient).
    /// </summary>
    public static bool IsAuthoritative =>
        CoopSessionConfig.NetworkMode != CoopNetworkMode.LanClient &&
        CoopSessionConfig.NetworkMode != CoopNetworkMode.SteamOnlineClient;

    public static bool IsRemotePlayTogether =>
        CoopSessionConfig.NetworkMode == CoopNetworkMode.SteamRemotePlayTogether ||
        CoopSessionConfig.InputMode == CoopInputMode.SteamRemotePlayAuto;

    public static bool IsOnlineClientServerSession =>
        CoopSessionConfig.NetworkMode == CoopNetworkMode.LanHost ||
        CoopSessionConfig.NetworkMode == CoopNetworkMode.LanClient ||
        CoopSessionConfig.NetworkMode == CoopNetworkMode.SteamOnlineHost ||
        CoopSessionConfig.NetworkMode == CoopNetworkMode.SteamOnlineClient;

    /// <summary>
    /// Sprawdza, czy lokalna klawiatura/pad tej maszyny ma sterować danym graczem (P1 lub P2).
    /// W Local i Steam Remote Play Together ZAWSZE zwraca true dla obu graczy!
    /// </summary>
    public static bool IsLocalPlayer(int playerNumber)
    {
        if (!IsOnlineClientServerSession)
        {
            return true;
        }
        return playerNumber == LocalOwnedPlayerNumber;
    }

    /// <summary>
    /// Zwraca unikalny, monotoniczny identyfikator sieciowy dla dynamicznie tworzonych obiektów (strzały, dropy monet, pociski bossa).
    /// </summary>
    public static int AllocateRuntimeNetId()
    {
        return ++_nextRuntimeNetId;
    }

    public static void RegisterSyncable(INetSyncable syncable)
    {
        if (syncable == null || string.IsNullOrEmpty(syncable.NetPersistentId)) return;
        Syncables[syncable.NetPersistentId] = syncable;
    }

    public static void UnregisterSyncable(INetSyncable syncable)
    {
        if (syncable == null || string.IsNullOrEmpty(syncable.NetPersistentId)) return;
        Syncables.Remove(syncable.NetPersistentId);
    }

    /// <summary>
    /// Rozgłasza autorytatywne zdarzenie świata do transportu sieciowego (jeśli sesja jest Online) oraz lokalnych słuchaczy.
    /// </summary>
    public static void BroadcastEvent(CoopNetEvent netEvent)
    {
        if (IsOnlineClientServerSession && CoopSessionConfig.RegisteredNetworkTransport != null &&
            CoopSessionConfig.RegisteredNetworkTransport.IsConnected)
        {
            CoopSessionConfig.RegisteredNetworkTransport.SendNetEvent(netEvent);
        }

        OnNetEventReceived?.Invoke(netEvent);
    }

    /// <summary>
    /// Wywoływane przez transport sieciowy po stronie Hosta, gdy nadejdzie pakiet wejścia od zdalnego klienta P2.
    /// </summary>
    public static void SubmitRemoteInputFrame(CoopPlayerInputFrame frame)
    {
        RemoteInputs[frame.playerNumber] = frame;
        RemoteInputTimestamps[frame.playerNumber] = Time.unscaledTime;
    }

    /// <summary>
    /// Pobiera najnowszą zdalną ramkę wejścia dla gracza (używane przez PlayerController / PlayerArrowShooter na Hoście).
    /// </summary>
    public static bool TryGetRemoteInputFrame(int playerNumber, out CoopPlayerInputFrame frame)
    {
        if (RemoteInputs.TryGetValue(playerNumber, out frame) &&
            RemoteInputTimestamps.TryGetValue(playerNumber, out float ts) &&
            Time.unscaledTime - ts < 0.35f)
        {
            return true;
        }

        frame = default;
        return false;
    }

    /// <summary>
    /// Wysyła lokalną ramkę wejścia do Hosta (używane na zdalnym Kliencie w trybie Online).
    /// </summary>
    public static void SendLocalInputFrameIfClient(CoopPlayerInputFrame frame)
    {
        if (IsAuthoritative) return;
        if (CoopSessionConfig.RegisteredNetworkTransport != null &&
            CoopSessionConfig.RegisteredNetworkTransport.IsConnected)
        {
            CoopSessionConfig.RegisteredNetworkTransport.SendInputFrame(frame);
        }
    }

    public static void ClearRemoteInputs()
    {
        RemoteInputs.Clear();
        RemoteInputTimestamps.Clear();
    }
}

/// <summary>
/// Automatycznie uruchamiany strażnik sesji Steam Remote Play Together & Netcode (DontDestroyOnLoad).
///
/// JAK DZIAŁA:
/// 1. Wymusza 'Application.runInBackground = true' przy starcie gry — KLUCZOWE dla Steam Remote Play Together
///    (otwarcie nakładki Steam lub przełączenie okna nigdy nie zamraża streamu dla drugiego gracza!).
/// 2. Nasłuchuje zdarzeń Hot-Plug urządzeń (InputSystem.onDeviceChange): gdy znajomy dołączy przez
///    Steam Remote Play Together i podłączy kontroler w trakcie gry, automatycznie przypina go do P2 Shiro
///    (lub P1/P2 w trybie 2 padów) i wyświetla dyskretny baner bez przerywania rozgrywki!
/// 3. Przy utracie fokusu (np. otwarciu nakładki Steam Shift+Tab) czyści przytrzymane stany celowania/skoku,
///    aby żaden przycisk nie „zablokował się" po powrocie do gry.
/// </summary>
public class CoopNetBootstrap : MonoBehaviour
{
    private static CoopNetBootstrap _instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void AutoInit()
    {
        // Obowiązkowe pod Steam Remote Play Together oraz Steam Networking!
        Application.runInBackground = true;

        if (_instance != null) return;
        GameObject go = new GameObject("CoopNetBootstrap");
        _instance = go.AddComponent<CoopNetBootstrap>();
        DontDestroyOnLoad(go);
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }
        _instance = this;
        DontDestroyOnLoad(gameObject);
        Application.runInBackground = true;
    }

    private void OnEnable()
    {
        InputSystem.onDeviceChange += HandleInputDeviceChange;
    }

    private void OnDisable()
    {
        InputSystem.onDeviceChange -= HandleInputDeviceChange;
    }

    private void Update()
    {
        CoopNet.SteamBridge.Tick();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
        {
            // Zapobiega „zakleszczeniu” naciągu łuku lub bufora skoku przy otwarciu nakładki Steam (Shift+Tab).
            PlayerArrowShooter[] shooters = FindObjectsByType<PlayerArrowShooter>(FindObjectsSortMode.None);
            for (int i = 0; i < shooters.Length; i++)
            {
                if (shooters[i] != null) shooters[i].CancelAimIfActive();
            }

            PlayerController[] players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] != null) players[i].ClearTransientInputs();
            }
        }
    }

    private void HandleInputDeviceChange(InputDevice device, InputDeviceChange change)
    {
        if (!(device is Gamepad)) return;

        if (change == InputDeviceChange.Added || change == InputDeviceChange.Reconnected)
        {
            // W trybie Steam Remote Play Together / Auto Hot-Plug natychmiast przypinamy nowy pad gościa!
            if (CoopSessionConfig.InputMode == CoopInputMode.SharedKeyboard && CoopSessionConfig.AutoBindGamepadOnHotPlug)
            {
                CoopSessionConfig.InputMode = CoopInputMode.SteamRemotePlayAuto;
            }

            CoopSessionConfig.ApplyToScenePlayers();
            GameBannerUI.ShowBanner(
                L.Get("banner.pad_connected"),
                CoopSessionConfig.GetReadableControlSummary(),
                new Color(0.42f, 0.92f, 1f, 1f), 2.4f);
        }
        else if (change == InputDeviceChange.Removed || change == InputDeviceChange.Disconnected)
        {
            CoopSessionConfig.ApplyToScenePlayers();
            GameBannerUI.ShowBanner(
                L.Get("banner.pad_disconnected"),
                L.Format("banner.pad_count_sub", Gamepad.all.Count, CoopSessionConfig.GetReadableControlSummary()),
                new Color(1f, 0.65f, 0.30f, 1f), 2.6f);
        }
    }
}
