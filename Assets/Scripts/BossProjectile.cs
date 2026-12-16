using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Świecąca kula energii wystrzeliwana przez Bossa (TwinPhaseBoss) oraz latających wrogów (FlyingEnemy w trybie Ranged).
/// Zaprojektowana pod maksymalną czytelność nawet w ciemnych lokacjach: posiada rozżarzony biały rdzeń HDR,
/// pulsującą kolorową aurę (nad Maską Ciemności), świecącą smugę TrailRenderer oraz dynamiczne światło Point Light 2D!
///
/// JAK DZIAŁA:
/// - Porusza się kinematycznie ze stałą prędkością w zadanym kierunku.
/// - Po trafieniu gracza zadaje obrażenia z odrzutem i wybucha jasnymi iskrami; po uderzeniu w ścianę Ground znika.
///
/// JAK EDYTOWAĆ:
/// - Wywoływane statycznie przez BossProjectile.Spawn(pos, dir, speed, damage, color, scale).
/// </summary>
public class BossProjectile : MonoBehaviour
{
    private Vector2 _velocity;
    private float _damage;
    private float _lifetime = 5f;
    private float _baseScale = 0.42f;
    private float _sparkTimer;
    private Color _color;
    private int _groundLayer;

    public static BossProjectile Spawn(Vector3 position, Vector2 direction, float speed, float damage, Color tint, float scale = 0.42f)
    {
        GameObject obj = new GameObject("Boss_EnergyOrb");
        obj.transform.position = position;
        obj.transform.localScale = new Vector3(scale, scale, 1f);

        Material unlitMat = GameParticlesUtility.GetSharedParticleMaterial();

        // 1. Zewnętrzna, jasna aura HDR (widoczna ponad Maską Ciemności i wywołująca delikatny URP Bloom!)
        SpriteRenderer sr = obj.AddComponent<SpriteRenderer>();
        sr.sprite = ProceduralSpriteUtility.GetCircleSprite();
        Color hdrOuter = tint * 1.55f;
        hdrOuter.a = 0.92f;
        sr.color = hdrOuter;
        sr.sharedMaterial = unlitMat;
        sr.sortingOrder = 40;

        // 2. Biały, rozżarzony rdzeń w środku kuli
        GameObject coreGo = new GameObject("OrbCore");
        coreGo.transform.SetParent(obj.transform, false);
        coreGo.transform.localScale = new Vector3(0.52f, 0.52f, 1f);
        SpriteRenderer coreSr = coreGo.AddComponent<SpriteRenderer>();
        coreSr.sprite = ProceduralSpriteUtility.GetCircleSprite();
        coreSr.color = new Color(1.65f, 1.65f, 1.65f, 1f);
        coreSr.sharedMaterial = unlitMat;
        coreSr.sortingOrder = 41;

        // 3. Świecąca smuga za pociskiem
        TrailRenderer trail = obj.AddComponent<TrailRenderer>();
        trail.time = 0.28f;
        trail.startWidth = scale * 0.85f;
        trail.endWidth = 0f;
        trail.minVertexDistance = 0.05f;
        trail.sortingOrder = 39;
        trail.sharedMaterial = unlitMat;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(hdrOuter, 0f), new GradientColorKey(tint, 1f) },
            new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = g;

        Rigidbody2D rb = obj.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.gravityScale = 0f;

        CircleCollider2D col = obj.AddComponent<CircleCollider2D>();
        col.isTrigger = true;
        col.radius = 0.42f;

        BossProjectile proj = obj.AddComponent<BossProjectile>();
        proj._velocity = direction.normalized * Mathf.Max(1f, speed);
        proj._damage = Mathf.Max(0f, damage);
        proj._baseScale = scale;
        proj._color = tint;
        proj._groundLayer = LayerMask.NameToLayer("Ground");

        // 4. Dynamiczne światło Point Light 2D oświetlające ściany i podłogę podczas lotu kuli!
        GameObject lightGo = new GameObject("OrbPointLight2D");
        lightGo.transform.SetParent(obj.transform, false);
        Light2D orbLight = lightGo.AddComponent<Light2D>();
        orbLight.lightType = Light2D.LightType.Point;
        orbLight.color = tint;
        orbLight.intensity = 1.65f;
        orbLight.pointLightInnerRadius = 0.45f;
        orbLight.pointLightOuterRadius = 4.2f;
        orbLight.falloffIntensity = 0.55f;

        return proj;
    }

    private void Update()
    {
        if (Time.timeScale <= 0f) return;

        transform.position += (Vector3)(_velocity * Time.deltaTime);
        float pulse = 1f + 0.14f * Mathf.Sin(Time.time * 22f);
        transform.localScale = Vector3.one * (_baseScale * pulse);

        _sparkTimer -= Time.deltaTime;
        if (_sparkTimer <= 0f)
        {
            _sparkTimer = 0.09f;
            GameParticlesUtility.SpawnJumpBurst(transform.position, _color * 1.4f, 1);
        }

        _lifetime -= Time.deltaTime;
        if (_lifetime <= 0f)
        {
            Destroy(gameObject);
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other == null) return;

        if (other.GetComponentInParent<TwinPhaseBoss>() != null ||
            other.GetComponentInParent<FlyingEnemy>() != null ||
            other.GetComponentInParent<BossProjectile>() != null)
        {
            return;
        }

        PlayerVitals vitals = other.GetComponentInParent<PlayerVitals>();
        if (vitals != null && !vitals.IsDowned)
        {
            vitals.TakeDamage(_damage);
            GameParticlesUtility.SpawnDamageSparks(transform.position, _color * 1.5f, 14);
            Destroy(gameObject);
            return;
        }

        if (!other.isTrigger && other.gameObject.layer == _groundLayer && !other.usedByEffector)
        {
            GameParticlesUtility.SpawnDamageSparks(transform.position, _color * 1.4f, 10);
            Destroy(gameObject);
        }
    }
}
