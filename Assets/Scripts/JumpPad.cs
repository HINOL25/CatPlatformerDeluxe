using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Trampolina / Jump Pad (Jump Boost): obiekt na poziomie, który po wejściu wybija gracza (lub inne obiekty fizyczne)
/// wysoko w kierunku osi Y obiektu (transform.up), resetuje podwójny skok / air-dash / blokadę ściany i odtwarza sprężystą animację.
/// Implementuje ITriggerable, więc można go włączać i wyłączać dźwignią lub płytą naciskową!
///
/// JAK DZIAŁA:
/// - Działa jako trigger (lub solidny kolider) wykrywający kontakt gracza.
/// - Wywołuje PlayerController.LaunchFromJumpPad(launchDir * launchForce), co daje zawsze powtarzalną,
///   wysoką parabolę skoku niezależnie od prędkości opadania gracza.
/// - Obsługuje także ustawienie pod kątem (obrót Rotation Z w Edytorze = ukośna lub boczna wyrzutnia!).
///
/// JAK EDYTOWAĆ:
/// - Zmień 'Launch Force' (domyślnie 19), aby zwiększyć lub zmniejszyć wysokość wybicia.
/// - Obróć obiekt w Scene View (Rotation Z), aby zrobić boczną wyrzutnię (zielona strzałka Gizmo pokazuje kierunek lotu).
/// - Zaznacz 'Require Trigger', jeśli trampolina ma aktywować się dopiero po wciśnięciu dźwigni/płyty.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class JumpPad : MonoBehaviour, ITriggerable
{
    [Header("Ustawienia wybicia (Jump Boost)")]
    [Tooltip("Prędkość wyrzutu nadawana graczowi w kierunku 'transform.up' (domyślnie pionowo w górę).")]
    [Min(2f)]
    [SerializeField] private float launchForce = 19f;

    [Tooltip("Jeśli true, przy wybiciu pionowym zachowuje obecną prędkość poziomą gracza (płynny pęd).")]
    [SerializeField] private bool preserveHorizontalMomentumWhenVertical = true;

    [Tooltip("Resetuje podwójny skok, dash w powietrzu oraz blokadę Wall Jumpa po odbiciu.")]
    [SerializeField] private bool resetPlayerAirAbilities = true;

    [Tooltip("Minimalny czas (w sekundach) przed ponownym wybiciem tego samego obiektu.")]
    [Min(0.02f)]
    [SerializeField] private float retriggerCooldown = 0.14f;

    [Header("Aktywacja triggerem (opcjonalnie)")]
    [Tooltip("Jeśli true, trampolina startuje wyłączona aż do aktywacji przez ITriggerable.")]
    [SerializeField] private bool requireTrigger = false;

    [Header("Wygląd i animacja sprężyny")]
    [SerializeField] private SpriteRenderer visualRenderer;
    [SerializeField] private Color activeColor = new Color(0.45f, 0.95f, 0.35f, 1f);
    [SerializeField] private Color disabledColor = new Color(0.35f, 0.4f, 0.38f, 0.55f);
    [SerializeField] private float bounceVisualDuration = 0.22f;

    [Header("Zdarzenia (Events)")]
    public UnityEvent<PlayerController> onPlayerLaunched;

    private bool _isActive = true;
    private Vector3 _baseScale;
    private float _bounceTimer;
    private readonly Dictionary<int, float> _lastLaunchTimes = new Dictionary<int, float>();

    public bool IsActive => _isActive;

    private void Reset()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
        visualRenderer = GetComponent<SpriteRenderer>();
        if (visualRenderer != null) visualRenderer.color = activeColor;
    }

    private void Awake()
    {
        _baseScale = transform.localScale;
        if (visualRenderer == null) visualRenderer = GetComponent<SpriteRenderer>();
        _isActive = !requireTrigger;
        RefreshVisual();
    }

    private void Update()
    {
        if (_bounceTimer > 0f)
        {
            _bounceTimer -= Time.deltaTime;
            float t = bounceVisualDuration > 0f ? Mathf.Clamp01(_bounceTimer / bounceVisualDuration) : 0f;
            float stretch = Mathf.Sin(t * Mathf.PI);
            transform.localScale = new Vector3(
                _baseScale.x * (1f - 0.18f * stretch),
                _baseScale.y * (1f + 0.45f * stretch),
                _baseScale.z);

            if (_bounceTimer <= 0f)
            {
                transform.localScale = _baseScale;
            }
        }
    }

    public void SetTriggered(bool active)
    {
        _isActive = active;
        RefreshVisual();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryLaunch(other);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        TryLaunch(other);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        TryLaunch(collision.collider);
    }

    private void TryLaunch(Collider2D other)
    {
        if (!_isActive || other == null) return;

        PlayerController player = other.GetComponentInParent<PlayerController>();
        if (player == null || player.IsDowned) return;

        int id = player.GetInstanceID();
        if (_lastLaunchTimes.TryGetValue(id, out float lastTime) && Time.time - lastTime < retriggerCooldown)
        {
            return;
        }

        _lastLaunchTimes[id] = Time.time;

        Vector2 launchDir = ((Vector2)transform.up).normalized;
        Vector2 velocity = launchDir * launchForce;

        // Gdy trampolina stoi pionowo, zachowujemy pęd poziomy gracza, żeby łatwo było lądować na półkach obok.
        if (preserveHorizontalMomentumWhenVertical && Mathf.Abs(launchDir.x) < 0.08f)
        {
            velocity.x = player.CurrentVelocity.x;
        }

        player.LaunchFromJumpPad(velocity, resetPlayerAirAbilities);

        PlayerJuiceVisuals juice = player.GetComponent<PlayerJuiceVisuals>();
        if (juice != null)
        {
            juice.ApplyPulse(new Vector2(0.70f, 1.38f));
        }

        _bounceTimer = bounceVisualDuration;
        GameParticlesUtility.SpawnJumpPadBurst(transform.position + (Vector3)(launchDir * 0.2f), launchDir);
        AudioManager.Play(SfxType.JumpPadBounce);
        onPlayerLaunched?.Invoke(player);
    }

    private void RefreshVisual()
    {
        if (visualRenderer != null)
        {
            visualRenderer.color = _isActive ? activeColor : disabledColor;
        }
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 dir = transform.up.normalized;
        Gizmos.color = new Color(0.45f, 1f, 0.35f, 0.9f);
        Gizmos.DrawLine(transform.position, transform.position + dir * 2.2f);
        Gizmos.DrawWireSphere(transform.position + dir * 2.2f, 0.14f);
    }
}
