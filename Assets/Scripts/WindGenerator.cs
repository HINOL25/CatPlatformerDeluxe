using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Generator wiatru (dmuchawa / wentylator) sterujący jedną lub wieloma strefami WindZone2D.
/// Obsługuje tryb ciągły (AlwaysOn), cykliczny z telegrafem przed podmuchem (Pulsed — gotowy wzorzec do przyszłego przeciwnika!)
/// oraz uruchamiany triggerem (TriggerOnly). Może być również ręcznie przełączany przez gracza (IInteractable) lub dźwignię (ITriggerable).
///
/// JAK DZIAŁA:
/// - W trybie 'Pulsed' generator wykonuje cykl: Pause -> Telegraph (pulsuje i ostrzega przed podmuchem) -> Blowing (włącza WindZone2D).
/// - Jeśli 'controlledZone' jest puste, automatycznie odnajduje WindZone2D w dzieciach (lub tworzy je na starcie).
/// - Udostępnia proste API: StartBlowing(), StopBlowing(), TriggerSingleGust(telegraph, duration), SetWindDirection(dir),
///   dzięki czemu w przyszłości dowolny przeciwnik (np. WindSpiritEnemy) może używać WindGeneratora bezpośrednio jako swojego ataku!
///
/// JAK EDYTOWAĆ:
/// - Wybierz 'Mode': AlwaysOn (ciągły wiatr), Pulsed (dmucha cyklicznie z ostrzeżeniem), TriggerOnly (działa po przełączeniu dźwignią/płytą).
/// - Obróć cały obiekt WindGenerator (Rotation Z), aby zmienić kierunek dmuchania (strefa WindZone2D obróci się razem z nim!).
/// - Dopasuj 'Telegraph Duration', 'Blow Duration' i 'Pause Duration' dla trybu Pulsed.
/// </summary>
public class WindGenerator : MonoBehaviour, ITriggerable, IInteractable
{
    public enum WindMode
    {
        AlwaysOn,
        Pulsed,
        TriggerOnly
    }

    public enum GeneratorState
    {
        Idle,
        Telegraph,
        Blowing
    }

    [Header("Tryb pracy generatora")]
    [SerializeField] private WindMode mode = WindMode.Pulsed;

    [Tooltip("Czy generator jest włączony (można przełączać dźwignią, płytą naciskową lub interakcją).")]
    [SerializeField] private bool isPoweredOn = true;

    [Tooltip("Czy gracz może włączać/wyłączać generator bezpośrednio przyciskiem Interakcji (E / Enter / Y).")]
    [SerializeField] private bool allowManualInteract = true;

    [Header("Cykl podmuchów (dla trybu Pulsed i ataków przyszłego wroga)")]
    [Tooltip("Czas ostrzeżenia (drganie/rozgrzewanie) przed rozpoczęciem podmuchu.")]
    [Min(0f)]
    [SerializeField] private float telegraphDuration = 0.65f;

    [Tooltip("Jak długo trwa pojedynczy podmuch wiatru.")]
    [Min(0.1f)]
    [SerializeField] private float blowDuration = 2.5f;

    [Tooltip("Przerwa między kolejnymi podmuchami.")]
    [Min(0.1f)]
    [SerializeField] private float pauseDuration = 1.8f;

    [Header("Podpięta strefa wiatru (WindZone2D)")]
    [Tooltip("Strefa WindZone2D sterowana przez ten generator. Jeśli pusta, szuka w dzieciach lub tworzy domyślną.")]
    [SerializeField] private WindZone2D controlledZone;

    [Tooltip("Domyślny rozmiar i przesunięcie strefy, jeśli musi zostać utworzona automatycznie.")]
    [SerializeField] private Vector2 autoZoneSize = new Vector2(2.2f, 5.5f);
    [SerializeField] private Vector2 autoZoneLocalOffset = new Vector2(0f, 3.0f);

