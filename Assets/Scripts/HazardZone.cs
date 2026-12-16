using UnityEngine;

/// <summary>
/// Przeszkoda środowiskowa (kolce, lawa, przepaść), która zadaje obrażenia graczom lub natychmiast cofa ich na checkpoint.
///
/// JAK DZIAŁA:
/// - Działa zarówno dla koliderów z zaznaczonym 'Is Trigger' (OnTriggerEnter2D), jak i solidnych (OnCollisionEnter2D).
/// - Po kontakcie z graczem wywołuje PlayerVitals.TakeDamage().
/// - Jeśli obrażenia zabiły gracza (vitals.JustRespawnedThisFrame == true), gracze zostali już przeniesieni na checkpoint,
///   więc nie nakładamy już odrzutu (knockback), aby nie odepchnąć gracza od punktu odrodzenia!
/// - Jeśli 'respawnAtCheckpointOnHit' jest włączone, gracz wraca na checkpoint nawet po przeżyciu uderzenia (np. wpadnięcie w kolce/wodę).
///
/// JAK EDYTOWAĆ:
/// - Dla zwykłych kolców: ustaw 'Damage' (np. 35), 'Instant Kill' = false, 'Knockback Force' = 8.
/// - Dla przepaści (KillZone pod mapą): zaznacz 'Instant Kill' = true i rozciągnij BoxCollider2D (Is Trigger = true) pod całym poziomem.
/// - Zaznacz 'Respawn All Players On Hit', jeśli trafienie z 'Respawn At Checkpoint On Hit' ma cofać obu graczy naraz.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class HazardZone : MonoBehaviour
{
    [Header("Ustawienia przeszkody")]
    [Tooltip("Ile obrażeń zadaje pojedyncze dotknięcie przeszkody.")]
    [Min(0f)]
    [SerializeField] private float damage = 35f;

    [Tooltip("Jeśli true, dotknięcie przeszkody zadaje obrażenia i od razu cofa gracza na checkpoint (nawet jeśli przeżył).")]
    [SerializeField] private bool respawnAtCheckpointOnHit = false;

    [Tooltip("Używane z 'Respawn At Checkpoint On Hit': jeśli true, cofa OBU graczy do checkpointu.")]
    [SerializeField] private bool respawnAllPlayersOnHit = false;

    [Tooltip("Jeśli true, natychmiast zabija gracza ignorując nietykalność i resetuje graczy do checkpointu (idealne na przepaść).")]
    [SerializeField] private bool instantKill = false;

    [Tooltip("Siła odrzutu, gdy gracz przeżyje trafienie i nie jest cofany na checkpoint.")]
    [Min(0f)]
    [SerializeField] private float knockbackForce = 8f;

    [SerializeField] private LayerMask playerLayers = ~0;

    private void Reset()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryDamage(other);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        TryDamage(collision.collider);
    }

    private void TryDamage(Collider2D other)
    {
        if (other == null || (playerLayers.value & (1 << other.gameObject.layer)) == 0)
        {
            return;
        }

        PlayerVitals vitals = other.GetComponentInParent<PlayerVitals>();
        if (vitals == null)
        {
            return;
        }

        if (instantKill)
        {
            vitals.TakeDamage(vitals.MaxHealth, ignoreInvulnerability: true);
            return;
        }

        vitals.TakeDamage(damage);

        // Jeśli TakeDamage właśnie zabiło gracza, przeniosło go na checkpoint ALBO bezpiecznie zrelokowało jako powalonego,
        // przerywamy tutaj, żeby NIE dodawać odrzutu (knockback) w kolce już po relokacji!
        if (vitals.JustRespawnedThisFrame || vitals.IsDowned)
        {
            return;
        }

        if (respawnAtCheckpointOnHit)
        {
            if (respawnAllPlayersOnHit)
            {
                Checkpoint.RespawnAllPlayersToActiveCheckpoint();
            }
            else
            {
                vitals.Respawn();
            }
            return;
        }

        if (knockbackForce > 0f)
        {
            Rigidbody2D rb = vitals.GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                Vector2 dir = ((Vector2)vitals.transform.position - (Vector2)transform.position).normalized;
                if (dir.sqrMagnitude < 0.01f) dir = Vector2.up;
                dir.y = Mathf.Max(dir.y, 0.45f);
                rb.linearVelocity = Vector2.zero;
                rb.AddForce(dir.normalized * knockbackForce, ForceMode2D.Impulse);
            }
        }
    }
}
