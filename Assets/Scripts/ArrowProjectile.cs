using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Typy strzał dostępnych w grze.
/// JAK EDYTOWAĆ: Dodając nowy typ strzały tutaj, dopisz jej obsługę w PlayerArrowShooter (kolor/obrażenia/odblokowanie)
/// oraz w metodzie HandleImpact() w ArrowProjectile.
/// </summary>
public enum ArrowType
{
    Standard,
    Heavy,
    Grapple,
    ArmorPiercing,
    Fire
}

/// <summary>
/// Zarządza lotem strzały, odbiciami od luster, aktywacją triggerów, specjalnymi efektami
/// (Heavy, Grapple, Armor-Piercing, Fire) oraz wbijaniem się WYŁĄCZNIE w dozwolone powierzchnie (ArrowStickySurface).
///
/// JAK DZIAŁA:
/// 1. PlayerArrowShooter tworzy obiekt strzały i wywołuje Launch(...), nadając jej prędkość, grawitację i typ.
/// 2. W trakcie lotu strzała jest triggerem (isTrigger = true), obraca się zgodnie z wektorem prędkości
///    i sprawdza kolizje w HandleImpact():
///    - FlammableObject (dla strzały Fire) -> podpala przeszkodę i niszczy strzałę.
///    - ArrowToggleTrigger / DualPlayerArrowTrigger -> aktywuje cel (wg ustawienia triggera).
///    - ArrowReflectiveSurface -> odbija strzałę pod kątem równym kątowi padania.
///    - IDamageable (np. ShieldedEnemy) -> zadaje obrażenia kierunkowe (przód/tył).
///    - PlayerController -> odpycha drugiego gracza (knockback).
///    - ArrowStickySurface (lub PressurePlate dla Heavy Arrow) -> strzała WBJA SIĘ i staje się platformą.
///    - Wszystkie pozostałe powierzchnie -> strzała NIE wbija się; odbija się nieszkodliwie i znika.
/// 3. Gdy strzała wbije się w ruchomą powierzchnię (np. MovingPlatform ze skryptem ArrowStickySurface),
///    śledzi jej ruch dzięki zapisaniu lokalnego offsetu względem trafionego obiektu.
///
/// JAK EDYTOWAĆ:
/// - requireStickySurface (domyślnie true): gwarantuje, że strzały zostają TYLKO na obiektach z ArrowStickySurface.
/// - nonStickyDeflectDuration: czas krótkiego „odskoku" wizualnego po trafieniu w twardą ścianę (0 = natychmiastowe zniszczenie).
/// - grappleRequiresStickySurface: włącz, jeśli strzała z linką ma łapać się tylko powierzchni z ArrowStickySurface.
/// - stuckGroundLayerName: nazwa warstwy nadawanej wbitej strzale ("Ground"), by gracze mogli po niej skakać.
/// </summary>
[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
public class ArrowProjectile : MonoBehaviour
{
    [Header("Typ strzały i statystyki specjalne")]
    [SerializeField] private ArrowType arrowType = ArrowType.Standard;
    [Min(0f)]
    [SerializeField] private float arrowWeight = 0f;
    [Min(0)]
    [SerializeField] private int maxPierces = 2;
    [Min(2f)]
    [SerializeField] private float grapplePullSpeed = 16f;
    [Min(0.2f)]
    [SerializeField] private float grappleStopDistance = 1.0f;

    [Header("Lot i czas życia")]
    [Min(0.1f)]
    [SerializeField] private float lifetime = 8f;

    [Tooltip("Jeśli true, wbite strzały zostają na stałe aż do przekroczenia limitu aktywnych strzał gracza.")]
    [SerializeField] private bool stayIndefinitely = true;

    [Min(0f)]
    [SerializeField] private float stuckLifetime = 4f;

    [SerializeField] private bool stickToSurfaces = true;

    [Tooltip("Jeśli true, strzały mogą się wbijać WYŁĄCZNIE w obiekty z komponentem ArrowStickySurface (oraz Heavy Arrow w PressurePlate).")]
    [SerializeField] private bool requireStickySurface = true;

    [Tooltip("Jeśli true, strzała Grapple zaczepia się tylko o powierzchnie z ArrowStickySurface (z włączonym Allow Grapple Attach).")]
    [SerializeField] private bool grappleRequiresStickySurface = false;

    [Tooltip("Czas (w sekundach) krótkiego odskoku i zanikania strzały po trafieniu w powierzchnię, w którą nie może się wbić (0 = usuń od razu).")]
    [Min(0f)]
    [SerializeField] private float nonStickyDeflectDuration = 0.28f;

    [SerializeField] private bool rotateAlongVelocity = true;

    [Header("Platforma z wbitej strzały")]
    [Tooltip("Dodaje PlatformEffector2D (jednostronna platforma), żeby gracze mogli wskakiwać na strzałę od dołu.")]
    [SerializeField] private bool useOneWayPlatformForPlayers = true;

    [Tooltip("Warstwa przypisywana wbitej strzale, aby PlayerController wykrywał ją jako podłoże (Ground).")]
    [SerializeField] private string stuckGroundLayerName = "Ground";

    [Header("Odbicia (Reflective Surfaces)")]
    [Min(0)]
    [SerializeField] private int maxReflections = 5;

    [Min(0.05f)]
    [SerializeField] private float defaultReflectBounciness = 1f;

    [Tooltip("Opcjonalne warstwy traktowane jako lustra nawet bez komponentu ArrowReflectiveSurface.")]
    [SerializeField] private LayerMask reflectiveLayers;

    [Tooltip("Opcjonalny tag traktowany jako lustro nawet bez komponentu ArrowReflectiveSurface.")]
    [SerializeField] private string reflectiveTag = "";

    [Header("Kolizje i obrażenia")]
    [SerializeField] private LayerMask hitLayers = ~0;
    [SerializeField] private bool hitPlayers = true;
    [SerializeField] private bool collideWithOtherArrows = false;

    [Header("Dynamiczne światło 2D na strzale")]
    [Tooltip("Jeśli true, lecące i wbite strzały emitują delikatną poświatę (FireArrow świeci jak pochodnia!).")]
    [SerializeField] private bool enableArrowLight = true;

    [Min(0f)]
    [SerializeField] private float knockbackForce = 7f;

    [Min(0f)]
    [SerializeField] private float arrowDamage = 25f;

    private Rigidbody2D _rb;
    private Collider2D _collider;
    private SpriteRenderer _spriteRenderer;
    private LineRenderer _ropeRenderer;
    private Material _ropeMaterial;
    private Light2D _arrowLight;
    private TrailRenderer _arrowTrail;

    private PlayerController _ownerPlayer;
    private Collider2D _ownerCollider;
    private Transform _ownerTransform;
    private Action<ArrowProjectile> _onDestroyedCallback;

    private bool _hasImpacted;
    private bool _isStuck;
    private bool _isDeflecting;
    private bool _isGrapplingOwner;
    private bool _ownerCollisionIgnored;
    private float _flightTimer;
    private float _stuckTimer;
    private float _deflectTimer;
    private float _deflectSpinSpeed;
    private Color _initialSpriteColor = Color.white;

    // Dane do śledzenia ruchomej powierzchni, w którą wbiła się strzała (np. MovingPlatform).
    private Transform _stuckSurfaceTransform;
    private Vector3 _stuckLocalPosition;
    private Quaternion _stuckLocalRotation;

    private Vector2 _prevPosition;
    private Vector2 _prevVelocity;
    private int _reflectionCount;
    private int _pierceCount;
    private Collider2D _lastReflectedCollider;
    private float _lastReflectTime = -999f;
    private readonly HashSet<int> _piercedColliderIds = new HashSet<int>();

    // Bufor dla ciągłego sprawdzania kolizji (swept raycast) — zapobiega przestrzeliwaniu cienkich ścian (np. StickyWall)
    // z bardzo bliskiej odległości oraz przy dużej prędkości lotu (bez alokacji GC).
    private readonly RaycastHit2D[] _sweepHits = new RaycastHit2D[16];
    private bool _hasImpactPoint;
    private Vector2 _impactPoint;
    private Vector2 _impactNormal;
    private Vector2 _impactMoveDir;

    public PlayerController OwnerPlayer => _ownerPlayer;
    public ArrowType Type => arrowType;
    public float ArrowWeight => arrowWeight;
    public float ArrowDamage => arrowDamage;
    public bool IsStuck => _isStuck;
    public bool IsTrackingSurface => _isStuck && _stuckSurfaceTransform != null;
    public int ReflectionCount => _reflectionCount;
    public float LaunchChargeNormalized { get; private set; }
    public float LaunchAimSeconds { get; private set; }

    public void SetLaunchAimInfo(float chargeNormalized, float aimSeconds)
    {
        LaunchChargeNormalized = Mathf.Clamp01(chargeNormalized);
        LaunchAimSeconds = Mathf.Max(0f, aimSeconds);
    }

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _collider = GetComponent<Collider2D>();
        _spriteRenderer = GetComponent<SpriteRenderer>();

        _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        _rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        _rb.freezeRotation = true;
    }

    private void OnDestroy()
    {
        if (_isGrapplingOwner && _ownerPlayer != null)
        {
            _ownerPlayer.StopGrapple();
        }

        // Sprzątamy dynamicznie utworzony materiał linki, aby nie powodować wycieków pamięci.
        if (_ropeMaterial != null)
        {
            Destroy(_ropeMaterial);
            _ropeMaterial = null;
        }

        NotifyOwnerReleased();
    }

    /// <summary>
    /// Inicjalizuje parametry strzały i wystrzeliwuje ją z podaną prędkością początkową.
    /// Wywoływane przez PlayerArrowShooter.FireArrow().
    /// </summary>
    public void Launch(
        ArrowType type,
        Vector2 initialVelocity,
        float gravityScale,
        PlayerController ownerPlayer,
        Collider2D ownerCollider,
        LayerMask validHitLayers,
        LayerMask reflectLayers,
        int maxBounces,
        float bounceMultiplier,
        float maxFlightLifetime,
        bool stayForever,
        float stuckDuration,
        bool oneWayPlatform,
        float impactKnockback,
        float weight,
        int pierceLimit,
        float grappleSpeed,
        float grappleStopDist,
        Sprite customSprite,
        Color tint,
        Action<ArrowProjectile> onDestroyed = null,
        float damage = 25f,
        Vector2? launchOrigin = null)
    {
        arrowType = type;
        arrowWeight = Mathf.Max(0f, weight);
        arrowDamage = Mathf.Max(0f, damage);
        maxPierces = Mathf.Max(0, pierceLimit);
        grapplePullSpeed = Mathf.Max(2f, grappleSpeed);
        grappleStopDistance = Mathf.Max(0.2f, grappleStopDist);

        _ownerPlayer = ownerPlayer;
        _ownerCollider = ownerCollider;
        _ownerTransform = ownerCollider != null ? ownerCollider.transform : null;
        _onDestroyedCallback = onDestroyed;

        hitLayers = validHitLayers;
        reflectiveLayers = reflectLayers;
        maxReflections = Mathf.Max(0, maxBounces);
        defaultReflectBounciness = Mathf.Max(0.05f, bounceMultiplier);
        lifetime = Mathf.Max(0.1f, maxFlightLifetime);
        stayIndefinitely = stayForever;
        stuckLifetime = Mathf.Max(0f, stuckDuration);
        useOneWayPlatformForPlayers = oneWayPlatform;
        knockbackForce = Mathf.Max(0f, impactKnockback);

        if (_spriteRenderer != null)
        {
            if (customSprite != null)
            {
                _spriteRenderer.sprite = customSprite;
            }
            else if (_spriteRenderer.sprite == null)
            {
                _spriteRenderer.sprite = ProceduralSpriteUtility.GetArrowSprite();
            }

            _spriteRenderer.color = tint;
            _initialSpriteColor = tint;
        }

        if (arrowType == ArrowType.Grapple)
        {
            SetupGrappleLine(tint);
        }

        if (enableArrowLight)
        {
            SetupArrowLight(tint);
        }

        SetupArrowTrail(tint);

        if (_collider != null)
        {
            _collider.isTrigger = true;
            _collider.usedByEffector = false;
        }

        // Ignorujemy kolizję z graczem, który wystrzelił strzałę, żeby nie trafił sam siebie przy spawnie.
        if (_ownerCollider != null && _collider != null)
        {
            Physics2D.IgnoreCollision(_collider, _ownerCollider, true);
            _ownerCollisionIgnored = true;
        }

        _rb.bodyType = RigidbodyType2D.Dynamic;
        _rb.gravityScale = gravityScale;
        _rb.linearVelocity = initialVelocity;

        _prevPosition = _rb.position;
        _prevVelocity = initialVelocity;
        _flightTimer = 0f;
        _stuckTimer = 0f;
        _deflectTimer = 0f;
        _hasImpacted = false;
        _isStuck = false;
        _isDeflecting = false;
        _isGrapplingOwner = false;
        _stuckSurfaceTransform = null;
        _pierceCount = 0;
        _piercedColliderIds.Clear();

        if (initialVelocity.sqrMagnitude > 0.001f)
        {
            AlignToDirection(initialVelocity.normalized);
        }

        // KLUCZOWA OCHRONA ANTY-PRZESTRZELENIOWA:
        // Sprawdzamy cały odcinek od środka gracza (launchOrigin) do punktu pojawienia się strzały (_rb.position).
        // Dzięki temu, nawet gdy gracz stoi przyklejony do cienkiej ściany (np. StickyWall o grubości 0.35u),
        // strzała NIGDY nie pojawi się za ścianą i nie przeleci przez solidny obiekt — trafi dokładnie w przednią powierzchnię!
        if (launchOrigin.HasValue)
        {
            Vector2 startOrigin = launchOrigin.Value;
            Vector2 spawnTarget = _rb.position;
            Vector2 dir = initialVelocity.sqrMagnitude > 0.001f ? initialVelocity.normalized : (Vector2)transform.right;
            _prevPosition = startOrigin;
            CheckSweptCollision(startOrigin, spawnTarget, dir);
            if (!_hasImpacted && _reflectionCount == 0)
            {
                _prevPosition = _rb.position;
            }
        }
    }

    private void SetupGrappleLine(Color tint)
    {
        _ropeRenderer = gameObject.AddComponent<LineRenderer>();
        _ropeRenderer.positionCount = 2;
        _ropeRenderer.startWidth = 0.06f;
        _ropeRenderer.endWidth = 0.06f;
        _ropeRenderer.useWorldSpace = true;
        _ropeRenderer.sortingOrder = _spriteRenderer != null ? _spriteRenderer.sortingOrder - 1 : 9;
        _ropeMaterial = new Material(Shader.Find("Sprites/Default"));
        _ropeRenderer.material = _ropeMaterial;
        _ropeRenderer.startColor = tint;
        _ropeRenderer.endColor = tint;
        UpdateGrappleLine();
    }

    private void SetupArrowLight(Color tint)
    {
        if (_arrowLight == null)
        {
            GameObject lightGo = new GameObject("ArrowPointLight2D");
            lightGo.transform.SetParent(transform, false);
            _arrowLight = lightGo.AddComponent<Light2D>();
        }

        _arrowLight.lightType = Light2D.LightType.Point;
        if (arrowType == ArrowType.Fire)
        {
            _arrowLight.color = new Color(1.0f, 0.62f, 0.22f, 1f);
            _arrowLight.intensity = 1.65f;
            _arrowLight.pointLightInnerRadius = 1.2f;
            _arrowLight.pointLightOuterRadius = 6.6f;
            _arrowLight.falloffIntensity = 0.55f;
            _arrowLight.shadowsEnabled = true;
            _arrowLight.shadowIntensity = 0.80f;
        }
        else
        {
            _arrowLight.color = Color.Lerp(tint, Color.white, 0.35f);
            _arrowLight.intensity = 0.85f;
            _arrowLight.pointLightInnerRadius = 0.4f;
            _arrowLight.pointLightOuterRadius = 2.9f;
            _arrowLight.falloffIntensity = 0.60f;
            _arrowLight.shadowsEnabled = false;
        }
    }

    private void SetupArrowTrail(Color tint)
    {
        if (_arrowTrail == null)
        {
            _arrowTrail = GetComponent<TrailRenderer>();
            if (_arrowTrail == null) _arrowTrail = gameObject.AddComponent<TrailRenderer>();
        }

        // Jasna, nieoświetlana smuga HDR (ponad DarknessMask = 35), dzięki czemu strzały świetnie widać w ciemnościach!
        _arrowTrail.time = arrowType == ArrowType.Fire ? 0.28f : 0.18f;
        _arrowTrail.startWidth = arrowType == ArrowType.Fire ? 0.18f : 0.11f;
        _arrowTrail.endWidth = 0.0f;
        _arrowTrail.minVertexDistance = 0.06f;
        _arrowTrail.sortingOrder = 38;
        _arrowTrail.sharedMaterial = GameParticlesUtility.GetSharedParticleMaterial();
        _arrowTrail.emitting = true;

        Color hdrStart = Color.Lerp(tint, Color.white, 0.35f) * (arrowType == ArrowType.Fire ? 1.85f : 1.35f);
        hdrStart.a = 0.92f;
        Color hdrEnd = tint;
        hdrEnd.a = 0f;

        Gradient grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(hdrStart, 0f), new GradientColorKey(hdrEnd, 1f) },
            new[] { new GradientAlphaKey(0.92f, 0f), new GradientAlphaKey(0f, 1f) });
        _arrowTrail.colorGradient = grad;

        if (_spriteRenderer != null)
        {
            _spriteRenderer.sharedMaterial = GameParticlesUtility.GetSharedParticleMaterial();
            _spriteRenderer.sortingOrder = 39;
        }
    }

    private void UpdateGrappleLine()
    {
        if (_ropeRenderer == null || _ownerTransform == null)
        {
            return;
        }

        _ropeRenderer.SetPosition(0, _ownerTransform.position);
        _ropeRenderer.SetPosition(1, transform.position);
    }

    private void Update()
    {
        if (arrowType == ArrowType.Grapple && !_isDeflecting)
        {
            UpdateGrappleLine();
        }

        // Animacja krótkiego odskoku i zanikania strzały po uderzeniu w twardą/nieprzylepną powierzchnię.
        if (_isDeflecting)
        {
            _deflectTimer += Time.deltaTime;
            transform.Rotate(0f, 0f, _deflectSpinSpeed * Time.deltaTime);

            if (_spriteRenderer != null && nonStickyDeflectDuration > 0f)
            {
                float t = Mathf.Clamp01(_deflectTimer / nonStickyDeflectDuration);
                Color c = _initialSpriteColor;
                c.a = 1f - t;
                _spriteRenderer.color = c;
            }

            if (_deflectTimer >= nonStickyDeflectDuration)
            {
                Destroy(gameObject);
            }
            return;
        }

        if (!_hasImpacted)
        {
            _flightTimer += Time.deltaTime;
            if (_flightTimer >= lifetime)
            {
                Destroy(gameObject);
            }
        }
        else if (_isStuck && !stayIndefinitely)
        {
            _stuckTimer += Time.deltaTime;
            if (_stuckTimer >= stuckLifetime)
            {
                Destroy(gameObject);
            }
        }
    }

    private void FixedUpdate()
    {
        if (_isStuck)
        {
            // Jeśli powierzchnia, w którą wbiła się strzała, porusza się (np. MovingPlatform),
            // utrzymujemy strzałę w jej lokalnej pozycji bez deformowania skali.
            if (_stuckSurfaceTransform != null)
            {
                Vector3 worldPos = _stuckSurfaceTransform.TransformPoint(_stuckLocalPosition);
                Quaternion worldRot = _stuckSurfaceTransform.rotation * _stuckLocalRotation;
                _rb.MovePosition(worldPos);
                transform.rotation = worldRot;
            }
            else if (_hasImpacted)
            {
                // Jeśli obiekt pod strzałą został zniszczony (np. spalony/usunięty), usuwamy wiszącą w powietrzu strzałę.
                Destroy(gameObject);
                return;
            }

            TryRestoreOwnerCollision();
            return;
        }

        if (_hasImpacted)
        {
            return;
        }

        // Ciągły test promieniowy (Swept Raycast) między pozycją z poprzedniej a bieżącej klatki fizyki.
        // Ponieważ lecąca strzała jest triggerem (isTrigger = true), wbudowane Continuous CCD z Box2D jej nie obejmuje —
        // nasz swept check gwarantuje, że nawet szybka strzała NIGDY nie przeleci przez cienką ścianę/StickyWall!
        Vector2 currentPos = _rb.position;
        Vector2 stepDelta = currentPos - _prevPosition;
        if (stepDelta.sqrMagnitude > 0.00001f)
        {
            CheckSweptCollision(_prevPosition, currentPos, stepDelta.normalized);
            if (_hasImpacted)
            {
                return;
            }
        }

        // Uwzględniamy wszystkie aktywne strefy wiatru (WindZone2D) oddziałujące na lecącą strzałę!
        Vector2 windAccel = WindZone2D.GetTotalArrowWindAt(_rb.position, arrowType);
        if (windAccel.sqrMagnitude > 0.0001f)
        {
            _rb.linearVelocity += windAccel * Time.fixedDeltaTime;
        }

        _prevPosition = _rb.position;
        _prevVelocity = _rb.linearVelocity;

        if (rotateAlongVelocity && _prevVelocity.sqrMagnitude > 0.01f)
        {
            AlignToDirection(_prevVelocity.normalized);
        }
    }

    /// <summary>
    /// Sprawdza kolizje wzdłuż odcinka [from -> to] w kolejności rosnącej odległości (0 alokacji GC).
    /// Zapobiega pojawianiu się strzały za ścianą przy strzale z bliska oraz tunelowaniu przez cienkie przeszkody.
    /// </summary>
    private void CheckSweptCollision(Vector2 from, Vector2 to, Vector2 moveDir)
    {
        Vector2 delta = to - from;
        float dist = delta.magnitude;
        if (dist <= 0.0001f)
        {
            return;
        }

        Vector2 dir = delta / dist;
        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = false,
            useTriggers = true
        };

        int count = Physics2D.Raycast(from, dir, filter, _sweepHits, dist + 0.04f);
        if (count == 0)
        {
            count = Physics2D.CircleCast(from, 0.06f, dir, filter, _sweepHits, dist);
        }

        if (count <= 0)
        {
            return;
        }

        // Sortujemy trafienia rosnąco po odległości, aby zawsze rozstrzygnąć najbliższą przeszkodę jako pierwszą.
        for (int i = 1; i < count; i++)
        {
            RaycastHit2D key = _sweepHits[i];
            int j = i - 1;
            while (j >= 0 && _sweepHits[j].distance > key.distance)
            {
                _sweepHits[j + 1] = _sweepHits[j];
                j--;
            }
            _sweepHits[j + 1] = key;
        }

        for (int i = 0; i < count; i++)
        {
            RaycastHit2D hit = _sweepHits[i];
            Collider2D col = hit.collider;
            if (col == null)
            {
                continue;
            }

            if (col == _ownerCollider || (_ownerTransform != null && col.transform.IsChildOf(_ownerTransform)))
            {
                continue;
            }

            if (!collideWithOtherArrows && col.GetComponentInParent<ArrowProjectile>() != null)
            {
                continue;
            }

            if (_piercedColliderIds.Contains(col.GetInstanceID()))
            {
                continue;
            }

            _hasImpactPoint = true;
            _impactPoint = hit.point;
            _impactNormal = hit.normal.sqrMagnitude > 0.001f ? hit.normal.normalized : -dir;
            _impactMoveDir = moveDir.sqrMagnitude > 0.001f ? moveDir.normalized : dir;

            int reflectionsBefore = _reflectionCount;
            HandleImpact(col);
            _hasImpactPoint = false;

            if (_hasImpacted || _reflectionCount > reflectionsBefore)
            {
                return;
            }
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        HandleImpact(other);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        HandleImpact(collision.collider);
    }

    /// <summary>
    /// Główna kolejka priorytetów kolizji strzały.
    /// JAK EDYTOWAĆ: Kolejność instrukcji 'if' decyduje o priorytecie (np. triggery i lustra działają przed warstwą Ground).
    /// </summary>
    private void HandleImpact(Collider2D other)
    {
        if (_hasImpacted || other == null)
        {
            return;
        }

        // Ignorujemy właściciela strzały i jego obiekty podrzędne.
        if (other == _ownerCollider || (_ownerTransform != null && other.transform.IsChildOf(_ownerTransform)))
        {
            return;
        }

        // Opcjonalnie ignorujemy inne strzały w locie/wbite.
        if (!collideWithOtherArrows && other.GetComponentInParent<ArrowProjectile>() != null)
        {
            return;
        }

        // Ignorujemy obiekty już przebite przez tę samą strzałę Armor-Piercing.
        if (_piercedColliderIds.Contains(other.GetInstanceID()))
        {
            return;
        }

        // 1. Strzała Ognista podpala obiekty z komponentem FlammableObject oraz zgaszone pochodnie TorchLight2D.
        FlammableObject flammable = other.GetComponentInParent<FlammableObject>();
        if (flammable != null && arrowType == ArrowType.Fire)
        {
            flammable.Ignite();
            _hasImpacted = true;
            Destroy(gameObject);
            return;
        }

        TorchLight2D torch = other.GetComponentInParent<TorchLight2D>();
        if (torch != null && !torch.IsLit)
        {
            torch.TryIgniteByArrow(arrowType);
            return;
        }

        // 2. Cele strzeleckie (ArrowToggleTrigger i DualPlayerArrowTrigger) sprawdzamy przed filtrem warstw.
        ArrowToggleTrigger toggleTrigger = other.GetComponentInParent<ArrowToggleTrigger>();
        if (toggleTrigger != null)
        {
            var behavior = toggleTrigger.OnArrowHit(this);
            if (arrowType == ArrowType.ArmorPiercing && behavior != ArrowToggleTrigger.ArrowHitBehavior.PassThrough)
            {
                if (TryConsumePierce(other)) return;
            }
            ApplyTriggerBehavior(behavior, other);
            return;
        }

        DualPlayerArrowTrigger dualTrigger = other.GetComponentInParent<DualPlayerArrowTrigger>();
        if (dualTrigger != null)
        {
            var behavior = dualTrigger.OnArrowHit(this);
            if (arrowType == ArrowType.ArmorPiercing && behavior != DualPlayerArrowTrigger.ArrowHitBehavior.PassThrough)
            {
                if (TryConsumePierce(other)) return;
            }
            ApplyTriggerBehavior(behavior, other);
            return;
        }

        // 3. Powierzchnie lustrzane odbijają lecącą strzałę.
        if (TryHandleReflection(other))
        {
            return;
        }

        // 4. Filtr warstw dla reszty obiektów (wrogowie, gracze, ściany).
        if ((hitLayers.value & (1 << other.gameObject.layer)) == 0)
        {
            return;
        }

        // 5. Przeciwnicy i inne obiekty implementujące IDamageable (np. ShieldedEnemy).
        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable != null)
        {
            Vector2 attackDir = _prevVelocity.sqrMagnitude > 0.001f
                ? _prevVelocity.normalized
                : (_rb.linearVelocity.sqrMagnitude > 0.001f ? _rb.linearVelocity.normalized : (Vector2)transform.right);

            HitResult hitResult = damageable.TakeHit(arrowDamage, transform.position, attackDir, gameObject);
            if (hitResult == HitResult.Ignored)
            {
                return;
            }

            if (hitResult == HitResult.Blocked)
            {
                // Zablokowane przez tarczę — strzała odbija się i znika.
                DeflectAndDestroy(other);
                return;
            }

            if (arrowType == ArrowType.ArmorPiercing && TryConsumePierce(other))
            {
                return;
            }

            _hasImpacted = true;
            Destroy(gameObject);
            return;
        }

        // 6. Drugi gracz (odrzut / knockback).
        PlayerController hitPlayer = other.GetComponentInParent<PlayerController>();
        if (hitPlayer != null)
        {
            if (!hitPlayers)
            {
                return;
            }

            ApplyPlayerKnockback(hitPlayer);
            if (arrowType == ArrowType.ArmorPiercing && TryConsumePierce(other))
            {
                return;
            }

            _hasImpacted = true;
            Destroy(gameObject);
            return;
        }

        // Ignorujemy inne strefy typu trigger (np. CameraLockZone, Checkpoint, monety, strefy wiatru).
        if (other.isTrigger)
        {
            return;
        }

        // Bloki fazowe (PlayerPhaseBlock) mogą przepuszczać strzały zgodnie ze swoją konfiguracją.
        PlayerPhaseBlock phaseBlock = other.GetComponentInParent<PlayerPhaseBlock>();
        if (phaseBlock != null && !phaseBlock.ShouldBlockArrow(this))
        {
            return;
        }

        // Platformy jednostronne (OneWayPlatform) mogą przepuszczać strzały wystrzelone od dołu w górę!
        OneWayPlatform oneWay = other.GetComponentInParent<OneWayPlatform>();
        if (oneWay != null && oneWay.ArrowsPassThroughFromBelow)
        {
            float vy = _prevVelocity.sqrMagnitude > 0.001f ? _prevVelocity.y : _rb.linearVelocity.y;
            if (vy > 0.05f)
            {
                return;
            }
        }

        // 7. Powierzchnie wyraźnie oznaczone jako NeutralSurface (nigdy nie pozwalają na wbicie).
        NeutralSurface neutral = other.GetComponentInParent<NeutralSurface>();
        if (neutral != null)
        {
            if (arrowType == ArrowType.ArmorPiercing && neutral.CanBePierced && TryConsumePierce(other))
            {
                return;
            }

            DeflectAndDestroy(other);
            return;
        }

        ArrowStickySurface stickySurface = other.GetComponentInParent<ArrowStickySurface>();

        // 8. Strzała Armor-Piercing może przebić przeszkodę przed wbiciem/odrzuceniem.
        bool canPierceThis = stickySurface == null || stickySurface.AllowArmorPiercingThrough;
        if (arrowType == ArrowType.ArmorPiercing && canPierceThis && TryConsumePierce(other))
        {
            return;
        }

        // 9. Strzała z linką (Grapple) przyciąga strzelca do punktu trafienia, po czym znika.
        if (arrowType == ArrowType.Grapple && _ownerPlayer != null)
        {
            bool canGrapple = !grappleRequiresStickySurface || (stickySurface != null && stickySurface.AllowGrappleAttach);
            if (canGrapple)
            {
                _hasImpacted = true;
                StartOwnerGrapple();
            }
            else
            {
                DeflectAndDestroy(other);
            }
            return;
        }

        // 10. Sprawdzamy, czy strzała ma prawo wbić się w tę powierzchnię:
        //     - Obiekty z ArrowStickySurface (i AllowArrowsToStick == true) -> TAK.
        //     - Płyty naciskowe PressurePlate trafione przez Heavy Arrow -> TAK (żeby zagadki wagowe działały).
        //     - Wszystkie pozostałe powierzchnie -> NIE (strzała nie wbija się, odskakuje i znika).
        PressurePlate plate = other.GetComponentInParent<PressurePlate>();
        bool isHeavyOnPlate = arrowType == ArrowType.Heavy && plate != null && plate.AcceptHeavyArrows;
        bool isAllowedSticky = stickySurface != null && stickySurface.AllowArrowsToStick;

        if (stickToSurfaces && (!requireStickySurface || isAllowedSticky || isHeavyOnPlate))
        {
            _hasImpacted = true;
            StickInPlace(other.transform);
            stickySurface?.NotifyArrowStuck(this);
            AudioManager.Play(SfxType.ArrowStick);
        }
        else
        {
            AudioManager.Play(SfxType.ArrowDeflect);
            DeflectAndDestroy(other);
        }
    }

    private bool TryConsumePierce(Collider2D other)
    {
        if (_pierceCount >= maxPierces)
        {
            return false;
        }

        _pierceCount++;
        _piercedColliderIds.Add(other.GetInstanceID());
        return true;
    }

    private void StartOwnerGrapple()
    {
        _isGrapplingOwner = true;
        if (_hasImpactPoint)
        {
            transform.position = _impactPoint;
            _rb.position = _impactPoint;
        }
        _rb.linearVelocity = Vector2.zero;
        _rb.angularVelocity = 0f;
        _rb.gravityScale = 0f;
        _rb.bodyType = RigidbodyType2D.Kinematic;

        if (_collider != null)
        {
            _collider.enabled = false;
        }

        _ownerPlayer.StartGrapple(transform.position, grapplePullSpeed, grappleStopDistance, () =>
        {
            _isGrapplingOwner = false;
            if (this != null && gameObject != null)
            {
                Destroy(gameObject);
            }
        });
    }

    private void ApplyTriggerBehavior(ArrowToggleTrigger.ArrowHitBehavior behavior, Collider2D hitCollider)
    {
        switch (behavior)
        {
            case ArrowToggleTrigger.ArrowHitBehavior.Stick:
                _hasImpacted = true;
                StickInPlace(hitCollider != null ? hitCollider.transform : null);
                break;
            case ArrowToggleTrigger.ArrowHitBehavior.Destroy:
                _hasImpacted = true;
                Destroy(gameObject);
                break;
            case ArrowToggleTrigger.ArrowHitBehavior.PassThrough:
                break;
        }
    }

    private void ApplyTriggerBehavior(DualPlayerArrowTrigger.ArrowHitBehavior behavior, Collider2D hitCollider)
    {
        switch (behavior)
        {
            case DualPlayerArrowTrigger.ArrowHitBehavior.Stick:
                _hasImpacted = true;
                StickInPlace(hitCollider != null ? hitCollider.transform : null);
                break;
            case DualPlayerArrowTrigger.ArrowHitBehavior.Destroy:
                _hasImpacted = true;
                Destroy(gameObject);
                break;
            case DualPlayerArrowTrigger.ArrowHitBehavior.PassThrough:
                break;
        }
    }

    /// <summary>
    /// Obsługuje strzałę trafiającą w powierzchnię, w którą NIE może się wbić.
    /// Natychmiast zwalnia slot w limicie strzał gracza, wyłącza kolizję i wykonuje krótki wizualny odskok przed usunięciem.
    /// </summary>
    private void DeflectAndDestroy(Collider2D hitSurface)
    {
        _hasImpacted = true;
        NotifyOwnerReleased();

        if (_ropeRenderer != null)
        {
            _ropeRenderer.enabled = false;
        }

        if (nonStickyDeflectDuration <= 0.001f)
        {
            Destroy(gameObject);
            return;
        }

        _isDeflecting = true;
        _deflectTimer = 0f;

        if (_collider != null)
        {
            _collider.enabled = false;
        }

        Vector2 incoming = _prevVelocity.sqrMagnitude > 0.001f ? _prevVelocity : _rb.linearVelocity;
        Vector2 dir = incoming.sqrMagnitude > 0.001f ? incoming.normalized : (Vector2)transform.right;

        // Wyznaczamy przybliżoną normalną ściany, żeby strzała ładnie odskoczyła od przeszkody.
        Vector2 normal = -dir;
        if (_hasImpactPoint)
        {
            normal = _impactNormal.sqrMagnitude > 0.001f ? _impactNormal.normalized : -dir;
            Vector2 snapPos = _impactPoint + normal * 0.14f;
            transform.position = snapPos;
            _rb.position = snapPos;
        }
        else if (hitSurface != null)
        {
            FindReflectionContact(hitSurface, dir, out Vector2 hitPt, out Vector2 surfaceNormal);
            if (surfaceNormal.sqrMagnitude > 0.001f)
            {
                normal = surfaceNormal.normalized;
                Vector2 snapPos = hitPt + normal * 0.14f;
                transform.position = snapPos;
                _rb.position = snapPos;
            }
        }

        Vector2 bounceVel = Vector2.Reflect(incoming, normal) * 0.25f + Vector2.up * 1.5f;
        _rb.bodyType = RigidbodyType2D.Dynamic;
        _rb.gravityScale = 2.2f;
        _rb.linearVelocity = bounceVel;
        _deflectSpinSpeed = (bounceVel.x >= 0f ? -1f : 1f) * 540f;
    }

    private void NotifyOwnerReleased()
    {
        if (_onDestroyedCallback != null)
        {
            Action<ArrowProjectile> cb = _onDestroyedCallback;
            _onDestroyedCallback = null;
            cb.Invoke(this);
        }
    }

    private bool TryHandleReflection(Collider2D other)
    {
        ArrowReflectiveSurface surface = other.GetComponentInParent<ArrowReflectiveSurface>();
        bool matchesLayer = (reflectiveLayers.value & (1 << other.gameObject.layer)) != 0;
        bool matchesTag = !string.IsNullOrEmpty(reflectiveTag) && other.CompareTag(reflectiveTag);

        if (surface == null && !matchesLayer && !matchesTag)
        {
            return false;
        }

        if (_reflectionCount >= maxReflections)
        {
            return false;
        }

        // Ochrona przed podwójnym odbiciem w tej samej klatce fizyki.
        if (_lastReflectedCollider == other && Time.time - _lastReflectTime < 0.05f)
        {
            return true;
        }

        Vector2 incomingVel = _prevVelocity.sqrMagnitude > 0.001f ? _prevVelocity : _rb.linearVelocity;
        if (incomingVel.sqrMagnitude < 0.001f)
        {
            incomingVel = (Vector2)transform.right * 5f;
        }

        Vector2 dir = incomingVel.normalized;
        Vector2 hitPoint;
        Vector2 normal;
        if (_hasImpactPoint)
        {
            hitPoint = _impactPoint;
            normal = _impactNormal.sqrMagnitude > 0.001f ? _impactNormal.normalized : -dir;
        }
        else
        {
            FindReflectionContact(other, dir, out hitPoint, out normal);
        }

        if (surface != null)
        {
            normal = surface.GetWorldNormal(normal);
        }

        float bounce = surface != null ? surface.BouncinessMultiplier : defaultReflectBounciness;
        Vector2 reflectedVel = Vector2.Reflect(incomingVel, normal) * bounce;

        Vector2 newPos = hitPoint + normal * 0.12f;
        _rb.position = newPos;
        transform.position = newPos;
        _rb.linearVelocity = reflectedVel;

        _prevPosition = newPos;
        _prevVelocity = reflectedVel;
        _reflectionCount++;
        _lastReflectedCollider = other;
        _lastReflectTime = Time.time;

        if (reflectedVel.sqrMagnitude > 0.001f)
        {
            AlignToDirection(reflectedVel.normalized);
        }

        surface?.NotifyArrowReflected(this, hitPoint, normal);
        return true;
    }

    private void FindReflectionContact(Collider2D target, Vector2 moveDir, out Vector2 hitPoint, out Vector2 normal)
    {
        float stepDist = (_rb.position - _prevPosition).magnitude + 0.85f;
        Vector2 rayOrigin = _prevPosition - moveDir * 0.35f;

        RaycastHit2D[] hits = Physics2D.RaycastAll(rayOrigin, moveDir, stepDist);
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].collider == target)
            {
                hitPoint = hits[i].point;
                normal = hits[i].normal;
                return;
            }
        }

        RaycastHit2D[] circleHits = Physics2D.CircleCastAll(rayOrigin, 0.14f, moveDir, stepDist);
        for (int i = 0; i < circleHits.Length; i++)
        {
            if (circleHits[i].collider == target)
            {
                hitPoint = circleHits[i].point;
                normal = circleHits[i].normal;
                return;
            }
        }

        Vector2 closest = target.ClosestPoint(_prevPosition);
        Vector2 away = _prevPosition - closest;
        hitPoint = closest;
        normal = away.sqrMagnitude > 0.0001f ? away.normalized : -moveDir;
    }

    private void ApplyPlayerKnockback(PlayerController target)
    {
        if (knockbackForce <= 0f)
        {
            return;
        }

        Rigidbody2D targetRb = target.GetComponent<Rigidbody2D>();
        if (targetRb == null)
        {
            return;
        }

        Vector2 dir = _prevVelocity.sqrMagnitude > 0.01f
            ? _prevVelocity.normalized
            : (_rb.linearVelocity.sqrMagnitude > 0.01f ? _rb.linearVelocity.normalized : (Vector2)transform.right);

        targetRb.AddForce(dir * knockbackForce, ForceMode2D.Impulse);
    }

    /// <summary>
    /// Zatrzymuje strzałę w miejscu, zamienia jej kolider w solidną (lub jednostronną) platformę na warstwie Ground
    /// i zapamiętuje powierzchnię bazową, aby poruszać się razem z nią (np. na MovingPlatform).
    /// </summary>
    private void StickInPlace(Transform surfaceTransform)
    {
        _isStuck = true;
        _stuckTimer = 0f;
        if (_arrowTrail != null) _arrowTrail.emitting = false;

        // Ustawiamy strzałę precyzyjnie na PRZEDNIEJ powierzchni ściany (grot wbity ~0.12u, trzon wystający w stronę gracza),
        // dzięki czemu strzała nigdy nie wystaje po drugiej stronie cienkiego StickyWall i jest wygodną platformą.
        Vector2 stickDir = _hasImpactPoint && _impactMoveDir.sqrMagnitude > 0.001f
            ? _impactMoveDir.normalized
            : (_prevVelocity.sqrMagnitude > 0.001f ? _prevVelocity.normalized : (Vector2)transform.right);

        if (_hasImpactPoint)
        {
            Vector2 snappedPos = _impactPoint - stickDir * 0.24f;
            transform.position = snappedPos;
            _rb.position = snappedPos;
        }
        else if (surfaceTransform != null)
        {
            Collider2D targetCol = surfaceTransform.GetComponent<Collider2D>();
            if (targetCol != null)
            {
                FindReflectionContact(targetCol, stickDir, out Vector2 contactPt, out _);
                Vector2 snappedPos = contactPt - stickDir * 0.24f;
                transform.position = snappedPos;
                _rb.position = snappedPos;
            }
        }

        _rb.linearVelocity = Vector2.zero;
        _rb.angularVelocity = 0f;
        _rb.gravityScale = 0f;
        _rb.bodyType = RigidbodyType2D.Kinematic;
        _rb.simulated = true;

        _stuckSurfaceTransform = surfaceTransform;
        if (_stuckSurfaceTransform != null)
        {
            _stuckLocalPosition = _stuckSurfaceTransform.InverseTransformPoint(transform.position);
            _stuckLocalRotation = Quaternion.Inverse(_stuckSurfaceTransform.rotation) * transform.rotation;
        }

        int groundLayer = LayerMask.NameToLayer(stuckGroundLayerName);
        if (groundLayer >= 0)
        {
            gameObject.layer = groundLayer;
        }

        if (_collider != null)
        {
            _collider.enabled = true;
            _collider.isTrigger = false;

            if (useOneWayPlatformForPlayers)
            {
                PlatformEffector2D effector = GetComponent<PlatformEffector2D>();
                if (effector == null)
                {
                    effector = gameObject.AddComponent<PlatformEffector2D>();
                }

                effector.useOneWay = true;
                effector.useOneWayGrouping = true;
                effector.surfaceArc = 160f;
                effector.rotationalOffset = -transform.eulerAngles.z;
                effector.useColliderMask = true;
                effector.colliderMask = ~0;
                _collider.usedByEffector = true;
            }
            else
            {
                _collider.usedByEffector = false;
            }
        }

        TryRestoreOwnerCollision();
    }

    private void TryRestoreOwnerCollision()
    {
        if (!_ownerCollisionIgnored || _collider == null || _ownerCollider == null)
        {
            return;
        }

        ColliderDistance2D dist = Physics2D.Distance(_collider, _ownerCollider);
        if (!dist.isOverlapped)
        {
            Physics2D.IgnoreCollision(_collider, _ownerCollider, false);
            _ownerCollisionIgnored = false;
        }
    }

    private void AlignToDirection(Vector2 dir)
    {
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        transform.rotation = Quaternion.Euler(0f, 0f, angle);
    }
}
