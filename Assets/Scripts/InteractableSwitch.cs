using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Interaktywna dźwignia / przełącznik uruchamiany przyciskiem Interakcji (E / Enter / Y na padzie).
/// Posiada animowaną rączkę przechylającą się między stanem OFF (-35°) a ON (+35°) oraz opcjonalny auto-reset czasowy.
///
/// JAK DZIAŁA:
/// - Implementuje IInteractable; gdy gracz podejdzie w zasięg 'interactRadius', nad dźwignią wyświetla się
///   dymek interakcji (InteractionPromptUI), a naciśnięcie E / Enter / Y przełącza stan ON <-> OFF.
/// - Steruje wszystkimi obiektami z tablicy 'targetsToControl' (przez ITriggerable, np. VerticalDoor,
///   MovingPlatform, WindGenerator, JumpPad, PlayerPhaseBlock — lub przez zwykłe GameObject.SetActive).
/// - Jeśli 'leverHandle' nie jest przypisane w Inspektorze, skrypt automatycznie generuje prostą rączkę dźwigni.
///
/// JAK EDYTOWAĆ:
/// - Przeciągnij dowolne drzwi, platformy, generatory wiatru lub bloki do tablicy 'Targets To Control'.
/// - Zaznacz 'One Shot', jeśli dźwignia ma działać tylko raz (np. otwarcie skrótu w Metroidvanii).
/// - Ustaw 'Auto Reset Seconds' > 0, jeśli po przełączeniu na ON dźwignia ma sama odskoczyć po X sekundach (zagadki czasowe).
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class InteractableSwitch : MonoBehaviour, IInteractable
{
    [Header("Ustawienia dźwigni")]
    [SerializeField] private bool isOn = false;
    [SerializeField] private bool oneShot = false;

    [Tooltip("Jeśli > 0, dźwignia sama wróci do stanu OFF po tylu sekundach od włączenia.")]
    [Min(0f)]
    [SerializeField] private float autoResetSeconds = 0f;

    [Tooltip("Obiekty sterowane przez tę dźwignię (ITriggerable lub GameObject.SetActive).")]
    [SerializeField] private GameObject[] targetsToControl;

    [Tooltip("Odwraca stan wysyłany do obiektów docelowych.")]
    [SerializeField] private bool invertTargets = false;

    [Header("Wygląd i animacja rączki")]
    [SerializeField] private SpriteRenderer visualRenderer;
    [SerializeField] private Transform leverHandle;
    [SerializeField] private bool autoCreateLeverHandle = true;
    [SerializeField] private float offAngleDegrees = 35f;
    [SerializeField] private float onAngleDegrees = -35f;
    [Min(1f)]
    [SerializeField] private float handleRotateSpeed = 14f;
    [SerializeField] private Color offColor = new Color(0.85f, 0.45f, 0.2f, 1f);
    [SerializeField] private Color onColor = new Color(0.25f, 0.9f, 0.45f, 1f);

    [Header("Zdarzenia (Events)")]
    public UnityEvent<bool> onStateChanged;

    private bool _locked;
    private float _resetTimer;
    private SpriteRenderer _handleTipRenderer;

    public string InteractionPrompt => isOn ? L.Get("prompt.lever_off") : L.Get("prompt.lever_on");
    public bool IsOn => isOn;
    public bool IsLocked => _locked;

    /// <summary>
    /// Przywraca wizualny i logiczny stan dźwigni z pliku JSON bez ponownego przełączania niezależnie zapisanych celów.
    /// </summary>
    public void RestoreStateFromSave(bool stateOn, bool locked)
    {
        isOn = stateOn;
        _locked = locked;
        Color stateCol = isOn ? onColor : offColor;
        if (visualRenderer != null) visualRenderer.color = stateCol;
        if (_handleTipRenderer != null) _handleTipRenderer.color = stateCol;
        SnapHandleAngle();
    }

    private void Reset()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
        visualRenderer = GetComponent<SpriteRenderer>();
    }

    private void Awake()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
        if (visualRenderer == null) visualRenderer = GetComponent<SpriteRenderer>();

        EnsureLeverHandleVisual();
        ApplyState(invokeEvents: false);
        SnapHandleAngle();
    }

    private void Update()
    {
        if (Time.timeScale <= 0f) return;

        if (isOn && autoResetSeconds > 0f && !_locked)
        {
            _resetTimer -= Time.deltaTime;
            if (_resetTimer <= 0f)
            {
                isOn = false;
                ApplyState(invokeEvents: true);
            }
        }

        if (leverHandle != null)
        {
            float targetZ = isOn ? onAngleDegrees : offAngleDegrees;
            float currentZ = leverHandle.localEulerAngles.z;
            float nextZ = Mathf.LerpAngle(currentZ, targetZ, 1f - Mathf.Exp(-handleRotateSpeed * Time.deltaTime));
            leverHandle.localRotation = Quaternion.Euler(0f, 0f, nextZ);
        }
    }

    public bool CanInteract(PlayerController player)
    {
        return !_locked && player != null && !player.IsDowned;
    }

    public void Interact(PlayerController player)
    {
        if (!CanInteract(player)) return;

        isOn = !isOn;
        if (isOn && autoResetSeconds > 0f)
        {
            _resetTimer = autoResetSeconds;
        }
        if (oneShot) _locked = true;

        ApplyState(invokeEvents: true);
        AudioManager.Play(SfxType.LeverToggle);
        GameParticlesUtility.SpawnJumpBurst(transform.position + Vector3.up * 0.25f, isOn ? onColor : offColor, 6);
    }

    private void EnsureLeverHandleVisual()
    {
        if (leverHandle != null || !autoCreateLeverHandle) return;

        Transform existing = transform.Find("LeverHandle");
        if (existing != null)
        {
            leverHandle = existing;
            return;
        }

        GameObject pivot = new GameObject("LeverHandle");
        pivot.transform.SetParent(transform, false);
        pivot.transform.localPosition = new Vector3(0f, 0.05f, 0f);
        leverHandle = pivot.transform;

        Sprite sq = ProceduralSpriteUtility.GetSquareSprite();
        int order = visualRenderer != null ? visualRenderer.sortingOrder + 1 : 2;

        GameObject rod = new GameObject("Rod");
        rod.transform.SetParent(leverHandle, false);
        rod.transform.localPosition = new Vector3(0f, 0.35f, 0f);
        rod.transform.localScale = new Vector3(0.10f, 0.72f, 1f);
        SpriteRenderer rodSr = rod.AddComponent<SpriteRenderer>();
        rodSr.sprite = sq;
        rodSr.color = new Color(0.82f, 0.85f, 0.90f, 1f);
        rodSr.sortingOrder = order;

        GameObject knob = new GameObject("Knob");
        knob.transform.SetParent(leverHandle, false);
        knob.transform.localPosition = new Vector3(0f, 0.72f, 0f);
        knob.transform.localScale = new Vector3(0.24f, 0.24f, 1f);
        _handleTipRenderer = knob.AddComponent<SpriteRenderer>();
        _handleTipRenderer.sprite = ProceduralSpriteUtility.GetCircleSprite();
        _handleTipRenderer.sortingOrder = order + 1;
    }

    private void SnapHandleAngle()
    {
        if (leverHandle != null)
        {
            leverHandle.localRotation = Quaternion.Euler(0f, 0f, isOn ? onAngleDegrees : offAngleDegrees);
        }
    }

    private void ApplyState(bool invokeEvents)
    {
        Color stateCol = isOn ? onColor : offColor;
        if (visualRenderer != null) visualRenderer.color = stateCol;
        if (_handleTipRenderer != null) _handleTipRenderer.color = stateCol;

        if (targetsToControl != null)
        {
            bool activeValue = invertTargets ? !isOn : isOn;
            for (int i = 0; i < targetsToControl.Length; i++)
            {
                GameObject target = targetsToControl[i];
                if (target == null) continue;

                ITriggerable[] triggerables = target.GetComponents<ITriggerable>();
                if (triggerables.Length > 0)
                {
                    for (int j = 0; j < triggerables.Length; j++)
                    {
                        triggerables[j].SetTriggered(activeValue);
                    }
                }
                else
                {
                    target.SetActive(activeValue);
                }
            }
        }

        if (invokeEvents)
        {
            onStateChanged?.Invoke(isOn);
        }
    }
}
