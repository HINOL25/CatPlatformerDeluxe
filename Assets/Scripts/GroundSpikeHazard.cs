using UnityEngine;

/// <summary>
/// Wysuwające się z ziemi kolce (GroundSpikeHazard) używane przez Bossa (i ewentualne pułapki na poziomach)
/// z nieinwazyjną, diegetyczną sygnalizacją przed wyskokiem (szczelina świetlna na podłożu + cząsteczki kurzu/iskier
/// + delikatnie drżący wierzchołek kolca przed właściwym uderzeniem).
///
/// JAK DZIAŁA:
/// 1. TELEGRAPH (domyślnie ~0.95s): kolider obrażeń jest WYŁĄCZONY. Na podłożu pojawia się subtelna pulsująca
///    szczelina, unoszą się cząsteczki kurzu/iskier, a z ziemi lekko wychyla się i drży sam czubek kolca.
///    Dzięki temu gracz instynktownie widzi zagrożenie bez zasłaniających ekran napisów UI!
/// 2. ERUPT + HOLD: kolce błyskawicznie strzelają w górę, włączają trigger zadający obrażenia i lekki wyrzut w górę,
///    po czym utrzymują się przez 'holdDuration'.
/// 3. RETRACT: płynnie chowają się z powrotem w podłoże i obiekt automatycznie się niszczy.
///
/// JAK EDYTOWAĆ:
/// - Możesz wywoływać statycznie GroundSpikeHazard.Spawn(floorPos, tintColor, telegraph, hold, damage) z dowolnego bossa lub pułapki.
/// - Dopasuj 'Spike Height', 'Telegraph Duration' i 'Damage' w metodzie Initialize() lub w Inspektorze (jeśli używasz jako prefab).
/// </summary>
public class GroundSpikeHazard : MonoBehaviour
{
    private enum Phase { Telegraph, Erupt, Hold, Retract }

    [Header("Parametry czasowe i obrażenia")]
    [Min(0.2f)]
    [SerializeField] private float telegraphDuration = 0.95f;
    [Min(0.03f)]
    [SerializeField] private float eruptDuration = 0.08f;
    [Min(0.1f)]
    [SerializeField] private float holdDuration = 0.85f;
    [Min(0.05f)]
    [SerializeField] private float retractDuration = 0.25f;

    [Min(0.5f)]
    [SerializeField] private float spikeHeight = 1.65f;
    [Min(0.3f)]
    [SerializeField] private float spikeWidth = 0.85f;

    [Min(0f)]
    [SerializeField] private float damage = 25f;
    [Min(0f)]
    [SerializeField] private float knockbackUpForce = 10f;

    [Header("Kolory diegetycznego telegrafu")]
    [SerializeField] private Color telegraphGlowColor = new Color(1f, 0.55f, 0.22f, 0.85f);
    [SerializeField] private Color spikeBodyColor = new Color(0.85f, 0.88f, 0.96f, 1f);

    private Phase _phase = Phase.Telegraph;
    private float _timer;
    private float _particleTickTimer;

    private Transform _spikeVisualRoot;
    private SpriteRenderer _crackGlowRenderer;
    private BoxCollider2D _damageCollider;
    private ParticleSystem _rumbleParticles;

    private static Sprite _proceduralSpikeSprite;

    /// <summary>
    /// Tworzy w locie obiekt kolców wyrastających z podanego punktu podłogi 'floorWorldPos'.
    /// </summary>
    public static GroundSpikeHazard Spawn(
        Vector3 floorWorldPos,
        Color accentColor,
        float telegraphSec = 0.95f,
        float holdSec = 0.85f,
        float dmg = 25f,
        float height = 1.65f)
    {
        GameObject obj = new GameObject("Boss_GroundSpike");
        obj.transform.position = floorWorldPos;

        GroundSpikeHazard spike = obj.AddComponent<GroundSpikeHazard>();
        spike.Initialize(accentColor, telegraphSec, holdSec, dmg, height);
        return spike;
    }

    public void Initialize(Color accentColor, float telegraphSec, float holdSec, float dmg, float height)
    {
        telegraphGlowColor = accentColor;
        spikeBodyColor = Color.Lerp(Color.white, accentColor, 0.35f);
        telegraphDuration = Mathf.Max(0.25f, telegraphSec);
        holdDuration = Mathf.Max(0.15f, holdSec);
        damage = Mathf.Max(0f, dmg);
        spikeHeight = Mathf.Max(0.6f, height);

        BuildVisualsAndCollider();
        EnterPhase(Phase.Telegraph);
    }

    private void Awake()
    {
        if (_spikeVisualRoot == null && _damageCollider == null)
        {
            // Pozwala używać skryptu również jako samodzielny prefab bez wywoływania Initialize().
            BuildVisualsAndCollider();
            EnterPhase(Phase.Telegraph);
        }
    }