    [Header("Wygląd i Feedback")]
    [SerializeField] private SpriteRenderer visualRenderer;
    [SerializeField] private Color idleColor = new Color(0.38f, 0.44f, 0.52f, 1f);
    [SerializeField] private Color telegraphColor = new Color(1f, 0.78f, 0.30f, 1f);
    [SerializeField] private Color blowingColor = new Color(0.35f, 0.88f, 1f, 1f);

    [Header("Stan w trakcie gry (tylko do odczytu)")]
    [SerializeField] private GeneratorState currentState = GeneratorState.Idle;

    [Header("Zdarzenia (Events)")]
    public UnityEvent onTelegraphStarted;
    public UnityEvent onBlowStarted;
    public UnityEvent onBlowStopped;

    private float _stateTimer;
    private bool _singleGustActive;
    private float _singleGustBlowDuration;

    public GeneratorState CurrentState => currentState;
    public WindZone2D ControlledZone => controlledZone;
    public string InteractionPrompt => isPoweredOn ? "Turn Off Wind" : "Turn On Wind";

    private void Awake()
    {
        if (visualRenderer == null) visualRenderer = GetComponent<SpriteRenderer>();
        EnsureWindZone();
        ApplyInitialModeState();
    }

    private void Update()
    {
        if (Time.timeScale <= 0f) return;

        // Obsługa jednorazowego podmuchu wywołanego np. ze skryptu przyszłego przeciwnika.
        if (_singleGustActive)
        {
            _stateTimer -= Time.deltaTime;
            if (currentState == GeneratorState.Telegraph && _stateTimer <= 0f)
            {
                EnterState(GeneratorState.Blowing, _singleGustBlowDuration);
            }
            else if (currentState == GeneratorState.Blowing && _stateTimer <= 0f)
            {
                _singleGustActive = false;
                EnterState(GeneratorState.Idle, 0f);
            }

            UpdateVisualFeedback();
            return;
        }

        if (!isPoweredOn)
        {
            if (currentState != GeneratorState.Idle)
            {
                EnterState(GeneratorState.Idle, 0f);
            }
            UpdateVisualFeedback();
            return;
        }

        if (mode == WindMode.AlwaysOn || mode == WindMode.TriggerOnly)
        {
            if (currentState != GeneratorState.Blowing)
            {
                EnterState(GeneratorState.Blowing, 0f);
            }
        }
        else if (mode == WindMode.Pulsed)
        {
            _stateTimer -= Time.deltaTime;
            if (_stateTimer <= 0f)
            {
                switch (currentState)
                {
                    case GeneratorState.Idle:
                        if (telegraphDuration > 0.01f) EnterState(GeneratorState.Telegraph, telegraphDuration);
                        else EnterState(GeneratorState.Blowing, blowDuration);
                        break;
                    case GeneratorState.Telegraph:
                        EnterState(GeneratorState.Blowing, blowDuration);
                        break;
                    case GeneratorState.Blowing:
                        EnterState(GeneratorState.Idle, pauseDuration);
                        break;
                }
            }
        }

        UpdateVisualFeedback();
    }

    public bool CanInteract(PlayerController player)
    {
        return allowManualInteract && player != null && !player.IsDowned;
    }

    public void Interact(PlayerController player)
    {
        if (!CanInteract(player)) return;
        SetPowered(!isPoweredOn);
    }

    public void SetTriggered(bool active)
    {
        SetPowered(active);
    }

    public void SetPowered(bool powered)
    {
        isPoweredOn = powered;
        if (!isPoweredOn)
        {
            _singleGustActive = false;
            EnterState(GeneratorState.Idle, 0f);
        }
        else
        {
            ApplyInitialModeState();
        }
    }

    /// <summary>
    /// Natychmiast uruchamia ciągły podmuch (przydatne dla triggerów lub AI przeciwnika).
    /// </summary>
    public void StartBlowing()
    {
        isPoweredOn = true;
        _singleGustActive = false;
        EnterState(GeneratorState.Blowing, blowDuration);
    }

