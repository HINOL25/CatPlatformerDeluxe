using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Obsługiwane języki wbudowane w grę (z otwartą furtką na dowolne przyszłe języki przez JSON/RegisterLanguage!).
/// </summary>
public enum GameLanguage
{
    Polish = 0,
    English = 1,
    German = 2
}

[Serializable]
public class LocalizationJsonEntry
{
    public string key;
    public string value;
}

[Serializable]
public class LocalizationJsonTable
{
    public string languageCode;
    public string displayName;
    public List<LocalizationJsonEntry> entries = new List<LocalizationJsonEntry>();
}

/// <summary>
/// Centralny, rozszerzalny system lokalizacji gry (PL / EN / DE + furtka pod przyszłe języki w JSON).
///
/// JAK DZIAŁA:
/// - Przechowuje aktywny język lokalnie w PlayerPrefs ('Game_Language') — w trybie Steam Remote Play Together
///   oraz przyszłym Netcode nie zaburza autorytatywnej symulacji serwera.
/// - Po zmianie języka przez SetLanguage() lub CycleLanguage() natychmiast rozsyła zdarzenie OnLanguageChanged,
///   dzięki czemu Menu Główne, Menu Pauzy, HUD, Mapa, Sklep Noita, Banery, Podpowiedzi Interakcji i Etykiety
///   przełączają się NA ŻYWO bez przeładowywania sceny!
/// - Przy pierwszym uruchomieniu próbuje dopasować język systemu (PL / DE / EN), a domyślnie startuje po polsku.
///
/// JAK DODAĆ KOLEJNY JĘZYK W PRZYSZŁOŚCI (NP. FRANCUSKI / HISZPAŃSKI / JAPOŃSKI):
/// 1. Opcja A (bez zmian w kodzie): umieść plik 'StreamingAssets/Localization/fr.json' (lub 'Resources/Localization/fr.json')
///    z formatem LocalizationJsonTable i wywołaj LoadExternalLanguageFile("fr").
/// 2. Opcja B (w kodzie): dopisz nową wartość do enum GameLanguage oraz wpisy w RegisterBuiltInTables().
/// - Dla wygody w całym kodzie możesz korzystać z krótkiego aliasu: L.Get("klucz") oraz L.Format("klucz", arg0).
/// </summary>
public static class LocalizationManager
{
    private const string PrefLanguageCode = "Game_LanguageCode";

    public static event Action<GameLanguage> OnLanguageChanged;

    private static bool _initialized;
    private static string _currentCode = "pl";
    private static GameLanguage _currentLanguage = GameLanguage.Polish;

    private static readonly List<string> RegisteredCodes = new List<string>();
    private static readonly Dictionary<string, string> DisplayNames = new Dictionary<string, string>();
    private static readonly Dictionary<string, Dictionary<string, string>> Tables =
        new Dictionary<string, Dictionary<string, string>>();

    public static GameLanguage CurrentLanguage
    {
        get
        {
            EnsureInitialized();
            return _currentLanguage;
        }
    }

    public static string CurrentLanguageCode
    {
        get
        {
            EnsureInitialized();
            return _currentCode;
        }
    }

    public static string CurrentLanguageDisplayName
    {
        get
        {
            EnsureInitialized();
            return DisplayNames.TryGetValue(_currentCode, out string name) ? name : _currentCode.ToUpperInvariant();
        }
    }

    public static void SetLanguage(GameLanguage language)
    {
        EnsureInitialized();
        string code = LanguageToCode(language);
        SetLanguageByCode(code);
    }

    public static void SetLanguageByCode(string code)
    {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(code)) return;
        code = code.Trim().ToLowerInvariant();
        if (!Tables.ContainsKey(code))
        {
            TryLoadJsonOverride(code);
            if (!Tables.ContainsKey(code)) return;
        }

        _currentCode = code;
        _currentLanguage = CodeToLanguage(code);
        PlayerPrefs.SetString(PrefLanguageCode, _currentCode);
        PlayerPrefs.Save();

