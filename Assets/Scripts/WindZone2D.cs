using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Modularna strefa wiatru 2D (WindZone2D), która oddziałuje na graczy, lecące strzały (oraz ich kropki trajektorii!)
/// i inne obiekty z Rigidbody2D.
/// Zaprojektowana modułowo, aby działać samodzielnie, pod kontrolą WindGeneratora,
/// ORAZ jako komponent podrzędny przyszłego przeciwnika zdmuchującego graczy!
///
/// JAK DZIAŁA:
/// - Rejestruje się w statycznej liście ActiveZones, dzięki czemu ArrowProjectile i kropki celowania
///   w PlayerArrowShooter uwzględniają dokładnie to samo zakrzywienie lotu strzały przez wiatr.
/// - W FixedUpdate() nakłada przyspieszenie wiatru na graczy i inne ciała wewnątrz BoxCollider2D (isTrigger = true),
///   z ograniczeniem maksymalnej prędkości wiatru ('maxWindSpeedInDirection'), aby wiatr nie rozpędzał w nieskończoność.
/// - Automatycznie tworzy lekkie cząsteczki smug powietrza płynące w kierunku 'WorldWindDirection'.
///
/// JAK EDYTOWAĆ:
/// - Zmień rozmiar strefy poprzez BoxCollider2D.size lub lokalną skalę obiektu (niebieskie Gizmo ze strzałką pokazuje kierunek).
/// - Ustaw 'Local Wind Direction' (np. (0, 1) = prąd wznoszący w górę, (1, 0) = podmuch w prawo).
/// - Włącz 'Use Transform Rotation', jeśli chcesz obracać kierunek wiatru przez Rotation Z (idealne dla przeciwników i obracanych dmuchaw).
/// - Reguluj osobno siłę na gracza ('Player Wind Acceleration') i na strzały ('Arrow Wind Acceleration').
/// </summary>
[RequireComponent(typeof(BoxCollider2D))]
public class WindZone2D : MonoBehaviour, ITriggerable
{
    private static readonly List<WindZone2D> _activeZones = new List<WindZone2D>();

    [Header("Stan i Kierunek Wiatru")]
    [Tooltip("Czy strefa wiatru jest aktualnie aktywna.")]
    [SerializeField] private bool windActive = true;

    [Tooltip("Kierunek wiatru w przestrzeni lokalnej obiektu (np. (0,1) w górę, (1,0) w prawo).")]
    [SerializeField] private Vector2 localWindDirection = Vector2.up;

    [Tooltip("Jeśli true, obrót obiektu (Rotation Z) i odwrócenie skali obracają kierunek wiatru (idealne dla wrogów).")]
    [SerializeField] private bool useTransformRotation = true;

    [Header("Siła wiatru")]
    [Tooltip("Przyspieszenie wiatru działające na graczy (jednostki/s^2). Dla prądu w górę daj ~30-45, aby unosił kota.")]
    [Min(0f)]
    [SerializeField] private float playerWindAcceleration = 34f;

    [Tooltip("Przyspieszenie wiatru zakrzywiające tor lotu strzał (jednostki/s^2). Ponieważ strzała leci szybko (~20 j/s), potrzebuje ok. 70-110, aby wyraźnie skręcić w wąskim strumieniu!")]
    [Min(0f)]
    [SerializeField] private float arrowWindAcceleration = 85f;

    [Tooltip("Przyspieszenie dla innych dynamicznych obiektów (np. wrogowie, skrzynie).")]
    [Min(0f)]
    [SerializeField] private float otherBodyWindAcceleration = 16f;

    [Tooltip("Maksymalna prędkość w kierunku wiatru, do jakiej strefa może rozpędzić gracza.")]
    [Min(0.5f)]
    [SerializeField] private float maxPlayerWindSpeed = 10f;

    [Tooltip("Czy wiatr ignoruje graczy podczas aktywnego Dasha (zalecane, aby Dash pozwalał przebić się pod wiatr!).")]
    [SerializeField] private bool ignoreDashingPlayers = true;

    [Tooltip("Czy wiatr ignoruje ciężkie strzały (Heavy Arrow może przebijać się przez wiatr w zagadkach).")]
    [SerializeField] private bool heavyArrowsResistWind = true;

    [Header("Wizualizacja wiatru")]
    [SerializeField] private bool spawnWindParticles = true;
    [SerializeField] private Color windParticleColor = new Color(0.75f, 0.94f, 1f, 0.55f);
    [SerializeField] private Color zoneTintColor = new Color(0.60f, 0.90f, 1f, 0.14f);

