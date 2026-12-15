using UnityEngine;

/// <summary>
/// Kula energii wystrzeliwana przez Bossa (TwinPhaseBoss) w trakcie walki (szczególnie w 2. fazie),
/// aby gracz stojący na górnych platformach fazowych również musiał aktywnie unikać ataków.
///
/// JAK DZIAŁA:
/// - Porusza się ze stałą prędkością w zadanym kierunku (kinematyczny trigger).
/// - Po trafieniu gracza zadaje obrażenia (z odrzutem) i wybucha cząsteczkami; po uderzeniu w ścianę Ground znika.
///
/// JAK EDYTOWAĆ:
/// - Wywoływane statycznie przez BossProjectile.Spawn(pos, dir, speed, damage, color).
/// </summary>
public class BossProjectile : MonoBehaviour
{
    private Vector2 _velocity;
    private float _damage;
    private float _lifetime = 5f;
    private Color _color;
    private int _groundLayer;

    public static BossProjectile Spawn(Vector3 position, Vector2 direction, float speed, float damage, Color tint, float scale = 0.42f)
    {
        GameObject obj = new GameObject("Boss_EnergyOrb");
        obj.transform.position = position;
        obj.transform.localScale = new Vector3(scale, scale, 1f);

        SpriteRenderer sr = obj.AddComponent<SpriteRenderer>();
        sr.sprite = ProceduralSpriteUtility.GetCircleSprite();
        sr.color = tint;
        sr.sortingOrder = 11;

        Rigidbody2D rb = obj.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.gravityScale = 0f;

        CircleCollider2D col = obj.AddComponent<CircleCollider2D>();
        col.isTrigger = true;
        col.radius = 0.42f;

        BossProjectile proj = obj.AddComponent<BossProjectile>();
        proj._velocity = direction.normalized * Mathf.Max(1f, speed);
        proj._damage = Mathf.Max(0f, damage);
        proj._color = tint;
        proj._groundLayer = LayerMask.NameToLayer("Ground");
        return proj;
    }

    private void Update()
    {
        if (Time.timeScale <= 0f) return;

        transform.position += (Vector3)(_velocity * Time.deltaTime);
        float pulse = 1f + 0.12f * Mathf.Sin(Time.time * 20f);
        transform.localScale = Vector3.one * (0.42f * pulse);

        _lifetime -= Time.deltaTime;
        if (_lifetime <= 0f)
        {
            Destroy(gameObject);
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other == null) return;

        // Ignorujemy inne pociski, bossa i strefy triggerów (np. CameraLockZone, WindZone).
        if (other.GetComponentInParent<TwinPhaseBoss>() != null || other.GetComponentInParent<BossProjectile>() != null)
        {
            return;
        }

        PlayerVitals vitals = other.GetComponentInParent<PlayerVitals>();
        if (vitals != null)
        {
            if (vitals.IsDowned) return;
            vitals.TakeDamage(_damage);
            GameParticlesUtility.SpawnDamageSparks(transform.position, _color, 10);
            Destroy(gameObject);
            return;
        }

        // Rozbija się o solidne ściany areny (ignoruje platformy fazowe PlayerPhaseBlock, żeby nie znikał na górnych półkach).
        if (!other.isTrigger && other.gameObject.layer == _groundLayer && other.GetComponentInParent<PlayerPhaseBlock>() == null)
        {
            GameParticlesUtility.SpawnDamageSparks(transform.position, _color, 8);
            Destroy(gameObject);
        }
    }
}