        OnLanguageChanged?.Invoke(_currentLanguage);
    }

    /// <summary>
    /// Przełącza na kolejny dostępny język (Polski -> English -> Deutsch -> ... -> Polski).
    /// </summary>
    public static void CycleLanguage()
    {
        EnsureInitialized();
        if (RegisteredCodes.Count == 0) return;
        int idx = RegisteredCodes.IndexOf(_currentCode);
        int next = (idx + 1) % RegisteredCodes.Count;
        SetLanguageByCode(RegisteredCodes[next]);
    }

    public static string Get(string key)
    {
        EnsureInitialized();
        if (string.IsNullOrEmpty(key)) return string.Empty;

        if (Tables.TryGetValue(_currentCode, out var activeTable) && activeTable.TryGetValue(key, out string val))
        {
            return val;
        }

        // Bezpieczny fallback kolejno do angielskiego i polskiego, aby nigdzie nie pojawił się pusty napis.
        if (Tables.TryGetValue("en", out var enTable) && enTable.TryGetValue(key, out string enVal))
        {
            return enVal;
        }
        if (Tables.TryGetValue("pl", out var plTable) && plTable.TryGetValue(key, out string plVal))
        {
            return plVal;
        }

        return key;
    }

    public static string Format(string key, params object[] args)
    {
        string template = Get(key);
        if (args == null || args.Length == 0) return template;
        try
        {
            return string.Format(template, args);
        }
        catch
        {
            return template;
        }
    }

    /// <summary>
    /// Furtka pod przyszłe języki (lub mody): rejestruje nowy język lub nadpisuje wybrane klucze w runtime.
    /// </summary>
    public static void RegisterCustomLanguage(string code, string displayName, Dictionary<string, string> entries)
    {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(code) || entries == null) return;
        code = code.Trim().ToLowerInvariant();

        if (!Tables.TryGetValue(code, out var dict))
        {
            dict = new Dictionary<string, string>();
            Tables[code] = dict;
            if (!RegisteredCodes.Contains(code)) RegisteredCodes.Add(code);
        }

        if (!string.IsNullOrWhiteSpace(displayName))
        {
            DisplayNames[code] = displayName;
        }

        foreach (var kv in entries)
        {
            if (!string.IsNullOrEmpty(kv.Key)) dict[kv.Key] = kv.Value;
        }
    }

    private static void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;

        RegisterBuiltInTables();
        TryLoadJsonOverride("pl");
        TryLoadJsonOverride("en");
        TryLoadJsonOverride("de");
        TryDiscoverStreamingAssetsLanguages();

        if (PlayerPrefs.HasKey(PrefLanguageCode))
        {
            string saved = PlayerPrefs.GetString(PrefLanguageCode, "pl").ToLowerInvariant();
            if (Tables.ContainsKey(saved))
            {
                _currentCode = saved;
                _currentLanguage = CodeToLanguage(saved);
                return;
            }
        }

        // Pierwsze uruchomienie: dopasowujemy język systemu (PL / DE / EN), domyślnie Polski.
        switch (Application.systemLanguage)
        {
            case SystemLanguage.German:
                _currentCode = "de";
                _currentLanguage = GameLanguage.German;
                break;
            case SystemLanguage.English:
                _currentCode = "en";
                _currentLanguage = GameLanguage.English;
                break;
            default:
                _currentCode = "pl";
                _currentLanguage = GameLanguage.Polish;
                break;
        }
    }

    private static void TryLoadJsonOverride(string code)
    {
        TextAsset res = Resources.Load<TextAsset>($"Localization/{code}");
        if (res != null && !string.IsNullOrEmpty(res.text))
        {
            ApplyJsonString(res.text, code);
        }

        string saPath = Path.Combine(Application.streamingAssetsPath, "Localization", $"{code}.json");
        if (File.Exists(saPath))
        {
            try
            {
                ApplyJsonString(File.ReadAllText(saPath, Encoding.UTF8), code);
            }
            catch { }
        }
    }

    private static void TryDiscoverStreamingAssetsLanguages()
    {
        string dir = Path.Combine(Application.streamingAssetsPath, "Localization");
        if (!Directory.Exists(dir)) return;

        try
        {
            string[] files = Directory.GetFiles(dir, "*.json");
            for (int i = 0; i < files.Length; i++)
            {
                string code = Path.GetFileNameWithoutExtension(files[i]).ToLowerInvariant();
                ApplyJsonString(File.ReadAllText(files[i], Encoding.UTF8), code);
            }
        }
        catch { }
    }

    private static void ApplyJsonString(string json, string fallbackCode)
    {
        try
        {
            LocalizationJsonTable table = JsonUtility.FromJson<LocalizationJsonTable>(json);
            if (table == null || table.entries == null) return;
            string code = string.IsNullOrWhiteSpace(table.languageCode) ? fallbackCode : table.languageCode.Trim().ToLowerInvariant();
            if (!Tables.TryGetValue(code, out var dict))
            {
                dict = new Dictionary<string, string>();
                Tables[code] = dict;
                if (!RegisteredCodes.Contains(code)) RegisteredCodes.Add(code);
            }
            if (!string.IsNullOrWhiteSpace(table.displayName)) DisplayNames[code] = table.displayName;
            for (int i = 0; i < table.entries.Count; i++)
            {
                var e = table.entries[i];
                if (e != null && !string.IsNullOrEmpty(e.key)) dict[e.key] = e.value;
            }
        }
        catch { }
    }

    private static string LanguageToCode(GameLanguage lang)
    {
        switch (lang)
        {
            case GameLanguage.English: return "en";
            case GameLanguage.German: return "de";
            default: return "pl";
        }
    }

    private static GameLanguage CodeToLanguage(string code)
    {
        switch (code)
        {
            case "en": return GameLanguage.English;
            case "de": return GameLanguage.German;
            default: return GameLanguage.Polish;
        }
    }

    private static void Add(string key, string pl, string en, string de)
    {
        Tables["pl"][key] = pl;
        Tables["en"][key] = en;
        Tables["de"][key] = de;
    }

    private static void RegisterBuiltInTables()
    {
        RegisteredCodes.Clear();
        RegisteredCodes.Add("pl");
        RegisteredCodes.Add("en");
        RegisteredCodes.Add("de");

        DisplayNames["pl"] = "Polski";
        DisplayNames["en"] = "English";
        DisplayNames["de"] = "Deutsch";

        Tables["pl"] = new Dictionary<string, string>();
        Tables["en"] = new Dictionary<string, string>();
        Tables["de"] = new Dictionary<string, string>();

        // --- OGÓLNE / STAN ---
        Add("common.on", "WŁ.", "ON", "AN");
        Add("common.off", "WYŁ.", "OFF", "AUS");
        Add("common.back", "POWRÓT", "BACK", "ZURÜCK");
        Add("common.cancel", "ANULUJ", "CANCEL", "ABBRECHEN");
        Add("common.language_btn", "Język: {0}", "Language: {0}", "Sprache: {0}");
        Add("common.saving", "Zapisywanie...", "Saving...", "Speichern...");
        Add("common.saved_slot", "Zapisano (Slot {0})", "Saved (Slot {0})", "Gespeichert (Slot {0})");

        // --- MENU GŁÓWNE ---
        Add("menu.subtitle",
            "Deluxe Definitive Diamont Edition  —  Lokalny Co-op i Steam Remote Play",
            "Deluxe Definitive Diamont Edition  —  Local Co-op & Steam Remote Play Ready",
            "Deluxe Definitive Diamont Edition  —  Lokaler Koop & Steam Remote Play");
        Add("menu.select_controls", "WYBIERZ TRYB STEROWANIA", "SELECT CONTROL MODE", "STEUERUNGSMODUS WÄHLEN");
        Add("menu.mode_remote_play", "1. Steam Remote Play Together (Auto Hot-Plug)", "1. Steam Remote Play Together (Auto Hot-Plug)", "1. Steam Remote Play Together (Auto Hot-Plug)");
        Add("menu.mode_shared_kb", "2. Dzielona Klawiatura (WASD + Strzałki)", "2. Shared Keyboard (WASD + Arrows)", "2. Geteilte Tastatur (WASD + Pfeile)");
        Add("menu.mode_kb_pad", "3. Klawiatura + Kontroler (1 Pad)", "3. Keyboard + Controller (1 Pad)", "3. Tastatur + Controller (1 Pad)");
        Add("menu.mode_two_pads", "4. Dwa Kontrolery (2 Pady)", "4. Two Controllers (2 Pads)", "4. Zwei Controller (2 Pads)");
        Add("menu.swap_p1_kb", "Role: P1 = Klawiatura, P2 = Pad  (Kliknij, aby zamienić)", "Role: P1 = Keyboard, P2 = Pad  (Click to Swap)", "Rollen: P1 = Tastatur, P2 = Pad  (Klicken zum Tauschen)");
        Add("menu.swap_p1_pad", "Role: P1 = Pad, P2 = Klawiatura  (Kliknij, aby zamienić)", "Role: P1 = Pad, P2 = Keyboard  (Click to Swap)", "Rollen: P1 = Pad, P2 = Tastatur  (Klicken zum Tauschen)");
        Add("menu.pads_ready", "Podłączone kontrolery: {0}  [Gotowe]", "Connected Controllers: {0}  [Ready]", "Verbundene Controller: {0}  [Bereit]");
        Add("menu.pads_need", "Podłączone kontrolery: {0}  [Podłącz kontroler(y)!]", "Connected Controllers: {0}  [Connect controller(s)!]", "Verbundene Controller: {0}  [Controller verbinden!]");
        Add("menu.audio_section", "USTAWIENIA AUDIO I JĘZYK", "AUDIO & LANGUAGE SETTINGS", "AUDIO- & SPRACHEINSTELLUNGEN");
        Add("menu.vol_master", "Ogólna: {0}%", "Master: {0}%", "Gesamt: {0}%");
        Add("menu.vol_sfx", "SFX: {0}%", "SFX: {0}%", "SFX: {0}%");
        Add("menu.vol_music", "Muzyka: {0}%", "Music: {0}%", "Musik: {0}%");
        Add("menu.play_coop", "GRAJ CO-OP (SLOTY ZAPISU)", "PLAY CO-OP (SAVE SLOTS)", "KOOP SPIELEN (SPEICHERSLOTS)");
        Add("menu.steam_online", "STEAM REMOTE PLAY / ONLINE", "STEAM REMOTE PLAY / ONLINE", "STEAM REMOTE PLAY / ONLINE");
        Add("menu.quit", "WYJDŹ", "QUIT", "BEENDEN");

        // --- PODSUMOWANIA STEROWANIA ---
        Add("ctrl.shared_kb",
            "P1 Kuro: WASD / Spacja / L-Shift / E   |   P2 Shiro: Strzałki / P-Shift / P-Ctrl / Enter",
            "P1 Kuro: WASD / Space / L-Shift / E   |   P2 Shiro: Arrows / R-Shift / R-Ctrl / Enter",
            "P1 Kuro: WASD / Leertaste / L-Shift / E   |   P2 Shiro: Pfeile / R-Shift / R-Strg / Enter");
        Add("ctrl.kb_pad_normal",
            "P1 Kuro: Klawiatura (WASD)   |   P2 Shiro: Pad #1 (Gałka + A / RT / B / Y)",
            "P1 Kuro: Keyboard (WASD)   |   P2 Shiro: Gamepad #1 (Stick + A / RT / B / Y)",
            "P1 Kuro: Tastatur (WASD)   |   P2 Shiro: Gamepad #1 (Stick + A / RT / B / Y)");
        Add("ctrl.kb_pad_swap",
            "P1 Kuro: Pad #1 (Gałka + A / RT / B / Y)   |   P2 Shiro: Klawiatura (Strzałki)",
            "P1 Kuro: Gamepad #1 (Stick + A / RT / B / Y)   |   P2 Shiro: Keyboard (Arrows)",
            "P1 Kuro: Gamepad #1 (Stick + A / RT / B / Y)   |   P2 Shiro: Tastatur (Pfeile)");
        Add("ctrl.two_pads",
            "P1 Kuro: Kontroler #1   |   P2 Shiro: Kontroler #2",
            "P1 Kuro: Gamepad #1   |   P2 Shiro: Gamepad #2",
            "P1 Kuro: Gamepad #1   |   P2 Shiro: Gamepad #2");
        Add("ctrl.rpt_2pads",
            "Steam Remote Play (Auto): P1 Kuro = Pad #1 (+WASD)   |   P2 Shiro = Pad #2 (Gość)",
            "Steam Remote Play (Auto): P1 Kuro = Pad #1 (+WASD)   |   P2 Shiro = Pad #2 (Guest)",
            "Steam Remote Play (Auto): P1 Kuro = Pad #1 (+WASD)   |   P2 Shiro = Pad #2 (Gast)");
        Add("ctrl.rpt_1pad_normal",
            "Steam Remote Play (Auto): P1 Kuro = Klawiatura (WASD)   |   P2 Shiro = Pad #1 / Strzałki (Gość)",
            "Steam Remote Play (Auto): P1 Kuro = Keyboard (WASD)   |   P2 Shiro = Pad #1 / Arrows (Guest)",
            "Steam Remote Play (Auto): P1 Kuro = Tastatur (WASD)   |   P2 Shiro = Pad #1 / Pfeile (Gast)");
        Add("ctrl.rpt_1pad_swap",
            "Steam Remote Play (Auto): P1 Kuro = Pad #1 (Host)   |   P2 Shiro = Klawiatura (Strzałki)",
            "Steam Remote Play (Auto): P1 Kuro = Pad #1 (Host)   |   P2 Shiro = Keyboard (Arrows)",
            "Steam Remote Play (Auto): P1 Kuro = Pad #1 (Host)   |   P2 Shiro = Tastatur (Pfeile)");
        Add("ctrl.rpt_0pads",
            "Steam Remote Play (Auto): P1 Kuro = WASD   |   P2 Shiro = Strzałki (podłącz pad, aby przypisać automatycznie!)",
            "Steam Remote Play (Auto): P1 Kuro = WASD   |   P2 Shiro = Arrows (plug in a controller to auto-bind!)",
            "Steam Remote Play (Auto): P1 Kuro = WASD   |   P2 Shiro = Pfeile (Controller verbinden für Auto-Zuweisung!)");

        // --- SLOTY ZAPISU ---
        Add("slots.title", "WYBIERZ SLOT ZAPISU", "SELECT SAVE SLOT", "SPEICHERSLOT WÄHLEN");
        Add("slots.subtitle",
            "Auto-zapis na Checkpointach, Kapliczkach, po Bossie i zakupach w Sklepie Noita (JSON)",
            "Auto-saves at Checkpoints, Shrines, Boss Defeats, and Noita Shop purchases (JSON)",
            "Automatisches Speichern an Checkpoints, Schreinen, nach Bossen und im Shop (JSON)");
        Add("slots.header_used", "SLOT {0}  —  {1}% UKOŃCZONO", "SLOT {0}  —  {1}% COMPLETE", "SLOT {0}  —  {1}% ABGESCHLOSSEN");
        Add("slots.header_empty", "SLOT {0}  —  PUSTY SLOT", "SLOT {0}  —  EMPTY SLOT", "SLOT {0}  —  LEERER SLOT");
        Add("slots.empty_desc",
            "Rozpocznij nową przygodę Kuro i Shiro od początku Biomu 1.",
            "Begin a new adventure for Kuro & Shiro from the start of Biome 1.",
            "Starte ein neues Abenteuer für Kuro & Shiro ab Beginn von Biom 1.");
        Add("slots.details",
            "Czas: {0}   •   Monety: {1}   •   Pokoje: {2}/{3}   •   Śmierci: {4}\nMoce: {5}   •   Zapis: {6}",
            "Time: {0}   •   Coins: {1}   •   Rooms: {2}/{3}   •   Deaths: {4}\nPowers: {5}   •   Saved: {6}",
            "Zeit: {0}   •   Münzen: {1}   •   Räume: {2}/{3}   •   Tode: {4}\nKräfte: {5}   •   Stand: {6}");
        Add("slots.powers_none", "Podstawowy łuk", "Basic Bow", "Standardbogen");
        Add("slots.continue", "KONTYNUUJ", "CONTINUE", "FORTSETZEN");
        Add("slots.new_game", "NOWA GRA", "NEW GAME", "NEUES SPIEL");
        Add("slots.delete", "USUŃ SLOT", "DELETE SLOT", "SLOT LÖSCHEN");
        Add("slots.resume_current", "KONTYNUUJ BIEŻĄCĄ SESJĘ (BEZ ZMIANY SLOTU)", "RESUME CURRENT SESSION (KEEP SLOT)", "AKTUELLE SITZUNG FORTSETZEN");
        Add("slots.confirm_title", "POTWIERDŹ USUNIĘCIE", "CONFIRM DELETE", "LÖSCHEN BESTÄTIGEN");
        Add("slots.confirm_body",
            "Czy na pewno chcesz trwale usunąć zapis ze Slotu {0}?\nTej operacji nie można cofnąć.",
            "Are you sure you want to permanently delete Slot {0}?\nThis action cannot be undone.",
            "Möchtest du Speicherslot {0} wirklich dauerhaft löschen?\nDies kann nicht rückgängig gemacht werden.");
        Add("slots.confirm_yes", "TAK, USUŃ", "YES, DELETE", "JA, LÖSCHEN");

        // --- STEAM REMOTE PLAY & NETCODE ---
        Add("steam.title", "STEAM REMOTE PLAY I NETCODE", "STEAM REMOTE PLAY & NETCODE", "STEAM REMOTE PLAY & NETCODE");
        Add("steam.sub",
            "Run-In-Background + Auto Hot-Plug padów (Remote Play Together) + gotowe złącza Steamworks / NGO",
            "Run-In-Background + Auto Hot-Plug Gamepads (Remote Play Together) + Steamworks / NGO hooks",
            "Run-In-Background + Auto Hot-Plug Controller (Remote Play Together) + Steamworks / NGO bereit");
        Add("steam.rpt_header",
            "STEAM REMOTE PLAY TOGETHER (WSPÓLNY EKRAN + HOT-PLUG)",
            "STEAM REMOTE PLAY TOGETHER (SHARED SCREEN + HOT-PLUG)",
            "STEAM REMOTE PLAY TOGETHER (GETEILTER BILDSCHIRM + HOT-PLUG)");
        Add("steam.start_rpt", "URUCHOM REMOTE PLAY TOGETHER", "START REMOTE PLAY TOGETHER", "REMOTE PLAY TOGETHER STARTEN");
        Add("steam.invite_friend", "ZAPROŚ ZNAJOMEGO STEAM", "INVITE STEAM FRIEND", "STEAM-FREUND EINLADEN");
        Add("steam.online_header",
            "ONLINE STEAM LOBBY / LAN NETCODE (ICoopNetworkTransport)",
            "ONLINE STEAM LOBBY / LAN NETCODE (ICoopNetworkTransport)",
            "ONLINE STEAM-LOBBY / LAN NETCODE (ICoopNetworkTransport)");
        Add("steam.host_ip", "Adres IP Hosta:", "Host IP Address:", "Host-IP-Adresse:");
        Add("steam.lan_port", "Port LAN:", "LAN Port:", "LAN-Port:");
        Add("steam.host_lobby", "UTWÓRZ LOBBY STEAM", "HOST STEAM LOBBY", "STEAM-LOBBY ERSTELLEN");
        Add("steam.host_lan", "HOSTUJ LAN", "HOST LAN", "LAN HOSTEN");
        Add("steam.join_lan", "DOŁĄCZ LAN", "JOIN LAN", "LAN BEITRETEN");
        Add("steam.back_main", "POWRÓT DO MENU GŁÓWNEGO", "BACK TO MAIN MENU", "ZURÜCK ZUM HAUPTMENÜ");
        Add("steam.status_offline_ready",
            "Gotowe pod Steam Remote Play Together (Hot-Plug padów aktywny). Podepnij Steamworks.NET pod CoopNet.SteamBridge dla nakładki zaproszeń.",
            "Ready for Steam Remote Play Together (Hot-Plug active). Connect Steamworks.NET to CoopNet.SteamBridge for in-game Steam invite overlay.",
            "Bereit für Steam Remote Play Together (Hot-Plug aktiv). Verbinde Steamworks.NET mit CoopNet.SteamBridge für das Steam-Einladungs-Overlay.");
        Add("steam.status_invite_hint",
            "Zaproszenie Remote Play Together: uruchom grę przez Steam (Shift+Tab -> Remote Play Together) lub podepnij Steamworks.NET pod CoopNet.SteamBridge.",
            "Remote Play Together invite: launch via Steam (Shift+Tab -> Remote Play Together) or connect Steamworks.NET to CoopNet.SteamBridge.",
            "Remote Play Together Einladung: Über Steam starten (Shift+Tab -> Remote Play Together) oder Steamworks.NET mit CoopNet.SteamBridge verbinden.");
        Add("steam.status_lobby_stub",
            "[Steam Lobby] Przygotowano lobby ({0} graczy). Podepnij Steamworks.NET + NGO/SteamNetworkingSockets pod CoopNet.SteamBridge.",
            "[Steam Lobby] Prepared lobby ({0} players). Connect Steamworks.NET + NGO/SteamNetworkingSockets to CoopNet.SteamBridge.",
            "[Steam-Lobby] Lobby vorbereitet ({0} Spieler). Verbinde Steamworks.NET + NGO/SteamNetworkingSockets mit CoopNet.SteamBridge.");

        // --- MENU PAUZY ---
        Add("pause.title", "PAUZA", "PAUSED", "PAUSE");
        Add("pause.resume", "Wznów grę", "Resume", "Fortsetzen");
        Add("pause.save_slot", "Zapisz grę (Slot {0})", "Save Game (Slot {0})", "Spiel speichern (Slot {0})");
        Add("pause.save_dev", "Zapisz grę (Sesja testowa)", "Save Game (Dev Session)", "Speichern (Testmodus)");
        Add("pause.world_map", "Mapa Świata (M)", "World Map (M)", "Weltkarte (M)");
        Add("pause.checkpoint", "Wróć na Checkpoint", "Return to Checkpoint", "Zum Checkpoint zurück");
        Add("pause.split_screen", "Dynamiczny Split-Screen: {0}", "Dynamic Split-Screen: {0}", "Dynamischer Split-Screen: {0}");
        Add("pause.visibility", "Dynamiczna widoczność: {0}", "Dynamic Visibility: {0}", "Dynamische Sichtweite: {0}");
        Add("pause.bow_stamina", "Stamina przy łuku: {0}", "Bow Draw Stamina: {0}", "Bogen-Ausdauer: {0}");
        Add("pause.sfx_vol", "Głośność SFX: {0}%", "SFX Volume: {0}%", "SFX-Lautstärke: {0}%");
        Add("pause.solo_dev", "Tryb Solo Dev (F1): {0}", "Solo Dev Mode (F1): {0}", "Solo-Dev-Modus (F1): {0}");
        Add("pause.labels", "Opisy obiektów (F9): {0}", "Object Labels (F9): {0}", "Objekt-Etiketten (F9): {0}");
        Add("pause.main_menu", "Menu Główne / Sloty", "Main Menu / Save Slots", "Hauptmenü / Speicherslots");
        Add("pause.restart", "Zrestartuj scenę", "Restart Scene", "Szene neu starten");

        // --- HUD I MAPA ŚWIATA ---
        Add("hud.coins", "MONETY: {0}", "COINS: {0}", "MÜNZEN: {0}");
        Add("hud.downed", "POWALONY ({0:0.0}s)", "DOWNED ({0:0.0}s)", "AM BODEN ({0:0.0}s)");
        Add("hud.arrow_label", "Strzała: {0}", "Arrow: {0}", "Pfeil: {0}");
        Add("hud.revives", "[Wskrz: {0}/{1}]", "[Revive: {0}/{1}]", "[Wiederb: {0}/{1}]");
        Add("hud.footer",
            "P1: WASD / Spacja / L-Shift / E   ||   P2: Strzałki / P-Shift / P-Ctrl / Enter   ||   PAD: Gałka+A Skok / RT-X Strzał / B-LT Dash / Y Interakcja / LB-RB Strzały   ||   Mapa: M   ||   Pauza: ESC / Start",
            "P1: WASD / Space / L-Shift / E   ||   P2: Arrows / R-Shift / R-Ctrl / Enter   ||   PAD: Stick+A Jump / RT-X Shoot / B-LT Dash / Y Interact / LB-RB Arrows   ||   Map: M   ||   Pause: ESC / Start",
            "P1: WASD / Leertaste / L-Shift / E   ||   P2: Pfeile / R-Shift / R-Strg / Enter   ||   PAD: Stick+A Sprung / RT-X Schuss / B-LT Dash / Y Interaktion / LB-RB Pfeile   ||   Karte: M   ||   Pause: ESC / Start");
        Add("arrow.Standard", "Standardowa", "Standard", "Standard");
        Add("arrow.Heavy", "Ciężka", "Heavy", "Schwer");
        Add("arrow.Grapple", "Z linką", "Grapple", "Enterhaken");
        Add("arrow.ArmorPiercing", "Przebijająca", "Armor-Piercing", "Panzerbrechend");
        Add("arrow.Fire", "Ognista", "Fire", "Feuer");

        Add("map.stats",
            "POSTĘP: {0}%   |   ODKRYTE POKOJE: {1}/{2}   |   MONETY: {3}   |   CZAS: {4}   |   ŚMIERCI: {5}   |   {6}",
            "PROGRESS: {0}%   |   ROOMS: {1}/{2}   |   COINS: {3}   |   TIME: {4}   |   DEATHS: {5}   |   {6}",
            "FORTSCHRITT: {0}%   |   RÄUME: {1}/{2}   |   MÜNZEN: {3}   |   ZEIT: {4}   |   TODE: {5}   |   {6}");
        Add("map.slot_tag", "SLOT {0}", "SLOT {0}", "SLOT {0}");
        Add("map.dev_tag", "SESJA TESTOWA", "DEV SESSION", "TESTMODUS");
        Add("map.legend",
            "NIEBIESKI: P1 Kuro   |   ZŁOTY: P2 Shiro   |   ZIELONY: Checkpoint   |   CYJAN: Kapliczka   |   ŻÓŁTY: Sklep   |   CZERWONA RAMKA: Boss   |   [M / Select]: Zamknij",
            "BLUE: P1 Kuro   |   GOLD: P2 Shiro   |   GREEN: Checkpoint   |   CYAN: Shrine   |   YELLOW: Shop   |   RED BORDER: Boss   |   [M / Select]: Close",
            "BLAU: P1 Kuro   |   GOLD: P2 Shiro   |   GRÜN: Checkpoint   |   CYAN: Schrein   |   GELB: Shop   |   ROTER RAHMEN: Boss   |   [M / Select]: Schließen");

        // --- BOSS ---
        Add("boss.chimera_name", "CHIMERA ZMIERZCHU", "TWIN-PHASE CHIMERA", "ZWILLINGSPHASEN-CHIMÄRE");
        Add("boss.polarity_kuro", "TARCZA: ATAKUJE KURO (P1)!", "SHIELD: KURO (P1) CAN ATTACK!", "SCHILD: KURO (P1) GREIFT AN!");
        Add("boss.polarity_shiro", "TARCZA: ATAKUJE SHIRO (P2)!", "SHIELD: SHIRO (P2) CAN ATTACK!", "SCHILD: SHIRO (P2) GREIFT AN!");
        Add("boss.defeated_title", "POKONANO: {0}", "DEFEATED: {0}", "BESIEGT: {0}");
        Add("boss.defeated_sub",
            "Skrót do Huba i nowa kapliczka zostały otwarte!",
            "The shortcut to the Hub and a new Shrine have opened!",
            "Abkürzung zum Hub und ein neuer Schrein wurden geöffnet!");

        // --- SKLEP NOITA ---
        Add("shop.sold", "WYKUPIONE", "SOLD OUT", "VERKAUFT");
        Add("shop.prompt_buy", "Kup: {0} ({1} monet)", "Buy: {0} ({1} coins)", "Kaufen: {0} ({1} Münzen)");
        Add("shop.prompt_poor", "{0} — brak monet ({1}/{2})", "{0} — need coins ({1}/{2})", "{0} — zu wenig Münzen ({1}/{2})");
        Add("shop.banner_bought", "ZAKUPIONO: {0}", "PURCHASED: {0}", "GEKAUFT: {0}");
        Add("shop.tag_hp", "+25 HP", "+25 HP", "+25 LP");
        Add("shop.tag_stamina", "+40% STAMINA", "+40% STAMINA", "+40% AUSDAUER");
        Add("shop.tag_dmg", "+25% DMG", "+25% DMG", "+25% SCHADEN");
        Add("shop.tag_arrow", "+1 STRZAŁA", "+1 ARROW", "+1 PFEIL");
        Add("shop.title_hp", "Serce Witalności (+25 Max HP)", "Vitality Heart (+25 Max HP)", "Herz der Vitalität (+25 Max LP)");
        Add("shop.desc_hp", "Oba koty otrzymują +25 maksymalnego zdrowia i natychmiastowe uleczenie!", "Both cats gain +25 Max Health and instant healing!", "Beide Katzen erhalten +25 maximale LP und sofortige Heilung!");
        Add("shop.title_stamina", "Zwinna Łapa (+40% Staminy i Łuku)", "Nimble Paw (+40% Stamina & Bow)", "Flinke Pfote (+40% Ausdauer & Bogen)");
        Add("shop.desc_stamina", "Regeneracja staminy +40% szybciej, a łuk ładuje się o 20% sprawniej!", "Stamina regenerates 40% faster and bow draws 20% quicker!", "Ausdauer regeneriert 40% schneller und der Bogen spannt 20% schneller!");
        Add("shop.title_dmg", "Ostre Groty (+25% Obrażeń Strzał)", "Keen Broadheads (+25% Arrow DMG)", "Scharfe Spitzen (+25% Pfeilschaden)");
        Add("shop.desc_dmg", "Wszystkie strzały Kuro i Shiro zadają o 25% większe obrażenia!", "All Kuro & Shiro arrows deal 25% more damage!", "Alle Pfeile von Kuro & Shiro verursachen 25% mehr Schaden!");
        Add("shop.title_arrow", "Pojemny Kołczan (+1 Aktywna Strzała)", "Expanded Quiver (+1 Active Arrow)", "Großer Köcher (+1 Aktiver Pfeil)");
        Add("shop.desc_arrow", "Limit wbitych strzał na gracza wzrasta z 3 do 4 naraz!", "Active arrow limit per player increases from 3 to 4!", "Aktive Pfeile pro Spieler steigen von 3 auf 4!");

        // --- BANERY I ZDARZENIA ---
        Add("banner.new_game_title", "NOWA PRZYGODA — SLOT {0}", "NEW ADVENTURE — SLOT {0}", "NEUES ABENTEUER — SLOT {0}");
        Add("banner.new_game_sub", "Kuro i Shiro wyruszają w drogę!", "Kuro & Shiro set out on their journey!", "Kuro & Shiro brechen auf!");
        Add("banner.loaded_title", "WCZYTANO SLOT {0}", "LOADED SLOT {0}", "SLOT {0} GELADEN");
        Add("banner.loaded_sub", "Postęp: {0}%  •  Monety: {1}  •  Czas: {2}", "Progress: {0}%  •  Coins: {1}  •  Time: {2}", "Fortschritt: {0}%  •  Münzen: {1}  •  Zeit: {2}");
        Add("banner.dev_session_title", "SESJA TESTOWA (BEZ SLOTU)", "DEV SESSION (NO SLOT)", "TESTMODUS (KEIN SLOT)");
        Add("banner.dev_session_sub", "Otwórz Menu Główne i wybierz Slot 1–3, aby włączyć zapis JSON.", "Open Main Menu and pick Slot 1–3 to enable JSON saving.", "Öffne das Hauptmenü und wähle Slot 1–3 für JSON-Speicherung.");
        Add("banner.area_discovered_title", "ODKRYTO NOWY OBSZAR", "NEW AREA DISCOVERED", "NEUES GEBIET ENTDECKT");
        Add("banner.area_discovered_sub", "Mapa świata (M) została zaktualizowana.", "World Map (M) updated.", "Weltkarte (M) aktualisiert.");
        Add("banner.ability_unlocked_title", "ODBLOKOWANO: {0}", "UNLOCKED: {0}", "FREIGESCHALTET: {0}");
        Add("banner.ability_unlocked_sub", "Nowa umiejętność aktywna dla obu kotów!", "New ability active for both cats!", "Neue Fähigkeit für beide Katzen aktiv!");
        Add("banner.pad_connected", "PODŁĄCZONO KONTROLER", "CONTROLLER CONNECTED", "CONTROLLER VERBUNDEN");
        Add("banner.pad_disconnected", "ODŁĄCZONO KONTROLER", "CONTROLLER DISCONNECTED", "CONTROLLER GETRENNT");
        Add("banner.pad_count_sub", "Aktywne pady: {0}  •  {1}", "Active pads: {0}  •  {1}", "Aktive Pads: {0}  •  {1}");

        // --- UMIEJĘTNOŚCI (KAPLICZKI) ---
        Add("ability.WallJump", "WALL JUMP (Skok od ścian)", "WALL JUMP", "WANDSPRUNG (Wall Jump)");
        Add("ability.DoubleJump", "DOUBLE JUMP (Podwójny skok)", "DOUBLE JUMP", "DOPPELSPRUNG (Double Jump)");
        Add("ability.Dash", "DASH (Zryw)", "DASH", "SPRINT-STOSS (Dash)");
        Add("ability.HeavyArrow", "CIĘŻKA STRZAŁA", "HEAVY ARROW", "SCHWERER PFEIL");
        Add("ability.GrappleArrow", "STRZAŁA Z LINKĄ", "GRAPPLE ARROW", "ENTERHAKEN-PFEIL");
        Add("ability.ArmorPiercingArrow", "STRZAŁA PRZEBIJAJĄCA", "ARMOR-PIERCING ARROW", "PANZERBRECHENDER PFEIL");
        Add("ability.FireArrow", "OGNISTA STRZAŁA", "FIRE ARROW", "FEUERPFEIL");
        Add("ability.AllAbilities", "WSZYSTKIE UMIEJĘTNOŚCI", "ALL ABILITIES", "ALLE FÄHIGKEITEN");

        // --- PODPOWIEDZI INTERAKCJI ---
        Add("prompt.interact", "Interakcja", "Interact", "Interagieren");
        Add("prompt.checkpoint", "Ustaw Checkpoint", "Set Checkpoint", "Checkpoint setzen");
        Add("prompt.wait_partner", "Czekaj na partnera! (Oboje w zasięgu)", "Wait for partner! (Both in range)", "Auf Partner warten! (Beide in Reichweite)");
        Add("prompt.unlock", "Odblokuj: {0}", "Unlock: {0}", "Freischalten: {0}");
        Add("prompt.rotate_mirror", "Obróć lustro", "Rotate Mirror", "Spiegel drehen");
        Add("prompt.lever_on", "Pociągnij dźwignię (WŁ.)", "Pull Lever (ON)", "Hebel ziehen (AN)");
        Add("prompt.lever_off", "Pociągnij dźwignię (WYŁ.)", "Pull Lever (OFF)", "Hebel ziehen (AUS)");
        Add("prompt.light_torch", "Zapal pochodnię", "Light Torch", "Fackel entzünden");
        Add("prompt.revive", "Wskrześ ({0:0.0}s)", "Revive ({0:0.0}s)", "Wiederbeleben ({0:0.0}s)");

        // --- ETYKIETY ŚWIATA (WorldObjectLabel) ---
        Add("lbl.shrine", "KAPLICZKA\n({0})", "SHRINE\n({0})", "SCHREIN\n({0})");
        Add("lbl.checkpoint", "CHECKPOINT\n(Zapis, HP i wskrzeszenie)", "CHECKPOINT\n(Save, HP & Revive)", "CHECKPOINT\n(Speichern, LP & Wiederb.)");
        Add("lbl.health_pickup", "LECZNICZA KULA\n(+{0} HP)", "HEAL ORB\n(+{0} HP)", "HEILKUGEL\n(+{0} LP)");
        Add("lbl.rot_mirror", "OBROTOWE LUSTRO\n(Obróć: E / Enter)", "ROTATABLE MIRROR\n(Rotate: E / Enter)", "DREHSPIEGEL\n(Drehen: E / Enter)");
        Add("lbl.mirror", "LUSTRO\n(Odbija strzały)", "MIRROR\n(Reflects arrows)", "SPIEGEL\n(Reflektiert Pfeile)");
        Add("lbl.sticky", "ŚCIANA NA STRZAŁY\n(Strzały się wbijają)", "STICKY WALL\n(Arrows stick here)", "HAFTWAND\n(Pfeile bleiben stecken)");
        Add("lbl.breakable", "KRUCHA ŚCIANA\n(Zniszcz Dashem)", "BREAKABLE WALL\n(Smash with Dash)", "BRÜCHIGE WAND\n(Mit Dash zerstören)");
        Add("lbl.flammable", "PALNA BARIERA\n(Strzała Ognia)", "FLAMMABLE BARRIER\n(Fire Arrow)", "BRENNBARE BARRIERE\n(Feuerpfeil)");
        Add("lbl.neutral", "ZWYKŁA ŚCIANA\n(Strzały nie zostają)", "SOLID WALL\n(Arrows deflect)", "MASSIVE WAND\n(Pfeile prallen ab)");
        Add("lbl.phase_platform", "PLATFORMA {0}", "{0} PLATFORM", "{0} PLATTFORM");
        Add("lbl.phase_barrier", "BARIERA {0}\n(Przejdzie tylko {0})", "{0} BARRIER\n(Only {0} passes)", "{0} BARRIERE\n(Nur {0} passiert)");
        Add("lbl.phase_block", "BLOKADA {0}", "{0} BLOCKER", "{0} SPERRE");
        Add("lbl.lever", "DŹWIGNIA\n(Przełącz: E / Enter)", "LEVER\n(Pull: E / Enter)", "HEBEL\n(Ziehen: E / Enter)");
        Add("lbl.plate", "PŁYTA NACISKOWA\n(2 Koty / Ciężka Strzała)", "PRESSURE PLATE\n(2 Cats / Heavy Arrow)", "DRUCKPLATTE\n(2 Katzen / Schwerer Pfeil)");
        Add("lbl.dual_target", "TARCZA CO-OP\n(Trafią P1 + P2)", "CO-OP TARGET\n(Hit by P1 + P2)", "KOOP-ZIEL\n(Treffer P1 + P2)");
        Add("lbl.target_ricochet", "TARCZA (WYMAGA ODBICIA!)\nOdbij strzałę od lustra", "TARGET (RICOCHET ONLY!)\nBounce off mirror", "ZIEL (ABPRALLER NÖTIG!)\nAm Spiegel abprallen");
        Add("lbl.target_aim", "TARCZA STRZELECKA\n(Wyceluj z trajektorią)", "ARROW TARGET\n(Aim with trajectory)", "PFEILZIEL\n(Mit Flugbahn zielen)");
        Add("lbl.target_basic", "TARCZA STRZELECKA\n(Traf strzałą)", "ARROW TARGET\n(Shoot with arrow)", "PFEILZIEL\n(Mit Pfeil treffen)");
        Add("lbl.jumppad", "TRAMPOLINA\n(Wysoki skok)", "JUMP PAD\n(High boost)", "SPRUNGFELD\n(Hoher Sprung)");
        Add("lbl.wind_gen", "GENERATOR WIATRU\n(Unosi koty i strzały)", "WIND GENERATOR\n(Lifts cats & arrows)", "WINDGENERATOR\n(Hebt Katzen & Pfeile)");
        Add("lbl.wind_zone", "STREFA WIATRU", "WIND ZONE", "WINDZONE");
        Add("lbl.oneway", "PLATFORMA\n(Wskocz od dołu)", "ONE-WAY PLATFORM\n(Jump from below)", "PLATTFORM\n(Von unten springen)");
        Add("lbl.moving", "RUCHOMA PLATFORMA", "MOVING PLATFORM", "BEWEGLICHE PLATTFORM");
        Add("lbl.door", "BRAMA", "GATE", "TOR");
        Add("lbl.boss", "BOSS: CHIMERA ZMIERZCHU\n(Tarcza Kuro / Shiro)", "BOSS: TWIN-PHASE CHIMERA\n(Kuro / Shiro Shield)", "BOSS: ZWILLINGSPHASEN-CHIMÄRE\n(Kuro / Shiro Schild)");
        Add("lbl.enemy_shield", "WRÓG Z TARCZĄ\n(Atakuj od tyłu!)", "SHIELDED ENEMY\n(Attack from behind!)", "SCHILD-GEGNER\n(Von hinten angreifen!)");
        Add("lbl.enemy_fly", "WRÓG LATAJĄCY", "FLYING ENEMY", "FLIEGENDER GEGNER");
        Add("lbl.enemy_patrol", "WRÓG PATROLUJĄCY", "PATROL ENEMY", "PATROUILLEN-GEGNER");
        Add("lbl.torch_unlit", "ZGASZONA POCHODNIA\n(Zapal: E / Enter / Ogień)", "UNLIT TORCH\n(Light: E / Enter / Fire)", "ERLOSCHENE FACKEL\n(Zünden: E / Enter / Feuer)");
        Add("lbl.pit", "PRZEPAŚĆ", "ABYSS", "ABGRUND");
        Add("lbl.spikes", "KOLCE", "SPIKES", "STACHELN");
        Add("lbl.coin_p1", "MONETA (KURO P1)", "COIN (KURO P1)", "MÜNZE (KURO P1)");
        Add("lbl.coin_p2", "MONETA (SHIRO P2)", "COIN (SHIRO P2)", "MÜNZE (SHIRO P2)");
        Add("lbl.coin", "MONETA", "COIN", "MÜNZE");
    }
}

/// <summary>
/// Krótki alias statyczny dla LocalizationManager (L.Get("klucz"), L.Format("klucz", arg0)).
/// </summary>
public static class L
{
    public static string Get(string key) => LocalizationManager.Get(key);
    public static string Format(string key, params object[] args) => LocalizationManager.Format(key, args);
}
