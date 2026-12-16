using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Klimatyczna pochodnia / latarnia 2D (URP Point Light 2D) z organicznym migotaniem ognia,
/// realnymi cieniami 2D i możliwością zapalania/gaszenia!
///
/// JAK DZIAŁA:
/// - Domyślnie płonie od razu ('startLit = true'), rzucając ciepłe, lekko migoczące światło oraz delikatne iskierki.
/// - Jeśli odznaczysz 'startLit = false', pochodnia zaczyna ZGASZONA — gracze mogą ją wtedy rozpalić
///   przyciskiem Interakcji (E / Enter / Y), Strzałą Ognia (FireArrow) albo triggerem (ITriggerable)!
/// - Współpracuje z ShadowCaster2D na ścianach i drzwiach, tworząc miękkie stożki światła w ciemnych korytarzach.
///
/// JAK EDYTOWAĆ:
/// - Zmień 'Flame Color', 'Base Intensity' i 'Outer Radius' (np. ciepły pomarańcz w jaskiniach, turkus w kapliczce,
///   szkarłat na arenie bossa).
/// - Odznacz 'Start Lit', jeśli chcesz stworzyć zagadkę lub ciemny pokój, który gracze sami rozświetlają!
/// - Zaznacz 'Any Arrow Can Ignite', jeśli zwykłe strzały (nie tylko FireArrow) też mają móc zapalić zgaszoną pochodnię.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class TorchLight2D : MonoBehaviour, IInteractable, ITriggerable
{
    [Header("Stan początkowy i interakcja")]
    [Tooltip("Jeśli true, pochodnia płonie od startu gry. Jeśli false, zaczyna zgaszona (można ją zapalić!).")]
    [SerializeField] private bool startLit = true;

    [Tooltip("Czy gracz może zapalić zgaszoną pochodnię przyciskiem Interakcji (E / Enter / Y).")]
    [SerializeField] private bool allowManualIgnite = true;

    [Tooltip("Czy dowolna strzała (nie tylko Strzała Ognia) może zapalić zgaszoną pochodnię.")]
    [SerializeField] private bool anyArrowCanIgnite = false;

    [Header("Parametry światła 2D")]
    [SerializeField] private Color flameColor = new Color(1.0f, 0.68f, 0.28f, 1f);
    [SerializeField] private Color unlitSpriteColor = new Color(0.32f, 0.30f, 0.34f, 1f);

    [Min(0.1f)]
    [SerializeField] private float baseIntensity = 1.45f;

    [Min(0.2f)]
    [SerializeField] private float innerRadius = 1.0f;

    [Min(0.5f)]
    [SerializeField] private float outerRadius = 6.2f;

    [Range(0f, 1f)]
    [SerializeField] private float falloffIntensity = 0.58f;

    [SerializeField] private bool castShadows = true;

    [Range(0f, 1f)]
    [SerializeField] private float shadowStrength = 0.86f;

    [Header("Migotanie płomienia i cząsteczki")]
    [Range(0f, 0.35f)]
    [SerializeField] private float flickerAmount = 0.10f;

    [Min(0.5f)]
    [SerializeField] private float flickerSpeed = 7.5f;

    [SerializeField] private bool emitEmberSparks = true;

    [Min(0.3f)]
    [SerializeField] private float emberInterval = 1.6f;

    [Header("Zdarzenia (Events)")]
    public UnityEvent onIgnited;
    public UnityEvent onExtinguished;

    [Header("Stan w trakcie gry (tylko do odczytu)")]
    [SerializeField] private bool isLit;

    private Light2D _light2D;
    private SpriteRenderer _spriteRenderer;
    private float _noiseOffset;
    private float _emberTimer;
    private float _currentIntensityFactor;

    public bool IsLit => isLit;
    public bool AnyArrowCanIgnite => anyArrowCanIgnite;
    public string InteractionPrompt => isLit ? "" : L.Get("prompt.light_torch");

    private void Reset()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
    }

    private void Awake()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;

        _noiseOffset = Random.Range(0f, 100f);
        _emberTimer = Random.Range(0.2f, emberInterval);
        EnsureVisualsAndLight();

        isLit = startLit;
        _currentIntensityFactor = isLit ? 1f : 0f;
        ApplyVisualState();
    }

    private void Update()
    {
        if (_light2D == null) return;

        float targetFactor = isLit ? 1f : 0f;
        _currentIntensityFactor = Mathf.MoveTowards(_currentIntensityFactor, targetFactor, Time.deltaTime * 4f);

        bool active = _currentIntensityFactor > 0.005f;
        if (_light2D.enabled != active) _light2D.enabled = active;

        if (!active) return;

        float noise = Mathf.PerlinNoise(_noiseOffset, Time.time * flickerSpeed) * 2f - 1f;
        float flicker = 1f + noise * flickerAmount;
        _light2D.intensity = baseIntensity * _currentIntensityFactor * flicker;
        _light2D.pointLightOuterRadius = outerRadius * (1f + noise * flickerAmount * 0.35f);

        if (isLit && emitEmberSparks)
        {
            _emberTimer -= Time.deltaTime;
            if (_emberTimer <= 0f)
            {
                _emberTimer = emberInterval * Random.Range(0.7f, 1.35f);
                GameParticlesUtility.SpawnJumpBurst(transform.position + Vector3.up * 0.2f, flameColor, 2);
            }
        }
    }

    public bool CanInteract(PlayerController player)
    {
        return allowManualIgnite && !isLit;
    }

    public void Interact(PlayerController player)
    {
        if (!CanInteract(player)) return;
        SetLit(true);
    }

    public void SetTriggered(bool active)
    {
        SetLit(active);
    }

    public bool TryIgniteByArrow(ArrowType arrowType)
    {
        if (isLit) return false;
        if (arrowType == ArrowType.Fire || anyArrowCanIgnite)
        {
            SetLit(true);
            return true;
        }
        return false;
    }

    public void SetLit(bool lit)
    {
        if (isLit == lit) return;
        isLit = lit;
        ApplyVisualState();

        if (isLit)
        {
            AudioManager.Play(SfxType.TriggerActivate);
            GameParticlesUtility.SpawnDamageSparks(transform.position + Vector3.up * 0.15f, flameColor, 10);
            onIgnited?.Invoke();
        }
        else
        {
            onExtinguished?.Invoke();
        }
    }

    public void SetLitFromSave(bool lit)
    {
        isLit = lit;
        _currentIntensityFactor = lit ? 1f : 0f;
        ApplyVisualState();
        if (_light2D != null) _light2D.enabled = lit;
    }

    private void ApplyVisualState()
    {
        if (_spriteRenderer != null)
        {
            _spriteRenderer.color = isLit ? flameColor : unlitSpriteColor;
        }
    }

    private void EnsureVisualsAndLight()
    {
        _spriteRenderer = GetComponent<SpriteRenderer>();
        if (_spriteRenderer == null)
        {
            _spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
            _spriteRenderer.sprite = ProceduralSpriteUtility.GetSquareSprite();
            _spriteRenderer.sortingOrder = 1;
        }

        _light2D = GetComponentInChildren<Light2D>();
        if (_light2D == null)
        {
            GameObject lightGo = new GameObject("TorchPointLight2D");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.25f, 0f);
            _light2D = lightGo.AddComponent<Light2D>();
        }

        _light2D.lightType = Light2D.LightType.Point;
        _light2D.color = flameColor;
        _light2D.pointLightInnerRadius = innerRadius;
        _light2D.pointLightOuterRadius = outerRadius;
        _light2D.falloffIntensity = falloffIntensity;
        _light2D.shadowsEnabled = castShadows;
        _light2D.shadowIntensity = shadowStrength;
    }
}