    private BoxCollider2D _box;
    private SpriteRenderer _areaRenderer;
    private ParticleSystem _windParticles;
    private readonly Collider2D[] _overlapHits = new Collider2D[16];
    private readonly HashSet<Rigidbody2D> _processedBodies = new HashSet<Rigidbody2D>();

    public bool IsWindActive => windActive;
    public Vector2 WorldWindDirection
    {
        get
        {
            Vector2 dir = localWindDirection.sqrMagnitude > 0.0001f ? localWindDirection.normalized : Vector2.up;
            if (!useTransformRotation) return dir;

            Vector3 world = transform.TransformDirection(dir);
            Vector2 w2 = new Vector2(world.x, world.y);
            return w2.sqrMagnitude > 0.0001f ? w2.normalized : Vector2.up;
        }
    }

    public static Vector2 GetTotalArrowWindAt(Vector2 worldPos, ArrowType arrowType)
    {
        Vector2 total = Vector2.zero;
        for (int i = 0; i < _activeZones.Count; i++)
        {
            WindZone2D z = _activeZones[i];
            if (z == null || !z.windActive || !z.isActiveAndEnabled) continue;
            if (z.heavyArrowsResistWind && arrowType == ArrowType.Heavy) continue;

            if (z.ContainsWorldPoint(worldPos))
            {
                total += z.WorldWindDirection * z.arrowWindAcceleration;
            }
        }
        return total;
    }

    private void Reset()
    {
        _box = GetComponent<BoxCollider2D>();
        if (_box != null) _box.isTrigger = true;
    }

    private void Awake()
    {
        _box = GetComponent<BoxCollider2D>();
        if (_box != null) _box.isTrigger = true;

        _areaRenderer = GetComponent<SpriteRenderer>();
        if (spawnWindParticles)
        {
            EnsureWindParticles();
        }
        RefreshVisuals();
    }

    private void OnEnable()
    {
        if (!_activeZones.Contains(this))
        {
            _activeZones.Add(this);
        }
        RefreshVisuals();
    }

    private void OnDisable()
    {
        _activeZones.Remove(this);
    }

    private void OnValidate()
    {
        playerWindAcceleration = Mathf.Max(0f, playerWindAcceleration);
        arrowWindAcceleration = Mathf.Max(0f, arrowWindAcceleration);
        otherBodyWindAcceleration = Mathf.Max(0f, otherBodyWindAcceleration);
        maxPlayerWindSpeed = Mathf.Max(0.5f, maxPlayerWindSpeed);
    }

    /// <summary>
    /// Włącza lub wyłącza działanie wiatru (używane przez WindGenerator, triggery lub przyszłego przeciwnika).
    /// </summary>
    public void SetWindActive(bool active)
    {
        windActive = active;
        RefreshVisuals();
    }

    public void SetTriggered(bool active)
    {
        SetWindActive(active);
    }

    /// <summary>
    /// Zmienia kierunek wiatru w locie (np. gdy przyszły przeciwnik obraca się w lewo/prawo).
    /// </summary>
    public void SetLocalDirection(Vector2 dir)
    {
        if (dir.sqrMagnitude > 0.0001f)
        {
            localWindDirection = dir.normalized;
            RefreshVisuals();
        }
    }

    /// <summary>
    /// Ustawia rozmiar strefy wiatru i dopasowuje obszar emisji cząsteczek.
    /// </summary>
    public void SetZoneSize(Vector2 size)
    {
        if (_box == null) _box = GetComponent<BoxCollider2D>();
        if (_box != null)
        {
            _box.size = new Vector2(Mathf.Max(0.2f, size.x), Mathf.Max(0.2f, size.y));
        }
        RefreshVisuals();
    }

    public bool ContainsWorldPoint(Vector2 worldPos)
    {
        if (_box == null) return false;
        return _box.OverlapPoint(worldPos);
    }

    private void FixedUpdate()
    {
        if (!windActive || _box == null) return;

        Bounds b = _box.bounds;
        Vector2 windDir = WorldWindDirection;

        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = false,
            useTriggers = false
        };

        int count = Physics2D.OverlapBox(b.center, b.size, 0f, filter, _overlapHits);
        _processedBodies.Clear();

