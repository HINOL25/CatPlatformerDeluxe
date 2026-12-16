using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Krucha ściana (BreakableWall), którą gracz może rozbić wpadając w nią za pomocą Dasha (LeftShift / RightCtrl / B lub LT na padzie).
/// Opcjonalnie w Inspektorze można włączyć także niszczenie Ciężką lub Przebijającą Strzałą.
///
/// JAK DZIAŁA:
/// - Jest solidną przeszkodą na warstwie Ground (blokuje normalny ruch i skoki).
/// - Gdy koliduje z graczem w trakcie Dasha (player.IsDashing == true), rozpada się z efektem cząsteczek odłamków,
///   krótkim Hitstopem i wstrząsem kamery, otwierając ukryte przejście lub skrót (Metroidvania).
/// - W FixedUpdate dodatkowo wykonuje lekko poszerzony test OverlapBox wokół ściany, dzięki czemu szybki Dash
///   zawsze płynnie przebija ścianę nawet przy kontakcie na samej krawędzi klatki fizyki.
///
/// JAK EDYTOWAĆ:
/// - Domyślnie 'Break On Dash = true', a 'Break On Heavy Arrow = false' (możesz włączyć w Inspektorze jednym kliknięciem).
/// - Zaznacz 'Disable Instead Of Destroy', jeśli chcesz móc przywrócić ścianę metodą ResetWall().
/// - Podepnij dźwięk kruszenia skały/drewna pod zdarzenie 'On Broken'.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class BreakableWall : MonoBehaviour, IDamageable
{
    [Header("Warunki zniszczenia")]
    [Tooltip("Jeśli true (domyślnie), ściana pęka po uderzeniu w nią graczem wykonującym Dash.")]
    [SerializeField] private bool breakOnDash = true;

    [Tooltip("Opcjonalnie: czy Ciężka Strzała (Heavy Arrow) również może zniszczyć tę ścianę.")]
    [SerializeField] private bool breakOnHeavyArrow = false;

    [Tooltip("Opcjonalnie: czy Strzała Przebijająca (Armor-Piercing) również może zniszczyć tę ścianę.")]
    [SerializeField] private bool breakOnArmorPiercingArrow = false;

    [Tooltip("Jeśli true, ściana wyłącza się zamiast usuwać z pamięci (można ją potem odtworzyć przez ResetWall).")]
    [SerializeField] private bool disableInsteadOfDestroy = false;

    [Header("Efekty i wygląd")]
    [SerializeField] private SpriteRenderer visualRenderer;
    [SerializeField] private bool applyCrackedTint = true;
    [SerializeField] private Color wallColor = new Color(0.58f, 0.45f, 0.36f, 1f);
    [SerializeField] private bool triggerHitstopOnBreak = true;
    [SerializeField] private float cameraShakeIntensity = 0.25f;
    [SerializeField] private float cameraShakeDuration = 0.16f;

    [Header("Zdarzenia (Events)")]
    public UnityEvent onBroken;

    private Collider2D _collider;
    private bool _isBroken;
    private readonly Collider2D[] _dashProbeHits = new Collider2D[8];

    public bool IsBroken => _isBroken;

    private void Reset()
    {
        int groundLayer = LayerMask.NameToLayer("Ground");
        if (groundLayer >= 0 && gameObject.layer == 0)
        {
            gameObject.layer = groundLayer;
        }

        visualRenderer = GetComponent<SpriteRenderer>();
        ApplyTint();
    }

    private void Awake()
    {
        _collider = GetComponent<Collider2D>();
        if (visualRenderer == null) visualRenderer = GetComponent<SpriteRenderer>();
        ApplyTint();
    }

    private void FixedUpdate()
    {
        if (_isBroken || !breakOnDash || _collider == null) return;

        // Lekko powiększony detektor (margines 0.14) gwarantuje, że gracz wykonujący Dash
        // rozbija ścianę płynnie zanim kolizja wyhamuje go w miejscu.
        Bounds b = _collider.bounds;
        Vector2 size = new Vector2(b.size.x + 0.18f, b.size.y + 0.12f);
        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = false,
            useTriggers = false
        };

        int count = Physics2D.OverlapBox(b.center, size, 0f, filter, _dashProbeHits);
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = _dashProbeHits[i];
            if (hit == null || hit == _collider) continue;

            PlayerController pc = hit.GetComponentInParent<PlayerController>();
            if (pc != null && pc.IsDashing)
            {
                Break();
                return;
            }
        }
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        TryBreakFromCollider(collision.collider);
    }

    private void OnCollisionStay2D(Collision2D collision)
    {
        TryBreakFromCollider(collision.collider);
    }

    private void TryBreakFromCollider(Collider2D other)
    {
        if (_isBroken || !breakOnDash || other == null) return;

        PlayerController pc = other.GetComponentInParent<PlayerController>();
        if (pc != null && pc.IsDashing)
        {
            Break();
        }
    }

    /// <summary>
    /// Implementacja IDamageable — obsługuje opcjonalne rozbijanie ściany wybranymi typami strzał.
    /// </summary>
    public HitResult TakeHit(float damage, Vector2 hitPoint, Vector2 attackDirection, GameObject attacker = null)
    {
        if (_isBroken) return HitResult.Ignored;

        if (attacker != null)
        {
            ArrowProjectile arrow = attacker.GetComponent<ArrowProjectile>();
            if (arrow != null)
            {
                bool allowed = (breakOnHeavyArrow && arrow.Type == ArrowType.Heavy) ||
                               (breakOnArmorPiercingArrow && arrow.Type == ArrowType.ArmorPiercing);
                if (allowed)
                {
                    Break();
                    return HitResult.Killed;
                }
            }
        }

        return HitResult.Blocked;
    }

    /// <summary>
    /// Niszczy ścianę z efektem cząsteczek odłamków, Hitstopu i wstrząsu kamery.
    /// </summary>
    public void Break()
    {
        if (!CoopNet.IsAuthoritative || _isBroken) return;
        _isBroken = true;

        Color debrisColor = visualRenderer != null ? visualRenderer.color : wallColor;
        GameParticlesUtility.SpawnWallDebris(transform.position, debrisColor, 22);

        if (triggerHitstopOnBreak)
        {
            HitstopManager.TriggerEnemyHit();
        }

        if (cameraShakeIntensity > 0f && cameraShakeDuration > 0f)
        {
            CoopSplitScreenCamera.TriggerShake(cameraShakeIntensity, cameraShakeDuration);
        }

        AudioManager.Play(SfxType.BreakableWallSmash);
        onBroken?.Invoke();
        CoopNet.BroadcastEvent(CoopNetEvent.Create(CoopNetEventKind.WallBroken, SaveGameManager.GetPersistentId(transform)));
        SaveGameManager.NotifyWallBroken(this);

        if (disableInsteadOfDestroy)
        {
            gameObject.SetActive(false);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    /// <summary>
    /// Przywraca stan rozbitej ściany podczas wczytywania zapisu JSON (bez cząsteczek i dźwięku).
    /// </summary>
    public void MarkBrokenFromSave()
    {
        _isBroken = true;
        gameObject.SetActive(false);
    }

    /// <summary>
    /// Przywraca ścianę (działa, gdy włączono 'Disable Instead Of Destroy').
    /// </summary>
    public void ResetWall()
    {
        _isBroken = false;
        gameObject.SetActive(true);
    }

    private void ApplyTint()
    {
        if (applyCrackedTint && visualRenderer != null)
        {
            visualRenderer.color = wallColor;
        }
    }
}
