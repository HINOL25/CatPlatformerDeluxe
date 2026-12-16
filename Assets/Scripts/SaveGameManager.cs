using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Serializowalne struktury danych zapisu gry w formacie JSON (3 niezależne sloty w stylu Hollow Knight).
/// Przechowuje całą progresję graczy, statystyki, odkryte pokoje (Fog of War), zakupy w Sklepie Noita
/// oraz trwały stan wszystkich interaktywnych obiektów na mapie (przy odradzaniu zwykłych przeciwników).
/// </summary>
[Serializable]
public class SaveDoorState
{
    public string id;
    public bool isOpen;
}

[Serializable]
public class SaveTorchState
{
    public string id;
    public bool isLit;
}

[Serializable]
public class SaveMirrorState
{
    public string id;
    public float targetAngleZ;
    public int snapIndex;
    public bool isTriggered;
}

[Serializable]
public class SaveSwitchState
{
    public string id;
    public bool isOn;
    public bool isLocked;
}

[Serializable]
public class SaveArrowTriggerState
{
    public string id;
    public bool isOn;
}

[Serializable]
public class SaveDualTriggerState
{
    public string id;
    public bool isActivated;
    public bool p1Hit;
    public bool p2Hit;
}

[Serializable]
public class SaveSlotData
{
    public int schemaVersion = 1;
    public int slotIndex = 1;
    public string sceneName = "WorldMap";
    public string lastSavedIso = "";
    public float playTimeSeconds = 0f;
    public int deathCount = 0;
    public int totalCoins = 0;
    public int completionPercent = 0;
    public int totalRoomCount = 10;

    // Progresja umiejętności obu kotów
    public bool wallJumpUnlocked = false;
    public bool doubleJumpUnlocked = false;
    public bool dashUnlocked = false;
    public bool heavyArrowUnlocked = false;
    public bool grappleArrowUnlocked = false;
    public bool armorPiercingArrowUnlocked = false;
    public bool fireArrowUnlocked = false;
    public int p1ActiveArrowType = 0;
    public int p2ActiveArrowType = 0;

    // Aktywny punkt odrodzenia (gracze zawsze startują tu bezpiecznie z pełnym HP)
    public string activeCheckpointId = "";
    public bool hasActiveCheckpointPos = false;
    public float activeCheckpointX = 0f;
    public float activeCheckpointY = 0f;

    // Listy trwałych ID na scenie
    public List<string> discoveredRoomIds = new List<string>();
    public List<string> claimedShrineIds = new List<string>();
    public List<string> defeatedBossIds = new List<string>();
    public List<string> collectedCoinIds = new List<string>();
    public List<string> brokenWallIds = new List<string>();
    public List<string> burnedFlammableIds = new List<string>();
    public List<string> purchasedShopItemIds = new List<string>();
    public List<string> customFlags = new List<string>();

    // Dokładne stany mechanizmów środowiska
    public List<SaveDoorState> doorStates = new List<SaveDoorState>();
    public List<SaveTorchState> torchStates = new List<SaveTorchState>();
    public List<SaveMirrorState> mirrorStates = new List<SaveMirrorState>();
    public List<SaveSwitchState> switchStates = new List<SaveSwitchState>();
    public List<SaveArrowTriggerState> arrowTriggerStates = new List<SaveArrowTriggerState>();
    public List<SaveDualTriggerState> dualTriggerStates = new List<SaveDualTriggerState>();
}

/// <summary>
/// Centralny menedżer zapisu i wczytywania gry w formacie JSON (3 sloty, DontDestroyOnLoad).
///
/// JAK DZIAŁA:
/// - Zapisuje czytelne, sformatowane pliki JSON w: Application.persistentDataPath/Saves/slot_1..3.json
///   z bezpiecznym zapisem atomowym (.tmp -> .json).
/// - Obsługuje tryb bezpiecznej sesji deweloperskiej (ActiveSlotIndex == 0): gdy Menu Główne jest pominięte
///   podczas szybkich testów w Edytorze, żadne sloty graczy nie są nadpisywane.
/// - Auto-zapisuje grę w kluczowych momentach (Checkpoint, Kapliczka, Pokonanie Bossa, Odkrycie pokoju,
///   Zakup w Sklepie Noita, powrót do Menu) oraz na żądanie z Menu Pauzy.
/// - Po wczytaniu slotu przeładowuje scenę na czysto (odradzając zwykłych wrogów), odtwarza 100% trwałego stanu
///   świata, ulepszeń ze sklepu i Fog of War, a następnie stawia obu graczy bezpiecznie na ostatnim Checkpoincie z pełnym HP.
///
/// JAK EDYTOWAĆ:
/// - Aby dodać nowe pole do zapisu, dopisz je w SaveSlotData oraz w CaptureSceneIntoData() / ApplyDataToScene().
/// - Do niestandardowych flag fabularnych/zagadkowych używaj SaveGameManager.SetCustomFlag("nazwa") i HasCustomFlag("nazwa").
/// </summary>
public class SaveGameManager : MonoBehaviour
{
    public const int SlotCount = 3;

    private static SaveGameManager _instance;
    public static SaveGameManager Instance => EnsureInstance();