        for (int i = 0; i < count; i++)
        {
            Collider2D col = _overlapHits[i];
            if (col == null || col == _box || col.transform.IsChildOf(transform)) continue;

            // Strzały pobierają przyspieszenie bezpośrednio z WindZone2D.GetTotalArrowWindAt()
            // w ArrowProjectile.FixedUpdate(), aby mieć 100% zgodność z kropkami celowania!
            if (col.GetComponentInParent<ArrowProjectile>() != null) continue;

            Rigidbody2D rb = col.attachedRigidbody;
            if (rb == null || rb.bodyType != RigidbodyType2D.Dynamic || !_processedBodies.Add(rb)) continue;

            PlayerController player = rb.GetComponent<PlayerController>();
            if (player != null)
            {
                if (ignoreDashingPlayers && (player.IsDashing || player.IsGrappling)) continue;
                ApplyDirectionalWindToBody(rb, windDir, playerWindAcceleration, maxPlayerWindSpeed);
            }
            else if (otherBodyWindAcceleration > 0f)
            {
                ApplyDirectionalWindToBody(rb, windDir, otherBodyWindAcceleration, maxPlayerWindSpeed);
            }
        }
    }

    private void ApplyDirectionalWindToBody(Rigidbody2D rb, Vector2 windDir, float accel, float maxSpeedAlongWind)
    {
        if (accel <= 0f) return;

        Vector2 vel = rb.linearVelocity;
        float speedAlongWind = Vector2.Dot(vel, windDir);
        if (speedAlongWind < maxSpeedAlongWind)
        {
            float add = Mathf.Min(accel * Time.fixedDeltaTime, maxSpeedAlongWind - speedAlongWind);
            rb.linearVelocity = vel + windDir * add;
        }
    }

    private void EnsureWindParticles()
    {
        if (_windParticles != null) return;

        Transform existing = transform.Find("WindParticles");
        if (existing != null)
        {
            _windParticles = existing.GetComponent<ParticleSystem>();
            if (_windParticles != null) return;
        }

        GameObject pObj = new GameObject("WindParticles");
        pObj.transform.SetParent(transform, false);
        _windParticles = pObj.AddComponent<ParticleSystem>();

        var main = _windParticles.main;
        main.loop = true;
        main.playOnAwake = false;
        main.startLifetime = 0.65f;
        main.startSpeed = 6.5f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.14f);
        main.startColor = windParticleColor;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 60;

        var emission = _windParticles.emission;
        emission.rateOverTime = 24f;

        var shape = _windParticles.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;

        var colorOverLifetime = _windParticles.colorOverLifetime;
        colorOverLifetime.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.25f), new GradientAlphaKey(0f, 1f) });
        colorOverLifetime.color = new ParticleSystem.MinMaxGradient(g);

        ParticleSystemRenderer pr = pObj.GetComponent<ParticleSystemRenderer>();
        pr.material = GameParticlesUtility.GetSharedParticleMaterial();
        pr.renderMode = ParticleSystemRenderMode.Stretch;
        pr.lengthScale = 3.5f;
        pr.sortingOrder = 6;
    }

    private void RefreshVisuals()
    {
        if (_areaRenderer != null)
        {
            _areaRenderer.color = windActive ? zoneTintColor : new Color(zoneTintColor.r, zoneTintColor.g, zoneTintColor.b, 0.03f);
        }

        if (_windParticles != null && _box != null)
        {
            Vector2 dir = WorldWindDirection;
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

            // Dopasowujemy pozycję i kształt emitera do dolnej/wejściowej krawędzi strefy wiatru.
            var shape = _windParticles.shape;
            Bounds b = _box.bounds;
            shape.scale = new Vector3(Mathf.Max(0.2f, b.size.x * 0.85f), Mathf.Max(0.2f, b.size.y * 0.85f), 0.1f);

            var velOverLifetime = _windParticles.velocityOverLifetime;
            velOverLifetime.enabled = true;
            velOverLifetime.space = ParticleSystemSimulationSpace.World;
            velOverLifetime.x = dir.x * 6f;
            velOverLifetime.y = dir.y * 6f;
            velOverLifetime.z = 0f;

            var main = _windParticles.main;
            main.startSpeed = 0.5f;
            main.startRotation = -angle * Mathf.Deg2Rad;

            if (windActive)
            {
                if (!_windParticles.isPlaying) _windParticles.Play();
            }
            else
            {
                if (_windParticles.isPlaying) _windParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }

    private void OnDrawGizmosSelected()
    {
        BoxCollider2D box = GetComponent<BoxCollider2D>();
        if (box == null) return;

        Bounds b = box.bounds;
        Gizmos.color = windActive ? new Color(0.4f, 0.9f, 1f, 0.85f) : new Color(0.5f, 0.5f, 0.6f, 0.45f);
        Gizmos.DrawWireCube(b.center, b.size);

        Vector3 dir = WorldWindDirection;
        Vector3 start = b.center - dir * 0.6f;
        Vector3 end = b.center + dir * 0.9f;
        Gizmos.DrawLine(start, end);
        Gizmos.DrawWireSphere(end, 0.12f);
    }
}