    private void BuildVisualsAndCollider()
    {
        if (_spikeVisualRoot != null) return;

        // 1. Subtelna świecąca szczelina w podłożu (diegetyczny telegraf)
        GameObject crackObj = new GameObject("FloorCrackGlow");
        crackObj.transform.SetParent(transform, false);
        crackObj.transform.localPosition = new Vector3(0f, 0.05f, 0f);
        crackObj.transform.localScale = new Vector3(spikeWidth * 1.15f, 0.14f, 1f);
        _crackGlowRenderer = crackObj.AddComponent<SpriteRenderer>();
        _crackGlowRenderer.sprite = ProceduralSpriteUtility.GetSquareSprite();
        _crackGlowRenderer.color = telegraphGlowColor;
        _crackGlowRenderer.sortingOrder = 7;

        // 2. Wizualizacja 3 ząbków kolców (pivot przy samej podłodze)
        GameObject rootObj = new GameObject("SpikeCluster");
        rootObj.transform.SetParent(transform, false);
        _spikeVisualRoot = rootObj.transform;

        Sprite triSprite = GetSpikeSprite();
        float[] xOffsets = { -0.24f * spikeWidth, 0f, 0.24f * spikeWidth };
        float[] hMults = { 0.72f, 1.0f, 0.76f };
        for (int i = 0; i < 3; i++)
        {
            GameObject tooth = new GameObject($"Tooth_{i}");
            tooth.transform.SetParent(_spikeVisualRoot, false);
            tooth.transform.localPosition = new Vector3(xOffsets[i], 0f, 0f);
            tooth.transform.localScale = new Vector3(spikeWidth * 0.44f, spikeHeight * hMults[i], 1f);
            SpriteRenderer sr = tooth.AddComponent<SpriteRenderer>();
            sr.sprite = triSprite;
            sr.color = spikeBodyColor;
            sr.sortingOrder = i == 1 ? 9 : 8;
        }

        // 3. Kolider obrażeń (aktywny WYŁĄCZNIE po wyskoku!)
        _damageCollider = gameObject.AddComponent<BoxCollider2D>();
        _damageCollider.isTrigger = true;
        _damageCollider.size = new Vector2(spikeWidth * 0.78f, spikeHeight * 0.85f);
        _damageCollider.offset = new Vector2(0f, spikeHeight * 0.42f);
        _damageCollider.enabled = false;

        // 4. Ciągłe cząsteczki unoszącego się kurzu/iskier w fazie telegrafu
        GameObject psObj = new GameObject("TelegraphDust");
        psObj.transform.SetParent(transform, false);
        psObj.transform.localPosition = new Vector3(0f, 0.06f, 0f);
        _rumbleParticles = psObj.AddComponent<ParticleSystem>();

        var main = _rumbleParticles.main;
        main.loop = true;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.48f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.9f, 2.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.14f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.92f, 0.90f, 0.84f, 0.9f),
            telegraphGlowColor);
        main.gravityModifier = 0.55f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = _rumbleParticles.emission;
        emission.rateOverTime = 26f;

        var shape = _rumbleParticles.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(spikeWidth, 0.08f, 0.1f);

        ParticleSystemRenderer pr = psObj.GetComponent<ParticleSystemRenderer>();
        pr.material = GameParticlesUtility.GetSharedParticleMaterial();
        pr.sortingOrder = 10;
    }

    private void EnterPhase(Phase next)
    {
        _phase = next;
        _timer = 0f;

        switch (_phase)
        {
            case Phase.Telegraph:
                if (_damageCollider != null) _damageCollider.enabled = false;
                if (_spikeVisualRoot != null) _spikeVisualRoot.localScale = new Vector3(1f, 0.06f, 1f);
                if (_rumbleParticles != null) _rumbleParticles.Play();
                break;

            case Phase.Erupt:
                if (_rumbleParticles != null) _rumbleParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                if (_damageCollider != null) _damageCollider.enabled = true;
                GameParticlesUtility.SpawnBurst(
                    transform.position + Vector3.up * 0.15f,
                    telegraphGlowColor,
                    count: 12, minSpeed: 2.2f, maxSpeed: 5.5f,
                    minSize: 0.08f, maxSize: 0.16f, lifetime: 0.30f,
                    gravity: 1.4f, directionAngle: 90f, arcSpread: 110f, sortingOrder: 11);
                AudioManager.Play(SfxType.BreakableWallSmash, 0.55f, 0.12f);
                break;

            case Phase.Hold:
                if (_spikeVisualRoot != null)
                {
                    _spikeVisualRoot.localScale = Vector3.one;
                    _spikeVisualRoot.localPosition = Vector3.zero;
                }
                break;

            case Phase.Retract:
                if (_damageCollider != null) _damageCollider.enabled = false;
                break;
        }
    }

    private void Update()
    {
        if (Time.timeScale <= 0f) return;

        _timer += Time.deltaTime;

        switch (_phase)
        {
            case Phase.Telegraph:
            {
                float t = Mathf.Clamp01(_timer / telegraphDuration);

                // Nieinwazyjna sygnalizacja: pulsująca szczelina + lekko drżący czubek kolca wychylający się tuż przed wyskokiem!
                float pulse = 0.55f + 0.45f * Mathf.Sin(Time.time * Mathf.Lerp(10f, 34f, t));
                if (_crackGlowRenderer != null)
                {
                    Color c = telegraphGlowColor;
                    c.a = Mathf.Lerp(0.35f, 1f, t) * pulse;
                    _crackGlowRenderer.color = c;
                    _crackGlowRenderer.transform.localScale = new Vector3(spikeWidth * Mathf.Lerp(0.75f, 1.25f, t), 0.12f + 0.08f * t, 1f);
                }

                if (_spikeVisualRoot != null)
                {
                    float peekY = Mathf.Lerp(0.05f, 0.20f, t * t);
                    float shakeX = Mathf.Sin(Time.time * 65f) * 0.045f * t;
                    _spikeVisualRoot.localScale = new Vector3(1f, peekY, 1f);
                    _spikeVisualRoot.localPosition = new Vector3(shakeX, 0f, 0f);
                }

                _particleTickTimer -= Time.deltaTime;
                if (_particleTickTimer <= 0f)
                {
                    _particleTickTimer = 0.25f;
                }

                if (_timer >= telegraphDuration)
                {
                    EnterPhase(Phase.Erupt);
                }
                break;
            }

            case Phase.Erupt:
            {
                float t = Mathf.Clamp01(_timer / eruptDuration);
                float easeOut = 1f - (1f - t) * (1f - t);
                if (_spikeVisualRoot != null)
                {
                    _spikeVisualRoot.localPosition = Vector3.zero;
                    _spikeVisualRoot.localScale = new Vector3(Mathf.Lerp(1.18f, 1f, easeOut), Mathf.Lerp(0.20f, 1.08f, easeOut), 1f);
                }

                if (_timer >= eruptDuration)
                {
                    EnterPhase(Phase.Hold);
                }
                break;
            }

            case Phase.Hold:
            {
                if (_crackGlowRenderer != null)
                {
                    Color c = telegraphGlowColor;
                    c.a = 0.5f;
                    _crackGlowRenderer.color = c;
                }
                if (_timer >= holdDuration)
                {
                    EnterPhase(Phase.Retract);
                }
                break;
            }

            case Phase.Retract:
            {
                float t = Mathf.Clamp01(_timer / retractDuration);
                if (_spikeVisualRoot != null)
                {
                    _spikeVisualRoot.localScale = new Vector3(1f, Mathf.Lerp(1f, 0f, t), 1f);
                }
                if (_crackGlowRenderer != null)
                {
                    Color c = telegraphGlowColor;
                    c.a = (1f - t) * 0.5f;
                    _crackGlowRenderer.color = c;
                }
                if (_timer >= retractDuration)
                {
                    Destroy(gameObject);
                }
                break;
            }
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryDamagePlayer(other);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        TryDamagePlayer(other);
    }

    private void TryDamagePlayer(Collider2D other)
    {
        if (_phase != Phase.Erupt && _phase != Phase.Hold) return;
        if (other == null) return;

        PlayerVitals vitals = other.GetComponentInParent<PlayerVitals>();
        if (vitals == null || vitals.IsDowned) return;

        vitals.TakeDamage(damage);
        if (vitals.JustRespawnedThisFrame || vitals.IsDowned) return;

        if (knockbackUpForce > 0f)
        {
            Rigidbody2D rb = vitals.GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                float pushX = Mathf.Sign(vitals.transform.position.x - transform.position.x) * 4.5f;
                rb.linearVelocity = new Vector2(pushX, knockbackUpForce);
            }
        }
    }

    /// <summary>
    /// Tworzy proceduralny pixel-artowy kolec (trójkąt z pivotem u samej podstawy y = 0).
    /// </summary>
    private static Sprite GetSpikeSprite()
    {
        if (_proceduralSpikeSprite != null) return _proceduralSpikeSprite;

        const int w = 24;
        const int h = 48;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            name = "ProceduralSpikeTex",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        float midX = (w - 1) * 0.5f;
        for (int y = 0; y < h; y++)
        {
            float ny = (float)y / (h - 1); // 0 na dole -> 1 na szczycie
            float halfWidth = (1f - ny) * (w * 0.48f);

            for (int x = 0; x < w; x++)
            {
                float dx = Mathf.Abs(x - midX);
                if (dx <= halfWidth)
                {
                    bool edge = (halfWidth - dx) < 2f || y < 2;
                    bool highlight = x < midX && !edge;
                    Color c = edge
                        ? new Color(0.22f, 0.24f, 0.32f, 1f)
                        : (highlight ? Color.white : new Color(0.75f, 0.78f, 0.86f, 1f));
                    tex.SetPixel(x, y, c);
                }
                else
                {
                    tex.SetPixel(x, y, Color.clear);
                }
            }
        }

        tex.Apply();
        _proceduralSpikeSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0f), h);
        _proceduralSpikeSprite.name = "ProceduralSpikeSprite";
        return _proceduralSpikeSprite;
    }
}