    /// <summary>
    /// Natychmiast zatrzymuje podmuch.
    /// </summary>
    public void StopBlowing()
    {
        _singleGustActive = false;
        EnterState(GeneratorState.Idle, pauseDuration);
    }

    /// <summary>
    /// Wyzwala pojedynczy podmuch z fazą ostrzeżenia (Telegraph -> Blowing -> Idle).
    /// Gotowa metoda do wywoływania z przyszłego skryptu przeciwnika wiatrowego!
    /// </summary>
    public void TriggerSingleGust(float telegraphSec, float blowSec)
    {
        _singleGustActive = true;
        _singleGustBlowDuration = Mathf.Max(0.1f, blowSec);
        if (telegraphSec > 0.01f)
        {
            EnterState(GeneratorState.Telegraph, telegraphSec);
        }
        else
        {
            EnterState(GeneratorState.Blowing, _singleGustBlowDuration);
        }
    }

    public void SetWindDirection(Vector2 localDir)
    {
        if (controlledZone != null)
        {
            controlledZone.SetLocalDirection(localDir);
        }
    }

    private void ApplyInitialModeState()
    {
        if (mode == WindMode.TriggerOnly)
        {
            if (isPoweredOn) EnterState(GeneratorState.Blowing, 0f);
            else EnterState(GeneratorState.Idle, 0f);
        }
        else if (!isPoweredOn)
        {
            EnterState(GeneratorState.Idle, 0f);
        }
        else if (mode == WindMode.AlwaysOn)
        {
            EnterState(GeneratorState.Blowing, 0f);
        }
        else
        {
            EnterState(GeneratorState.Idle, pauseDuration * 0.5f);
        }
    }

    private void EnterState(GeneratorState next, float duration)
    {
        bool wasBlowing = currentState == GeneratorState.Blowing;
        currentState = next;
        _stateTimer = duration;

        bool isNowBlowing = currentState == GeneratorState.Blowing;
        if (controlledZone != null)
        {
            controlledZone.SetWindActive(isNowBlowing);
        }

        if (currentState == GeneratorState.Telegraph)
        {
            onTelegraphStarted?.Invoke();
        }
        else if (isNowBlowing && !wasBlowing)
        {
            AudioManager.Play(SfxType.WindGust, 0.7f);
            onBlowStarted?.Invoke();
        }
        else if (!isNowBlowing && wasBlowing)
        {
            onBlowStopped?.Invoke();
        }

        UpdateVisualFeedback();
    }

    private void UpdateVisualFeedback()
    {
        if (visualRenderer == null) return;

        switch (currentState)
        {
            case GeneratorState.Telegraph:
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 22f);
                visualRenderer.color = Color.Lerp(idleColor, telegraphColor, 0.45f + pulse * 0.55f);
                break;
            case GeneratorState.Blowing:
                visualRenderer.color = blowingColor;
                break;
            default:
                visualRenderer.color = idleColor;
                break;
        }
    }

    private void EnsureWindZone()
    {
        if (controlledZone != null) return;
        controlledZone = GetComponentInChildren<WindZone2D>(true);
        if (controlledZone != null) return;

        GameObject zoneObj = new GameObject("WindZone");
        zoneObj.transform.SetParent(transform, false);
        zoneObj.transform.localPosition = autoZoneLocalOffset;

        BoxCollider2D box = zoneObj.AddComponent<BoxCollider2D>();
        box.isTrigger = true;
        box.size = Vector2.one;

        SpriteRenderer sr = zoneObj.AddComponent<SpriteRenderer>();
        sr.sprite = ProceduralSpriteUtility.GetSquareSprite();
        sr.sortingOrder = -1;
        zoneObj.transform.localScale = new Vector3(autoZoneSize.x, autoZoneSize.y, 1f);

        controlledZone = zoneObj.AddComponent<WindZone2D>();
    }
}
