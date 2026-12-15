using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Oznacza obiekt z Collider2D jako powierzchnię lustrzaną/odbijającą, od której strzały rykoszetują.
///
/// JAK DZIAŁA:
/// - Gdy strzała (ArrowProjectile) uderzy w ten obiekt, odbija swój wektor prędkości względem normalnej powierzchni
///   i mnoży prędkość przez 'bouncinessMultiplier'.
/// - Kropki celowania (PlayerArrowShooter) automatycznie przewidują odbicie od obiektów z tym komponentem!
/// - Po odbiciu powierzchnia krótko błyska kolorem 'flashColor' i wywołuje zdarzenie 'onArrowReflected'.
///
/// JAK EDYTOWAĆ:
/// - Obróć obiekt w Scene View (Rotation Z), aby ustawić kąt lustra w zagadkach z rykoszetem.
/// - Zwiększ 'Bounciness Multiplier' > 1 (np. 1.25), jeśli lustro ma dodatkowo przyspieszać strzałę.
/// - Włącz 'Use Custom Normal', jeśli chcesz ręcznie narzucić kierunek odbicia niezależnie od kształtu kolidera.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class ArrowReflectiveSurface : MonoBehaviour
{
    [Header("Ustawienia odbicia")]
    [Tooltip("Mnożnik prędkości odbitej strzały (1 = bez strat, >1 = przyspieszenie, <1 = wyhamowanie).")]
    [Min(0.05f)]
    [SerializeField] private float bouncinessMultiplier = 1f;

    [Tooltip("Opcjonalnie nadpisuje kierunek normalnej powierzchni zamiast używać normalnej kolidera.")]
    [SerializeField] private bool useCustomNormal = false;

    [Tooltip("Lokalny kierunek normalnej (widoczny jako błękitne Gizmo po zaznaczeniu obiektu).")]
    [SerializeField] private Vector2 customLocalNormal = Vector2.up;

    [Header("Efekt wizualny")]
    [SerializeField] private SpriteRenderer targetRenderer;
    [SerializeField] private Color baseColor = new Color(0.4f, 0.85f, 1f, 1f);
    [SerializeField] private Color flashColor = Color.white;
    [Min(0f)]
    [SerializeField] private float flashDuration = 0.15f;

    [Header("Zdarzenia (Events)")]
    public UnityEvent onArrowReflected;

    private float _flashTimer;

    public float BouncinessMultiplier => bouncinessMultiplier;
    public bool UseCustomNormal => useCustomNormal;

    private void Reset()
    {
        targetRenderer = GetComponent<SpriteRenderer>();
        if (targetRenderer != null)
        {
            baseColor = targetRenderer.color;
        }
    }

    private void Awake()
    {
        if (targetRenderer == null) targetRenderer = GetComponent<SpriteRenderer>();
        if (targetRenderer != null) targetRenderer.color = baseColor;
    }

    private void Update()
    {
        if (_flashTimer > 0f && targetRenderer != null)
        {
            _flashTimer -= Time.deltaTime;
            float t = flashDuration > 0f ? Mathf.Clamp01(_flashTimer / flashDuration) : 0f;
            targetRenderer.color = Color.Lerp(baseColor, flashColor, t);
        }
    }

    public Vector2 GetWorldNormal(Vector2 fallbackNormal)
    {
        if (!useCustomNormal || customLocalNormal.sqrMagnitude < 0.0001f)
        {
            return fallbackNormal;
        }

        Vector2 worldDir = transform.TransformDirection(customLocalNormal);
        return worldDir.sqrMagnitude > 0.0001f ? worldDir.normalized : fallbackNormal;
    }

    public void NotifyArrowReflected(ArrowProjectile arrow, Vector2 hitPoint, Vector2 normal)
    {
        if (targetRenderer != null && flashDuration > 0f)
        {
            _flashTimer = flashDuration;
            targetRenderer.color = flashColor;
        }

        AudioManager.Play(SfxType.ArrowReflect);
        onArrowReflected?.Invoke();
    }

    private void OnDrawGizmosSelected()
    {
        if (!useCustomNormal || customLocalNormal.sqrMagnitude < 0.0001f) return;

        Vector3 dir = GetWorldNormal(Vector2.up);
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(transform.position, transform.position + dir * 1.2f);
    }
}