    /// <summary>
    /// 0 = bezpieczna sesja bez zapisu (np. szybki test w Edytorze); 1..3 = aktywny slot zapisu JSON.
    /// </summary>
    public static int ActiveSlotIndex => _instance != null ? _instance._activeSlotIndex : 0;
    public static bool HasActiveSaveSlot => ActiveSlotIndex >= 1 && ActiveSlotIndex <= SlotCount;
    public static float CurrentPlayTimeSeconds => _instance != null ? _instance._playTimeSeconds : 0f;
    public static int CurrentDeathCount => _instance != null ? _instance._deathCount : 0;

    /// <summary>
    /// Gdy true, MainMenuController nie otwiera ponownie ekranu startowego tuż po przeładowaniu sceny ze slotu.
    /// </summary>
    public static bool SkipMainMenuOnNextLoad { get; set; }

    private int _activeSlotIndex;
    private float _playTimeSeconds;
    private int _deathCount;
    private bool _isApplyingSave;
    private int _pendingLoadSlot = -1;
    private bool _pendingStartNewGame;
    private float _lastAutoSaveTime = -10f;
    private bool _hasGameplayElapsedInScene;
    private float _sceneActivePlaySeconds;

    // Trwałe bufory dla obiektów niszczonych w trakcie gry (np. BreakableWall / FlammableObject z destroy),
    // aby nawet usunięty z hierarchii obiekt został zapisany w JSON.
    private readonly HashSet<string> _runtimeBrokenWallIds = new HashSet<string>();
    private readonly HashSet<string> _runtimeBurnedFlammableIds = new HashSet<string>();
    private readonly HashSet<string> _runtimeCollectedCoinIds = new HashSet<string>();
    private readonly HashSet<string> _runtimePurchasedShopIds = new HashSet<string>();
    private readonly HashSet<string> _runtimeDefeatedBossIds = new HashSet<string>();
    private readonly HashSet<string> _runtimeCustomFlags = new HashSet<string>();

    public static string SavesDirectory => Path.Combine(Application.persistentDataPath, "Saves");

    public static string GetSlotFilePath(int slotIndex)
    {
        return Path.Combine(SavesDirectory, $"slot_{Mathf.Clamp(slotIndex, 1, SlotCount)}.json");
    }

