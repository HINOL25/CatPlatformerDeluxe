using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Łatwopalna przeszkoda lub bariera (np. krzewy, drewniana barykada), która zapala się i spala
/// po trafieniu Ognistą Strzałą (ArrowType.Fire).
///
/// JAK DZIAŁA:
/// - Gdy strzała typu Fire trafi w obiekt z tym komponentem, wywołuje Ignite().
/// - Przez czas 'burnDuration' obiekt zmienia kolor w płomienie i zanika (alpha -> 0),
///   po czym zostaje zniszczony lub wyłączony ('disableInsteadOfDestroy').
///
/// JAK EDYTOWAĆ:
/// - Dodaj ten komponent do dowolnej przeszkody z Collider2D (np. na warstwie Ground).
/// - Ustaw 'Burn Duration', aby wydłużyć lub skrócić animację spalania.
/// - Podepnij dźwięk ognia / efekt cząsteczkowy pod 'On Ignited' i 'On Burned Out'.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class FlammableObject : MonoBehaviour
{
    [Header("Ustawienia spalania")]
    [Min(0.05f)]
    [SerializeField] private float burnDuration = 0.6f;

    [Tooltip("Jeśli true, po spaleniu obiekt jest wyłączany (SetActive(false)) zamiast niszczony.")]
    [SerializeField] private bool disableInsteadOfDestroy = false;

    [Header("Wygląd")]
    [SerializeField] private SpriteRenderer visualRenderer;
    [SerializeField] private Color baseColor = new Color(0.65f, 0.38f, 0.16f, 1f);
    [SerializeField] private Color burningColor = new Color(1f, 0.35f, 0.08f, 1f);

    [Header("Zdarzenia (Events)")]
    public UnityEvent onIgnited;
    public UnityEvent onBurnedOut;

    private bool _isBurning;
    private bool _isBurned;
    private float _burnTimer;

    public bool IsBurning => _isBurning;
    public bool IsBurned => _isBurning || _isBurned;

    private void Reset()
    {
        visualRenderer = GetComponent<SpriteRenderer>();
        if (visualRenderer != null) visualRenderer.color = baseColor;
    }

    private void Awake()
    {
        if (visualRenderer == null) visualRenderer = GetComponent<SpriteRenderer>();
        if (visualRenderer != null) visualRenderer.color = baseColor;
    }

    private void Update()
    {
        if (!_isBurning) return;

        _burnTimer += Time.deltaTime;
        float t = burnDuration > 0f ? Mathf.Clamp01(_burnTimer / burnDuration) : 1f;

        if (visualRenderer != null)
        {
            Color c = Color.Lerp(burningColor, Color.black, t * 0.4f);
            c.a = 1f - t;
            visualRenderer.color = c;
        }

        if (_burnTimer >= burnDuration)
        {
            _isBurned = true;
            onBurnedOut?.Invoke();
            if (disableInsteadOfDestroy) gameObject.SetActive(false);
            else Destroy(gameObject);
        }
    }

    public void Ignite()
    {
        if (_isBurning || _isBurned) return;

        _isBurning = true;
        _burnTimer = 0f;
        onIgnited?.Invoke();
        SaveGameManager.NotifyFlammableBurned(this);
    }

    /// <summary>
    /// Odtwarza stan spalonej przeszkody przy wczytywaniu zapisu JSON (bez dźwięku i animacji).
    /// </summary>
    public void MarkBurnedFromSave()
    {
        _isBurned = true;
        _isBurning = false;
        gameObject.SetActive(false);
    }
}
