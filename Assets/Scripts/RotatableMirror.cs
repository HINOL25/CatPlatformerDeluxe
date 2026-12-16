using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Obrotowe lustro (RotatableMirror) rozszerzające ArrowReflectiveSurface o możliwość obracania go przez gracza
/// przyciskiem Interakcji (E / Enter / Y na padzie) albo zdalnie przez trigger (ITriggerable, np. dźwignia / płyta).
///
/// JAK DZIAŁA:
/// - Wymaga komponentu ArrowReflectiveSurface (odbijającego strzały) i Collider2D.
/// - Po naciśnięciu Interakcji obok lustra, docelowy kąt obrotu zwiększa się o 'rotationStepDegrees'
///   (domyślnie 45°) i lustro płynnie obraca się do nowej pozycji.
/// - Kropki celowania (PlayerArrowShooter) oraz fizyka odbić (ArrowProjectile) automatycznie uwzględniają nowy kąt!
/// - Jeśli 'triggerTogglesBetweenTwoAngles' jest włączone, trigger (np. płyta naciskowa) przestawia lustro
///   między kątem spoczynkowym a 'triggeredAngleOffset' (świetne do zagadek co-op!).
///
/// JAK EDYTOWAĆ:
/// - Zmień 'Rotation Step Degrees' (np. 22.5°, 30°, 45°, 90°), aby dobrać precyzję obrotu do zagadki.
/// - Jeśli chcesz ograniczyć lustro do konkretnych kątów (np. tylko 0°, 45°, 135°), wpisz je do tablicy 'Custom Snap Angles'.
/// - Odznacz 'Allow Player Interact', jeśli lustro ma się obracać wyłącznie przez dźwignię / płytę naciskową.
/// </summary>
[RequireComponent(typeof(ArrowReflectiveSurface), typeof(Collider2D))]
public class RotatableMirror : MonoBehaviour, IInteractable, ITriggerable
{
    [Header("Ustawienia obrotu")]
    [Tooltip("Kąt (w stopniach), o jaki lustro obraca się przy każdej interakcji (gdy Custom Snap Angles jest puste).")]
    [SerializeField] private float rotationStepDegrees = 45f;

    [Tooltip("Jeśli true, obrót następuje zgodnie z ruchem wskazówek zegara (-Z); false = przeciwnie (+Z).")]
    [SerializeField] private bool rotateClockwise = true;

    [Tooltip("Opcjonalna lista konkretnych kątów Z (w stopniach), między którymi lustro ma się przełączać.")]
    [SerializeField] private float[] customSnapAngles;

    [Tooltip("Szybkość płynnego obracania w stopniach na sekundę (0 = obrót natychmiastowy).")]
    [Min(0f)]
    [SerializeField] private float rotateSpeedDegreesPerSec = 360f;

    [Header("Sterowanie (Interakcja i Trigger)")]
    [Tooltip("Czy gracz może obracać to lustro przyciskiem Interakcji (E / Enter / Y).")]
    [SerializeField] private bool allowPlayerInteract = true;

    [Tooltip("Gdy sterowane przez ITriggerable (dźwignia/płyta): true = przełącza między kątem bazowym a kątem + Triggered Angle Offset; false = obraca o 1 krok przy aktywacji.")]
    [SerializeField] private bool triggerTogglesBetweenTwoAngles = true;

    [SerializeField] private float triggeredAngleOffset = 45f;

    [Header("Zdarzenia (Events)")]
    public UnityEvent<float> onRotated;

    private float _baseAngleZ;
    private float _targetAngleZ;
    private int _snapIndex;
    private bool _isTriggeredState;

    public string InteractionPrompt => L.Get("prompt.rotate_mirror");
    public float TargetAngleZ => _targetAngleZ;
    public int SnapIndex => _snapIndex;
    public bool IsTriggeredState => _isTriggeredState;

    /// <summary>
    /// Natychmiast odtwarza zapisany kąt lustra podczas wczytywania slotu JSON (bez SFX i cząsteczek).
    /// </summary>
    public void RestoreStateFromSave(float targetAngleZ, int snapIndex, bool triggeredState)
    {
        _targetAngleZ = targetAngleZ;
        _snapIndex = snapIndex;
        _isTriggeredState = triggeredState;
        transform.rotation = Quaternion.Euler(0f, 0f, _targetAngleZ);
    }

    private void Awake()
    {
        _baseAngleZ = transform.eulerAngles.z;

        if (customSnapAngles != null && customSnapAngles.Length > 0)
        {
            _snapIndex = 0;
            _targetAngleZ = customSnapAngles[0];
            transform.rotation = Quaternion.Euler(0f, 0f, _targetAngleZ);
        }
        else
        {
            _targetAngleZ = _baseAngleZ;
        }
    }

    private void Update()
    {
        if (Time.timeScale <= 0f) return;

        float currentZ = transform.eulerAngles.z;
        if (Mathf.Abs(Mathf.DeltaAngle(currentZ, _targetAngleZ)) <= 0.05f)
        {
            return;
        }

        float nextZ = rotateSpeedDegreesPerSec <= 0f
            ? _targetAngleZ
            : Mathf.MoveTowardsAngle(currentZ, _targetAngleZ, rotateSpeedDegreesPerSec * Time.deltaTime);

        transform.rotation = Quaternion.Euler(0f, 0f, nextZ);
    }

    public bool CanInteract(PlayerController player)
    {
        return allowPlayerInteract && player != null && !player.IsDowned;
    }

    public void Interact(PlayerController player)
    {
        if (!CanInteract(player)) return;
        StepRotation();
    }

    public void SetTriggered(bool active)
    {
        if (triggerTogglesBetweenTwoAngles)
        {
            if (_isTriggeredState == active) return;
            _isTriggeredState = active;

            if (customSnapAngles != null && customSnapAngles.Length >= 2)
            {
                _snapIndex = active ? 1 : 0;
                _targetAngleZ = customSnapAngles[_snapIndex];
            }
            else
            {
                float dir = rotateClockwise ? -1f : 1f;
                _targetAngleZ = active ? _baseAngleZ + dir * triggeredAngleOffset : _baseAngleZ;
            }

            onRotated?.Invoke(_targetAngleZ);
        }
        else if (active)
        {
            StepRotation();
        }
    }

    /// <summary>
    /// Obraca lustro o jeden krok (lub na kolejny kąt z tablicy customSnapAngles).
    /// </summary>
    public void StepRotation()
    {
        if (customSnapAngles != null && customSnapAngles.Length > 0)
        {
            _snapIndex = (_snapIndex + 1) % customSnapAngles.Length;
            _targetAngleZ = customSnapAngles[_snapIndex];
        }
        else
        {
            float dir = rotateClockwise ? -1f : 1f;
            _targetAngleZ = Mathf.Repeat(_targetAngleZ + dir * rotationStepDegrees, 360f);
        }

        AudioManager.Play(SfxType.MirrorRotate);
        GameParticlesUtility.SpawnJumpBurst(transform.position, new Color(0.55f, 0.92f, 1f, 0.9f), 6);
        onRotated?.Invoke(_targetAngleZ);
    }
}