    private static SaveGameManager EnsureInstance()
    {
        if (_instance != null) return _instance;
        _instance = FindFirstObjectByType<SaveGameManager>();
        if (_instance != null) return _instance;

        GameObject go = new GameObject("SaveGameManager");
        _instance = go.AddComponent<SaveGameManager>();
        DontDestroyOnLoad(go);
        return _instance;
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
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            _instance = null;
        }
    }

    private void Update()
    {
        if (Time.timeScale > 0f && !MainMenuController.IsMenuOpen)
        {
            _playTimeSeconds += Time.deltaTime;
            _sceneActivePlaySeconds += Time.deltaTime;
            if (_sceneActivePlaySeconds > 0.15f)
            {
                _hasGameplayElapsedInScene = true;
            }
        }
    }

    // -------------------------------------------------------------------------
    // Publiczne API dla Menu Głównego, Menu Pauzy i obiektów gry
    // -------------------------------------------------------------------------

    public static bool SlotExists(int slotIndex)
    {
        if (slotIndex < 1 || slotIndex > SlotCount) return false;
        return File.Exists(GetSlotFilePath(slotIndex));
    }

    public static SaveSlotData PeekSlot(int slotIndex)
    {
        if (!SlotExists(slotIndex)) return null;
        try
        {
            string json = File.ReadAllText(GetSlotFilePath(slotIndex), Encoding.UTF8);
            SaveSlotData data = JsonUtility.FromJson<SaveSlotData>(json);
            if (data != null) data.slotIndex = slotIndex;
            return data;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[SaveGameManager] Nie udało się odczytać slotu {slotIndex}: {ex.Message}");
            return null;
        }
    }

    public static void DeleteSlot(int slotIndex)
    {
        if (slotIndex < 1 || slotIndex > SlotCount) return;
        string path = GetSlotFilePath(slotIndex);
        try
        {
            if (File.Exists(path)) File.Delete(path);
            if (_instance != null && _instance._activeSlotIndex == slotIndex)
            {
                _instance._activeSlotIndex = 0;
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[SaveGameManager] Błąd usuwania slotu {slotIndex}: {ex.Message}");
        }
    }

    /// <summary>
    /// Rozpoczyna Nową Grę na wybranym slocie (1..3): czyści pamięć statyczną, przeładowuje scenę na czysto
    /// i tworzy świeży plik JSON dla tego slotu.
    /// </summary>
    public static void StartNewGameInSlot(int slotIndex, string targetSceneName = "")
    {
        SaveGameManager mgr = EnsureInstance();
        mgr._activeSlotIndex = Mathf.Clamp(slotIndex, 1, SlotCount);
        mgr._playTimeSeconds = 0f;
        mgr._deathCount = 0;
        mgr.ClearRuntimeCaches();

        DeleteSlot(mgr._activeSlotIndex);
        mgr._activeSlotIndex = Mathf.Clamp(slotIndex, 1, SlotCount);

        mgr._pendingLoadSlot = -1;
        mgr._pendingStartNewGame = true;
        SkipMainMenuOnNextLoad = true;

        CoinPickup.ResetTotalCoins();
        Time.timeScale = 1f;

        string sceneToLoad = string.IsNullOrEmpty(targetSceneName)
            ? SceneManager.GetActiveScene().name
            : targetSceneName;

        // Jeśli scena jest dopiero świeżo otwarta (np. start gry z Menu Głównego — również z niezapisanymi zmianami w Edytorze!),
        // nie musimy jej przeładowywać z dysku, co zachowuje niezapisane obiekty w Unity Editor i skraca czas startu do 0 ms!
        bool canApplyInPlace = !mgr._hasGameplayElapsedInScene &&
                               string.Equals(sceneToLoad, SceneManager.GetActiveScene().name, StringComparison.Ordinal);
        if (canApplyInPlace)
        {
            mgr._pendingStartNewGame = false;
            SkipMainMenuOnNextLoad = false;
            if (MainMenuController.Instance != null)
            {
                MainMenuController.Instance.CloseMenu(applyAndResume: true);
            }
            mgr.StartCoroutine(mgr.FinalizeNewGameNextFrame());
            return;
        }

        SceneManager.LoadScene(sceneToLoad);
    }

    /// <summary>
    /// Wczytuje istniejący slot (1..3): odtwarza cały zapisany stan świata i stawia graczy na ostatnim Checkpoincie.
    /// Gdy scena jest świeża (pierwszy wybór slotu w Menu Głównym), aplikuje zapis w miejscu bez nadpisywania niezapisanych zmian w Edytorze!
    /// </summary>
    public static void LoadSlot(int slotIndex)
    {
        SaveSlotData preview = PeekSlot(slotIndex);
        if (preview == null)
        {
            StartNewGameInSlot(slotIndex);
            return;
        }

        SaveGameManager mgr = EnsureInstance();
        mgr._activeSlotIndex = Mathf.Clamp(slotIndex, 1, SlotCount);
        mgr._pendingStartNewGame = false;

        Time.timeScale = 1f;
        string targetScene = !string.IsNullOrEmpty(preview.sceneName)
            ? preview.sceneName
            : SceneManager.GetActiveScene().name;

        bool canApplyInPlace = !mgr._hasGameplayElapsedInScene &&
                               string.Equals(targetScene, SceneManager.GetActiveScene().name, StringComparison.Ordinal);
        if (canApplyInPlace)
        {
            mgr._pendingLoadSlot = -1;
            SkipMainMenuOnNextLoad = false;
            if (MainMenuController.Instance != null)
            {
                MainMenuController.Instance.CloseMenu(applyAndResume: true);
            }
            mgr.StartCoroutine(mgr.ApplyLoadedSlotNextFrame(mgr._activeSlotIndex));
            return;
        }

        mgr._pendingLoadSlot = mgr._activeSlotIndex;
        SkipMainMenuOnNextLoad = true;
        SceneManager.LoadScene(targetScene);
    }

    /// <summary>
    /// Zapisuje bieżący stan sceny do aktywnego slotu (1..3). W sesji deweloperskiej (slot 0) nie nadpisuje plików!
    /// </summary>
    public static bool SaveCurrentSlot(bool showVisualIndicator = true, bool playSfx = false)
    {
        if (!CoopNet.IsAuthoritative || _instance == null || !HasActiveSaveSlot || _instance._isApplyingSave)
        {
            return false;
        }

        return _instance.SaveInternal(_instance._activeSlotIndex, showVisualIndicator, playSfx);
    }

    public static void SetCustomFlag(string flag)
    {
        if (string.IsNullOrEmpty(flag)) return;
        EnsureInstance()._runtimeCustomFlags.Add(flag);
    }

    public static bool HasCustomFlag(string flag)
    {
        return _instance != null && !string.IsNullOrEmpty(flag) && _instance._runtimeCustomFlags.Contains(flag);
    }

    /// <summary>
    /// Zwraca aktualny procent ukończenia świata (pokoje + kapliczki + bossowie + zakupy w sklepie + monety).
    /// </summary>
    public static int ComputeLiveCompletionPercent()
    {
        int earned = 0;
        int total = 0;

        // Pokoje (waga: 1 na pokój)
        var rooms = MapRoomZone.AllRooms;
        for (int i = 0; i < rooms.Count; i++)
        {
            if (rooms[i] == null) continue;
            total += 2;
            if (rooms[i].IsDiscovered) earned += 2;
        }

        // Kapliczki (waga: 6 za kapliczkę)
        AbilityShrine[] shrines = FindObjectsByType<AbilityShrine>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < shrines.Length; i++)
        {
            if (shrines[i] == null) continue;
            total += 6;
            if (shrines[i].HasBeenUsed) earned += 6;
        }

        // Bossowie (waga: 12 za bossa)
        TwinPhaseBoss[] bosses = FindObjectsByType<TwinPhaseBoss>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < bosses.Length; i++)
        {
            if (bosses[i] == null) continue;
            total += 12;
            if (bosses[i].IsDefeated) earned += 12;
        }

        // Zakupy w Sklepie Noita (waga: 4 za przedmiot)
        ShopPedestal[] pedestals = FindObjectsByType<ShopPedestal>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < pedestals.Length; i++)
        {
            if (pedestals[i] == null) continue;
            total += 4;
            if (pedestals[i].IsPurchased) earned += 4;
        }

        if (total <= 0) return 0;
        return Mathf.Clamp(Mathf.RoundToInt((earned * 100f) / total), 0, 100);
    }

    public static string FormatPlayTime(float seconds)
    {
        int totalSec = Mathf.Max(0, Mathf.FloorToInt(seconds));
        int hrs = totalSec / 3600;
        int mins = (totalSec % 3600) / 60;
        int secs = totalSec % 60;
        return hrs > 0 ? $"{hrs:00}:{mins:00}:{secs:00}" : $"{mins:00}:{secs:00}";
    }

    /// <summary>
    /// Deterministyczny identyfikator obiektu w scenie (ścieżka w hierarchii + indeks wśród rodzeństwa).
    /// Niezależny od aktualnej pozycji (działa poprawnie dla ruchomych drzwi i obrotowych luster!).
    /// </summary>
    public static string GetPersistentId(Transform t)
    {
        if (t == null) return string.Empty;
        StringBuilder sb = new StringBuilder();
        BuildPathRecursive(t, sb);
        return sb.ToString();
    }

    private static void BuildPathRecursive(Transform t, StringBuilder sb)
    {
        if (t.parent != null)
        {
            BuildPathRecursive(t.parent, sb);
            sb.Append('/');
        }
        sb.Append(t.name);
        sb.Append('#');
        sb.Append(t.GetSiblingIndex());
    }

    // -------------------------------------------------------------------------
    // Powiadomienia ze zdarzeń gry (auto-zapis + śledzenie zniszczonych obiektów)
    // -------------------------------------------------------------------------

    public static void NotifyCheckpointActivated(Checkpoint cp)
    {
        if (_instance == null || _instance._isApplyingSave) return;
        _instance.TryThrottledAutoSave(immediate: true);
    }

    public static void NotifyShrineClaimed(AbilityShrine shrine)
    {
        if (_instance == null || _instance._isApplyingSave) return;
        _instance.TryThrottledAutoSave(immediate: true);
    }

    public static void NotifyBossDefeated(TwinPhaseBoss boss)
    {
        if (_instance == null || _instance._isApplyingSave) return;
        if (boss != null) _instance._runtimeDefeatedBossIds.Add(GetPersistentId(boss.transform));
        _instance.TryThrottledAutoSave(immediate: true);
    }

    public static void NotifyRoomDiscovered(MapRoomZone room)
    {
        if (_instance == null || _instance._isApplyingSave) return;
        _instance.TryThrottledAutoSave(immediate: false);
    }

    public static void NotifyShopItemPurchased(string shopItemId)
    {
        if (_instance == null || _instance._isApplyingSave) return;
        if (!string.IsNullOrEmpty(shopItemId)) _instance._runtimePurchasedShopIds.Add(shopItemId);
        _instance.TryThrottledAutoSave(immediate: true);
    }

    public static void NotifyCoinCollected(CoinPickup coin)
    {
        if (_instance == null || _instance._isApplyingSave || coin == null || coin.IsRuntimeDrop) return;
        _instance._runtimeCollectedCoinIds.Add(GetPersistentId(coin.transform));
    }

    public static void NotifyWallBroken(BreakableWall wall)
    {
        if (_instance == null || _instance._isApplyingSave || wall == null) return;
        _instance._runtimeBrokenWallIds.Add(GetPersistentId(wall.transform));
        _instance.TryThrottledAutoSave(immediate: false);
    }

    public static void NotifyFlammableBurned(FlammableObject flam)
    {
        if (_instance == null || _instance._isApplyingSave || flam == null) return;
        _instance._runtimeBurnedFlammableIds.Add(GetPersistentId(flam.transform));
        _instance.TryThrottledAutoSave(immediate: false);
    }

    public static void NotifyPartyRespawnedFromDeath()
    {
        if (_instance == null || _instance._isApplyingSave) return;
        _instance._deathCount++;
        _instance.TryThrottledAutoSave(immediate: false);
    }

    private void TryThrottledAutoSave(bool immediate)
    {
        if (!CoopNet.IsAuthoritative || !HasActiveSaveSlot || _isApplyingSave) return;
        if (!immediate && Time.unscaledTime - _lastAutoSaveTime < 1.2f) return;
        SaveInternal(_activeSlotIndex, showIndicator: true, playSfx: false);
    }

    // -------------------------------------------------------------------------
    // Obsługa przeładowania sceny (Nowa Gra / Wczytanie Slotu)
    // -------------------------------------------------------------------------

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        _hasGameplayElapsedInScene = false;
        _sceneActivePlaySeconds = 0f;

        if (_pendingLoadSlot >= 1)
        {
            int slotToApply = _pendingLoadSlot;
            _pendingLoadSlot = -1;
            StartCoroutine(ApplyLoadedSlotNextFrame(slotToApply));
        }
        else if (_pendingStartNewGame)
        {
            _pendingStartNewGame = false;
            StartCoroutine(FinalizeNewGameNextFrame());
        }
    }

    private System.Collections.IEnumerator FinalizeNewGameNextFrame()
    {
        // Czekamy 1 klatkę, aby wszystkie Awake()/Start() na scenie zakończyły inicjalizację.
        yield return null;
        CoinPickup.ResetTotalCoins();
        CoopSessionConfig.ApplyToScenePlayers();
        AudioManager.PlayExplorationMusic();
        SaveInternal(_activeSlotIndex, showIndicator: true, playSfx: false);
        GameBannerUI.ShowBanner(L.Format("banner.new_game_title", _activeSlotIndex), L.Get("banner.new_game_sub"), new Color(0.45f, 0.90f, 1f, 1f), 2.6f);
    }

    private System.Collections.IEnumerator ApplyLoadedSlotNextFrame(int slotIndex)
    {
        yield return null;
        SaveSlotData data = PeekSlot(slotIndex);
        if (data == null) yield break;

        _isApplyingSave = true;
        try
        {
            ApplyDataToScene(data);
        }
        finally
        {
            _isApplyingSave = false;
        }

        CoopSessionConfig.ApplyToScenePlayers();
        AudioManager.PlayExplorationMusic();
        GameBannerUI.ShowBanner(
            L.Format("banner.loaded_title", slotIndex),
            L.Format("banner.loaded_sub", data.completionPercent, data.totalCoins, FormatPlayTime(data.playTimeSeconds)),
            new Color(0.42f, 0.95f, 0.65f, 1f), 2.8f);
    }

    // -------------------------------------------------------------------------
    // Zapis i odtwarzanie pełnego stanu sceny
    // -------------------------------------------------------------------------

    private bool SaveInternal(int slotIndex, bool showIndicator, bool playSfx)
    {
        try
        {
            SaveSlotData data = CaptureSceneIntoData(slotIndex);
            string json = JsonUtility.ToJson(data, prettyPrint: true);

            Directory.CreateDirectory(SavesDirectory);
            string finalPath = GetSlotFilePath(slotIndex);
            string tempPath = finalPath + ".tmp";

            File.WriteAllText(tempPath, json, Encoding.UTF8);
            if (File.Exists(finalPath)) File.Delete(finalPath);
            File.Move(tempPath, finalPath);

            _lastAutoSaveTime = Time.unscaledTime;
            if (showIndicator) GameBannerUI.ShowSavingIndicator(L.Format("common.saved_slot", slotIndex));
            if (playSfx) AudioManager.Play(SfxType.SaveComplete, 0.85f, 0f);
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError($"[SaveGameManager] Błąd zapisu slotu {slotIndex}: {ex.Message}");
            return false;
        }
    }

    private SaveSlotData CaptureSceneIntoData(int slotIndex)
    {
        SaveSlotData data = new SaveSlotData
        {
            schemaVersion = 1,
            slotIndex = slotIndex,
            sceneName = SceneManager.GetActiveScene().name,
            lastSavedIso = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
            playTimeSeconds = _playTimeSeconds,
            deathCount = _deathCount,
            totalCoins = CoinPickup.TotalCoinsCollected,
            completionPercent = ComputeLiveCompletionPercent(),
            totalRoomCount = MapRoomZone.AllRooms.Count
        };

        // 1. Gracze (umiejętności ruchu i strzały)
        PlayerController[] players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        for (int i = 0; i < players.Length; i++)
        {
            PlayerController pc = players[i];
            if (pc == null) continue;
            if (pc.WallJumpUnlocked) data.wallJumpUnlocked = true;
            if (pc.DoubleJumpEnabled) data.doubleJumpUnlocked = true;
            if (pc.DashUnlocked) data.dashUnlocked = true;

            PlayerArrowShooter shooter = pc.GetComponent<PlayerArrowShooter>();
            if (shooter != null)
            {
                if (shooter.HeavyArrowUnlocked) data.heavyArrowUnlocked = true;
                if (shooter.GrappleArrowUnlocked) data.grappleArrowUnlocked = true;
                if (shooter.ArmorPiercingArrowUnlocked) data.armorPiercingArrowUnlocked = true;
                if (shooter.FireArrowUnlocked) data.fireArrowUnlocked = true;

                if (pc.PlayerNumber == 1) data.p1ActiveArrowType = (int)shooter.CurrentArrowType;
                else if (pc.PlayerNumber == 2) data.p2ActiveArrowType = (int)shooter.CurrentArrowType;
            }
        }

        // 2. Aktywny Checkpoint (zapisujemy zarówno ID w hierarchii, jak i zapasowe koordynaty świata!)
        if (Checkpoint.ActiveCheckpoint != null)
        {
            data.activeCheckpointId = GetPersistentId(Checkpoint.ActiveCheckpoint.transform);
            Vector3 cpPos = Checkpoint.ActiveCheckpoint.RespawnWorldPosition;
            data.hasActiveCheckpointPos = true;
            data.activeCheckpointX = cpPos.x;
            data.activeCheckpointY = cpPos.y;
        }

        // 3. Odkryte pokoje (Fog of War)
        var rooms = MapRoomZone.AllRooms;
        for (int i = 0; i < rooms.Count; i++)
        {
            if (rooms[i] != null && rooms[i].IsDiscovered)
            {
                data.discoveredRoomIds.Add(GetPersistentId(rooms[i].transform));
            }
        }

        // 4. Kapliczki
        AbilityShrine[] shrines = FindObjectsByType<AbilityShrine>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < shrines.Length; i++)
        {
            if (shrines[i] != null && shrines[i].HasBeenUsed)
            {
                data.claimedShrineIds.Add(GetPersistentId(shrines[i].transform));
            }
        }

        // 5. Bossowie
        HashSet<string> bossSet = new HashSet<string>(_runtimeDefeatedBossIds);
        TwinPhaseBoss[] bosses = FindObjectsByType<TwinPhaseBoss>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < bosses.Length; i++)
        {
            if (bosses[i] != null && bosses[i].IsDefeated)
            {
                bossSet.Add(GetPersistentId(bosses[i].transform));
            }
        }
        data.defeatedBossIds.AddRange(bossSet);

        // 6. Zebrane statyczne monety na mapie
        HashSet<string> coinSet = new HashSet<string>(_runtimeCollectedCoinIds);
        CoinPickup[] coins = FindObjectsByType<CoinPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < coins.Length; i++)
        {
            if (coins[i] != null && !coins[i].IsRuntimeDrop && coins[i].IsCollected)
            {
                coinSet.Add(GetPersistentId(coins[i].transform));
            }
        }
        data.collectedCoinIds.AddRange(coinSet);

        // 7. Rozbite ściany i spalone bariery
        HashSet<string> wallSet = new HashSet<string>(_runtimeBrokenWallIds);
        BreakableWall[] walls = FindObjectsByType<BreakableWall>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < walls.Length; i++)
        {
            if (walls[i] != null && walls[i].IsBroken)
            {
                wallSet.Add(GetPersistentId(walls[i].transform));
            }
        }
        data.brokenWallIds.AddRange(wallSet);

        HashSet<string> flamSet = new HashSet<string>(_runtimeBurnedFlammableIds);
        FlammableObject[] flams = FindObjectsByType<FlammableObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < flams.Length; i++)
        {
            if (flams[i] != null && flams[i].IsBurned)
            {
                flamSet.Add(GetPersistentId(flams[i].transform));
            }
        }
        data.burnedFlammableIds.AddRange(flamSet);

        // 8. Zakupy ze Sklepu Noita
        HashSet<string> shopSet = new HashSet<string>(_runtimePurchasedShopIds);
        ShopPedestal[] pedestals = FindObjectsByType<ShopPedestal>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < pedestals.Length; i++)
        {
            if (pedestals[i] != null && pedestals[i].IsPurchased)
            {
                shopSet.Add(pedestals[i].ShopItemId);
            }
        }
        data.purchasedShopItemIds.AddRange(shopSet);

        // 9. Drzwi, Pochodnie, Lustra, Dźwignie, Tarcze strzeleckie
        VerticalDoor[] doors = FindObjectsByType<VerticalDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < doors.Length; i++)
        {
            if (doors[i] == null) continue;
            data.doorStates.Add(new SaveDoorState
            {
                id = GetPersistentId(doors[i].transform),
                isOpen = doors[i].IsOpen
            });
        }

        TorchLight2D[] torches = FindObjectsByType<TorchLight2D>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < torches.Length; i++)
        {
            if (torches[i] == null) continue;
            data.torchStates.Add(new SaveTorchState
            {
                id = GetPersistentId(torches[i].transform),
                isLit = torches[i].IsLit
            });
        }

        RotatableMirror[] mirrors = FindObjectsByType<RotatableMirror>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < mirrors.Length; i++)
        {
            if (mirrors[i] == null) continue;
            data.mirrorStates.Add(new SaveMirrorState
            {
                id = GetPersistentId(mirrors[i].transform),
                targetAngleZ = mirrors[i].TargetAngleZ,
                snapIndex = mirrors[i].SnapIndex,
                isTriggered = mirrors[i].IsTriggeredState
            });
        }

        InteractableSwitch[] switches = FindObjectsByType<InteractableSwitch>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < switches.Length; i++)
        {
            if (switches[i] == null) continue;
            data.switchStates.Add(new SaveSwitchState
            {
                id = GetPersistentId(switches[i].transform),
                isOn = switches[i].IsOn,
                isLocked = switches[i].IsLocked
            });
        }

        ArrowToggleTrigger[] arrowTrigs = FindObjectsByType<ArrowToggleTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < arrowTrigs.Length; i++)
        {
            if (arrowTrigs[i] == null) continue;
            data.arrowTriggerStates.Add(new SaveArrowTriggerState
            {
                id = GetPersistentId(arrowTrigs[i].transform),
                isOn = arrowTrigs[i].IsOn
            });
        }

        DualPlayerArrowTrigger[] dualTrigs = FindObjectsByType<DualPlayerArrowTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < dualTrigs.Length; i++)
        {
            if (dualTrigs[i] == null) continue;
            data.dualTriggerStates.Add(new SaveDualTriggerState
            {
                id = GetPersistentId(dualTrigs[i].transform),
                isActivated = dualTrigs[i].IsActivated,
                p1Hit = dualTrigs[i].Player1HasHit,
                p2Hit = dualTrigs[i].Player2HasHit
            });
        }

        data.customFlags.AddRange(_runtimeCustomFlags);
        return data;
    }

    private void ApplyDataToScene(SaveSlotData data)
    {
        ClearRuntimeCaches();
        _playTimeSeconds = Mathf.Max(0f, data.playTimeSeconds);
        _deathCount = Mathf.Max(0, data.deathCount);
        CoinPickup.SetTotalCoins(data.totalCoins);

        foreach (string f in data.customFlags) _runtimeCustomFlags.Add(f);

        // 1. Umiejętności graczy i strzały
        PlayerController[] players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        for (int i = 0; i < players.Length; i++)
        {
            PlayerController pc = players[i];
            if (pc == null) continue;
            pc.WallJumpUnlocked = data.wallJumpUnlocked;
            pc.DoubleJumpEnabled = data.doubleJumpUnlocked;
            pc.DashUnlocked = data.dashUnlocked;

            PlayerArrowShooter shooter = pc.GetComponent<PlayerArrowShooter>();
            if (shooter != null)
            {
                shooter.SetArrowTypeUnlocked(ArrowType.Heavy, data.heavyArrowUnlocked);
                shooter.SetArrowTypeUnlocked(ArrowType.Grapple, data.grappleArrowUnlocked);
                shooter.SetArrowTypeUnlocked(ArrowType.ArmorPiercing, data.armorPiercingArrowUnlocked);
                shooter.SetArrowTypeUnlocked(ArrowType.Fire, data.fireArrowUnlocked);

                int desiredArrow = pc.PlayerNumber == 1 ? data.p1ActiveArrowType : data.p2ActiveArrowType;
                shooter.SetArrowType((ArrowType)desiredArrow);
            }
        }

        // 2. Zakupy ze Sklepu Noita (nakładają ulepszenia statystyk obu kotom!)
        HashSet<string> shopSet = new HashSet<string>(data.purchasedShopItemIds);
        foreach (string sId in shopSet) _runtimePurchasedShopIds.Add(sId);
        ShopPedestal[] pedestals = FindObjectsByType<ShopPedestal>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < pedestals.Length; i++)
        {
            if (pedestals[i] != null && shopSet.Contains(pedestals[i].ShopItemId))
            {
                pedestals[i].MarkPurchasedFromSave(applyEffectToPlayers: true);
            }
        }

        // 3. Odkryte pokoje (Fog of War)
        HashSet<string> roomSet = new HashSet<string>(data.discoveredRoomIds);
        var rooms = MapRoomZone.AllRooms;
        for (int i = 0; i < rooms.Count; i++)
        {
            if (rooms[i] != null && roomSet.Contains(GetPersistentId(rooms[i].transform)))
            {
                rooms[i].DiscoverFromSave();
            }
        }

        // 4. Kapliczki
        HashSet<string> shrineSet = new HashSet<string>(data.claimedShrineIds);
        AbilityShrine[] shrines = FindObjectsByType<AbilityShrine>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < shrines.Length; i++)
        {
            if (shrines[i] != null && shrineSet.Contains(GetPersistentId(shrines[i].transform)))
            {
                shrines[i].MarkUsedFromSave();
            }
        }

        // 5. Bossowie (oraz zbieramy bramy niepokonanych bossów, aby NIGDY nie zostały zamknięte po wczytaniu!)
        HashSet<string> bossSet = new HashSet<string>(data.defeatedBossIds);
        foreach (string bId in bossSet) _runtimeDefeatedBossIds.Add(bId);
        HashSet<VerticalDoor> undefeatedBossGates = new HashSet<VerticalDoor>();

        TwinPhaseBoss[] bosses = FindObjectsByType<TwinPhaseBoss>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < bosses.Length; i++)
        {
            if (bosses[i] == null) continue;
            string bId = GetPersistentId(bosses[i].transform);
            if (bossSet.Contains(bId))
            {
                bosses[i].MarkDefeatedFromSave();
            }
            else if (bosses[i].EntranceGate != null)
            {
                undefeatedBossGates.Add(bosses[i].EntranceGate);
            }
        }

        // 6. Zebrane monety, rozbite ściany, spalone bariery
        HashSet<string> coinSet = new HashSet<string>(data.collectedCoinIds);
        foreach (string cId in coinSet) _runtimeCollectedCoinIds.Add(cId);
        CoinPickup[] coins = FindObjectsByType<CoinPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < coins.Length; i++)
        {
            if (coins[i] != null && !coins[i].IsRuntimeDrop && coinSet.Contains(GetPersistentId(coins[i].transform)))
            {
                coins[i].MarkCollectedFromSave();
            }
        }

        HashSet<string> wallSet = new HashSet<string>(data.brokenWallIds);
        foreach (string wId in wallSet) _runtimeBrokenWallIds.Add(wId);
        BreakableWall[] walls = FindObjectsByType<BreakableWall>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < walls.Length; i++)
        {
            if (walls[i] != null && wallSet.Contains(GetPersistentId(walls[i].transform)))
            {
                walls[i].MarkBrokenFromSave();
            }
        }

        HashSet<string> flamSet = new HashSet<string>(data.burnedFlammableIds);
        foreach (string fId in flamSet) _runtimeBurnedFlammableIds.Add(fId);
        FlammableObject[] flams = FindObjectsByType<FlammableObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < flams.Length; i++)
        {
            if (flams[i] != null && flamSet.Contains(GetPersistentId(flams[i].transform)))
            {
                flams[i].MarkBurnedFromSave();
            }
        }

        // 7. Pochodnie, lustra, dźwignie, tarcze strzeleckie
        Dictionary<string, bool> torchMap = new Dictionary<string, bool>();
        for (int i = 0; i < data.torchStates.Count; i++) torchMap[data.torchStates[i].id] = data.torchStates[i].isLit;
        TorchLight2D[] torches = FindObjectsByType<TorchLight2D>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < torches.Length; i++)
        {
            if (torches[i] != null && torchMap.TryGetValue(GetPersistentId(torches[i].transform), out bool lit))
            {
                torches[i].SetLitFromSave(lit);
            }
        }

        Dictionary<string, SaveMirrorState> mirrorMap = new Dictionary<string, SaveMirrorState>();
        for (int i = 0; i < data.mirrorStates.Count; i++) mirrorMap[data.mirrorStates[i].id] = data.mirrorStates[i];
        RotatableMirror[] mirrors = FindObjectsByType<RotatableMirror>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < mirrors.Length; i++)
        {
            if (mirrors[i] != null && mirrorMap.TryGetValue(GetPersistentId(mirrors[i].transform), out SaveMirrorState ms))
            {
                mirrors[i].RestoreStateFromSave(ms.targetAngleZ, ms.snapIndex, ms.isTriggered);
            }
        }

        Dictionary<string, SaveSwitchState> switchMap = new Dictionary<string, SaveSwitchState>();
        for (int i = 0; i < data.switchStates.Count; i++) switchMap[data.switchStates[i].id] = data.switchStates[i];
        InteractableSwitch[] switches = FindObjectsByType<InteractableSwitch>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < switches.Length; i++)
        {
            if (switches[i] != null && switchMap.TryGetValue(GetPersistentId(switches[i].transform), out SaveSwitchState ss))
            {
                switches[i].RestoreStateFromSave(ss.isOn, ss.isLocked);
            }
        }

        Dictionary<string, bool> arrowTrigMap = new Dictionary<string, bool>();
        for (int i = 0; i < data.arrowTriggerStates.Count; i++) arrowTrigMap[data.arrowTriggerStates[i].id] = data.arrowTriggerStates[i].isOn;
        ArrowToggleTrigger[] arrowTrigs = FindObjectsByType<ArrowToggleTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < arrowTrigs.Length; i++)
        {
            if (arrowTrigs[i] != null && arrowTrigMap.TryGetValue(GetPersistentId(arrowTrigs[i].transform), out bool on))
            {
                arrowTrigs[i].RestoreStateFromSave(on);
            }
        }

        Dictionary<string, SaveDualTriggerState> dualMap = new Dictionary<string, SaveDualTriggerState>();
        for (int i = 0; i < data.dualTriggerStates.Count; i++) dualMap[data.dualTriggerStates[i].id] = data.dualTriggerStates[i];
        DualPlayerArrowTrigger[] dualTrigs = FindObjectsByType<DualPlayerArrowTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < dualTrigs.Length; i++)
        {
            if (dualTrigs[i] != null && dualMap.TryGetValue(GetPersistentId(dualTrigs[i].transform), out SaveDualTriggerState ds))
            {
                dualTrigs[i].RestoreStateFromSave(ds.isActivated, ds.p1Hit, ds.p2Hit);
            }
        }

        // 8. Drzwi (z ochroną bram niepokonanych bossów — zawsze otwarte przed wejściem na arenę!)
        Dictionary<string, bool> doorMap = new Dictionary<string, bool>();
        for (int i = 0; i < data.doorStates.Count; i++) doorMap[data.doorStates[i].id] = data.doorStates[i].isOpen;
        VerticalDoor[] doors = FindObjectsByType<VerticalDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < doors.Length; i++)
        {
            if (doors[i] == null) continue;
            if (undefeatedBossGates.Contains(doors[i]))
            {
                doors[i].SetStateImmediate(true);
                continue;
            }
            if (doorMap.TryGetValue(GetPersistentId(doors[i].transform), out bool open))
            {
                doors[i].SetStateImmediate(open);
            }
        }

        // 9. Bezpieczny start obu graczy na ostatnim aktywnym Checkpoincie z pełnym HP i Staminą!
        // Szukamy najpierw po dokładnym ID w hierarchii; jeśli hierarchia się zmieniła podczas Level Designu,
        // dopasowujemy najbliższy Checkpoint w promieniu 3.5u od zapisanych koordynatów, a w ostateczności
        // teleportujemy bezpośrednio na zapisane koordynaty!
        Checkpoint matchedCp = null;
        Checkpoint[] checkpoints = FindObjectsByType<Checkpoint>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        if (!string.IsNullOrEmpty(data.activeCheckpointId))
        {
            for (int i = 0; i < checkpoints.Length; i++)
            {
                if (checkpoints[i] != null && GetPersistentId(checkpoints[i].transform) == data.activeCheckpointId)
                {
                    matchedCp = checkpoints[i];
                    break;
                }
            }
        }

        if (matchedCp == null && data.hasActiveCheckpointPos)
        {
            Vector2 savedPos = new Vector2(data.activeCheckpointX, data.activeCheckpointY);
            float bestDistSq = 3.5f * 3.5f;
            for (int i = 0; i < checkpoints.Length; i++)
            {
                if (checkpoints[i] == null) continue;
                float dSq = ((Vector2)checkpoints[i].RespawnWorldPosition - savedPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    matchedCp = checkpoints[i];
                }
            }
        }

        if (matchedCp != null)
        {
            matchedCp.ActivateFromSave();
            Checkpoint.RespawnAllPlayersToActiveCheckpoint();
        }
        else if (data.hasActiveCheckpointPos)
        {
            Vector3 fallbackBase = new Vector3(data.activeCheckpointX, data.activeCheckpointY, 0f);
            PlayerVitals[] allVitals = FindObjectsByType<PlayerVitals>(FindObjectsSortMode.None);
            for (int i = 0; i < allVitals.Length; i++)
            {
                if (allVitals[i] == null) continue;
                PlayerController pc = allVitals[i].GetComponent<PlayerController>();
                float side = pc != null ? (pc.PlayerNumber == 1 ? -0.45f : 0.45f) : (i % 2 == 0 ? -0.45f : 0.45f);
                Vector3 slotPos = fallbackBase + new Vector3(side, 0f, 0f);
                allVitals[i].SetCheckpoint(slotPos);
                allVitals[i].RespawnAt(slotPos);
            }
        }
        else
        {
            Checkpoint.RespawnAllPlayersToActiveCheckpoint();
        }

        CoopSplitScreenCamera.SnapToPlayersImmediate();
    }

    private void ClearRuntimeCaches()
    {
        _runtimeBrokenWallIds.Clear();
        _runtimeBurnedFlammableIds.Clear();
        _runtimeCollectedCoinIds.Clear();
        _runtimePurchasedShopIds.Clear();
        _runtimeDefeatedBossIds.Clear();
        _runtimeCustomFlags.Clear();
    }
}
