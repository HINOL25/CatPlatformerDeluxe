using System.Collections;
using UnityEngine;

/// <summary>
/// Globalny menedżer efektu Hitstop (krótkiego zamrożenia klatki przy obrażeniach, rozbiciu ściany lub bloku tarczą).
/// Nadaje uderzeniom wyraźny ciężar i poprawia Game Feel (inspiracja: Celeste / Hollow Knight).
///
/// JAK DZIAŁA:
/// - Wywołanie statyczne HitstopManager.Trigger(duration) na ułamek sekundy ustawia Time.timeScale = 0
///   (lub bardzo niską wartość), czeka w czasie rzeczywistym (WaitForSecondsRealtime), a potem przywraca Time.timeScale = 1.
/// - Jest w 100% bezpieczny dla Menu Pauzy: jeśli gra jest zapauzowana (PauseMenuController.IsPaused),
///   Hitstop NIE uruchamia się i nigdy przypadkiem nie odpauzuje gry!
/// - Jeśli obiekt z tym skryptem nie istnieje na scenie, tworzy się automatycznie przy pierwszym wywołaniu.
///
/// JAK EDYTOWAĆ:
/// - Możesz dodać ten komponent na obiekt 'GameUI', aby regulować 'Enabled' oraz domyślne czasy trwania w Inspektorze.
/// - Zmień 'Default Damage Hitstop' (np. 0.05–0.08s) albo wyłącz globalnie odznaczając 'Enable Hitstop'.
/// </summary>
public class HitstopManager : MonoBehaviour
{
    private static HitstopManager _instance;

    [Header("Ustawienia Hitstop")]
    [Tooltip("Globalny przełącznik efektu zamrożenia klatki (Hitstop).")]
    [SerializeField] private bool enableHitstop = true;

    [Tooltip("Domyślny czas zamrożenia (w sekundach) przy otrzymaniu obrażeń przez gracza.")]
    [Range(0f, 0.25f)]
    [SerializeField] private float playerDamageHitstop = 0.065f;

    [Tooltip("Domyślny czas zamrożenia (w sekundach) przy trafieniu przeciwnika lub rozbiciu kruchej ściany.")]
    [Range(0f, 0.25f)]
    [SerializeField] private float enemyHitHitstop = 0.045f;

    [Tooltip("Minimalna skala czasu podczas Hitstopu (0 = pełna pauza klatki, 0.05 = ultra-slow-mo).")]
    [Range(0f, 0.2f)]
    [SerializeField] private float hitstopTimeScale = 0f;

    private Coroutine _activeRoutine;
    private float _remainingRealtime;
    private bool _isHitstopActive;
    private PauseMenuController _pauseMenu;

    public static bool IsHitstopActive => _instance != null && _instance._isHitstopActive;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(this);
            return;
        }

        _instance = this;
        _pauseMenu = FindFirstObjectByType<PauseMenuController>();
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            if (_isHitstopActive && !IsGamePaused())
            {
                Time.timeScale = 1f;
            }
            _instance = null;
        }
    }

    /// <summary>
    /// Wywołuje Hitstop o podanym czasie trwania (w sekundach rzeczywistych).
    /// </summary>
    public static void Trigger(float duration)
    {
        if (duration <= 0.001f) return;

        HitstopManager mgr = EnsureInstance();
        if (mgr == null || !mgr.enableHitstop) return;
        mgr.StartOrExtendHitstop(duration);
    }

    /// <summary>
    /// Skrót dla obrażeń gracza (używa wartości 'playerDamageHitstop' z Inspektora).
    /// </summary>
    public static void TriggerPlayerDamage()
    {
        HitstopManager mgr = EnsureInstance();
        if (mgr != null && mgr.enableHitstop)
        {
            mgr.StartOrExtendHitstop(mgr.playerDamageHitstop);
        }
    }

    /// <summary>
    /// Skrót dla trafienia przeciwnika lub zniszczenia przeszkody (używa 'enemyHitHitstop' z Inspektora).
    /// </summary>
    public static void TriggerEnemyHit()
    {
        HitstopManager mgr = EnsureInstance();
        if (mgr != null && mgr.enableHitstop)
        {
            mgr.StartOrExtendHitstop(mgr.enemyHitHitstop);
        }
    }

    private static HitstopManager EnsureInstance()
    {
        if (_instance != null) return _instance;

        _instance = FindFirstObjectByType<HitstopManager>();
        if (_instance != null) return _instance;

        GameObject go = new GameObject("HitstopManager");
        _instance = go.AddComponent<HitstopManager>();
        return _instance;
    }

    private bool IsGamePaused()
    {
        if (_pauseMenu == null)
        {
            _pauseMenu = FindFirstObjectByType<PauseMenuController>();
        }
        return _pauseMenu != null && _pauseMenu.IsPaused;
    }

    private void StartOrExtendHitstop(float duration)
    {
        if (IsGamePaused())
        {
            return;
        }

        _remainingRealtime = Mathf.Max(_remainingRealtime, duration);

        if (_activeRoutine == null)
        {
            _activeRoutine = StartCoroutine(HitstopCoroutine());
        }
    }

    private IEnumerator HitstopCoroutine()
    {
        _isHitstopActive = true;
        Time.timeScale = hitstopTimeScale;

        while (_remainingRealtime > 0f)
        {
            if (IsGamePaused())
            {
                // Jeśli gracz otworzył pauzę podczas Hitstopu, oddajemy kontrolę nad Time.timeScale menu pauzy.
                _remainingRealtime = 0f;
                _isHitstopActive = false;
                _activeRoutine = null;
                yield break;
            }

            _remainingRealtime -= Time.unscaledDeltaTime;
            yield return null;
        }

        _isHitstopActive = false;
        _activeRoutine = null;

        if (!IsGamePaused())
        {
            Time.timeScale = 1f;
        }
    }
}
