using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Obiekt odnawiający życie gracza (HealthPickup / Lecznicza Kula) z konfigurowalną zmienną 'healAmount'.
/// W pełni zgodny z architekturą Netcode (CoopNet.IsAuthoritative + CoopNet.BroadcastEvent) oraz lokalizacją PL/EN/DE!
///
/// JAK DZIAŁA:
/// - Gdy ranny gracz wejdzie w kolider (isTrigger = true), obiekt przywraca mu 'healAmount' punktów HP
///   (lub OBU kotom, jeśli zaznaczono 'healBothPlayers').
/// - Gdy 'onlyPickUpIfInjured = true' (domyślnie), kot z pełnym HP nie zmarnuje apteczki przez przypadek!
/// - Po zebraniu odtwarza SfxType.HealPickup, sypie leczniczymi iskrami i ukrywa się aż do resetu przy Checkpoincie
///   ('respawnOnCheckpointReset = true') lub upływu czasu 'respawnAfterSeconds'.
///
/// JAK EDYTOWAĆ:
/// - Zmień 'Heal Amount' w Inspektorze (np. 25, 35, 50, 100), aby dokładnie określić ile HP ma odnawiać ten obiekt!
/// - Zaznacz 'Heal Both Players', aby stworzyć wspólną kulę leczącą oba koty naraz (np. przed areną Bossa).
/// - Odznacz 'Respawn On Checkpoint Reset', jeśli obiekt ma być jednorazowy w trakcie całej sesji.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class HealthPickup : MonoBehaviour
{
    [Header("Ustawienia leczenia")]
    [Tooltip("Ile punktów życia (HP) odnawia ten obiekt po zebraniu.")]
    [Min(1f)]
    [SerializeField] private float healAmount = 35f;

    [Tooltip("Jeśli true, leczy OBU graczy (Kuro i Shiro) naraz zamiast tylko tego, który zebrał obiekt.")]
    [SerializeField] private bool healBothPlayers = false;

    [Tooltip("Jeśli true (domyślnie), gracz z pełnym HP nie podniesie obiektu, żeby go nie zmarnować.")]
    [SerializeField] private bool onlyPickUpIfInjured = true;

    [Header("Odradzanie obiektu")]
    [Tooltip("Jeśli true, obiekt pojawia się ponownie po resecie graczy na Checkpoincie.")]
    [SerializeField] private bool respawnOnCheckpointReset = true;

    [Tooltip("Opcjonalny czas (w sekundach) automatycznego odrodzenia (0 = nie odradza się czasowo).")]
    [Min(0f)]
    [SerializeField] private float respawnAfterSeconds = 0f;

    [Header("Wygląd i lewitacja")]
    [SerializeField] private SpriteRenderer visualRenderer;
    [SerializeField] private Color orbColor = new Color(0.28f, 0.96f, 0.56f, 1f);
    [SerializeField] private Color coreColor = new Color(1.0f, 0.42f, 0.54f, 1f);
    [Min(0f)]
    [SerializeField] private float bobAmplitude = 0.12f;
    [Min(0f)]
    [SerializeField] private float bobSpeed = 3.2f;

    [Header("Zdarzenia (Events)")]
    public UnityEvent<PlayerVitals> onPickedUp;

    [Header("Stan w trakcie gry (tylko do odczytu)")]
    [SerializeField] private bool isCollected;

    private Collider2D _collider;
    private Light2D _light2D;
    private Transform _coreVisual;
    private Vector3 _basePosition;
    private float _respawnTimer;

    public float HealAmount { get => healAmount; set => healAmount = Mathf.Max(1f, value); }
    public bool HealBothPlayers { get => healBothPlayers; set => healBothPlayers = value; }
    public bool IsCollected => isCollected;

    private void Reset()
    {
        _collider = GetComponent<Collider2D>();
        if (_collider != null) _collider.isTrigger = true;
        visualRenderer = GetComponent<SpriteRenderer>();
    }

    private void Awake()
    {
        _collider = GetComponent<Collider2D>();
        if (_collider != null) _collider.isTrigger = true;
        if (visualRenderer == null) visualRenderer = GetComponent<SpriteRenderer>();
        _basePosition = transform.position;
        EnsureVisualsAndLight();
        ApplyVisualState();
    }

    private void OnEnable()
    {
        Checkpoint.OnAllPlayersRespawnedAtCheckpoint += HandleCheckpointReset;
    }

    private void OnDisable()
    {
        Checkpoint.OnAllPlayersRespawnedAtCheckpoint -= HandleCheckpointReset;
    }

    private void OnValidate()
    {
        healAmount = Mathf.Max(1f, healAmount);
        respawnAfterSeconds = Mathf.Max(0f, respawnAfterSeconds);
        bobAmplitude = Mathf.Max(0f, bobAmplitude);
        bobSpeed = Mathf.Max(0f, bobSpeed);
    }

    private void Update()
    {
        if (isCollected)
        {
            if (respawnAfterSeconds > 0f)
            {
                _respawnTimer -= Time.deltaTime;
                if (_respawnTimer <= 0f)
                {
                    RestorePickup();
                }
            }
            return;
        }

        if (bobAmplitude > 0f && bobSpeed > 0f)
        {
            float yOff = Mathf.Sin(Time.time * bobSpeed + _basePosition.x) * bobAmplitude;
            transform.position = _basePosition + new Vector3(0f, yOff, 0f);
        }

        if (_coreVisual != null)
        {
            float pulse = 0.88f + 0.16f * Mathf.Sin(Time.time * 5.2f);
            _coreVisual.localScale = Vector3.one * (0.52f * pulse);
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryCollect(other);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        TryCollect(other);
    }

    private void TryCollect(Collider2D other)
    {
        if (!CoopNet.IsAuthoritative || isCollected || other == null) return;

        PlayerVitals vitals = other.GetComponentInParent<PlayerVitals>();
        if (vitals == null || vitals.IsDowned) return;

        if (healBothPlayers)
        {
            PlayerVitals[] all = FindObjectsByType<PlayerVitals>(FindObjectsSortMode.None);
            bool anyInjured = false;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && !all[i].IsDowned && all[i].CurrentHealth < all[i].MaxHealth - 0.01f)
                {
                    anyInjured = true;
                    break;
                }
            }

            if (onlyPickUpIfInjured && !anyInjured) return;

            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && !all[i].IsDowned)
                {
                    all[i].Heal(healAmount);
                }
            }
        }
        else
        {
            if (onlyPickUpIfInjured && vitals.CurrentHealth >= vitals.MaxHealth - 0.01f)
            {
                return;
            }
            vitals.Heal(healAmount);
        }

        isCollected = true;
        _respawnTimer = respawnAfterSeconds;
        ApplyVisualState();

        AudioManager.Play(SfxType.HealPickup);
        GameParticlesUtility.SpawnBurst(
            transform.position, orbColor,
            count: 16, minSpeed: 1.5f, maxSpeed: 4.5f, minSize: 0.09f, maxSize: 0.18f,
            lifetime: 0.55f, gravity: -0.4f, directionAngle: 90f, arcSpread: 360f, sortingOrder: 39);

        onPickedUp?.Invoke(vitals);
        CoopNet.BroadcastEvent(CoopNetEvent.Create(
            CoopNetEventKind.Custom,
            SaveGameManager.GetPersistentId(transform),
            Mathf.RoundToInt(healAmount),
            strVal: "HealthPickup"));
    }

    private void HandleCheckpointReset()
    {
        if (respawnOnCheckpointReset && isCollected)
        {
            RestorePickup();
        }
    }

    public void RestorePickup()
    {
        isCollected = false;
        _respawnTimer = 0f;
        transform.position = _basePosition;
        ApplyVisualState();
    }

    private void ApplyVisualState()
    {
        if (_collider != null) _collider.enabled = !isCollected;
        if (visualRenderer != null) visualRenderer.enabled = !isCollected;
        if (_coreVisual != null) _coreVisual.gameObject.SetActive(!isCollected);
        if (_light2D != null) _light2D.enabled = !isCollected;
    }

    private void EnsureVisualsAndLight()
    {
        if (visualRenderer != null)
        {
            if (visualRenderer.sprite == null)
            {
                visualRenderer.sprite = ProceduralSpriteUtility.GetCircleSprite();
            }
            visualRenderer.color = orbColor;
            visualRenderer.sharedMaterial = GameParticlesUtility.GetSharedParticleMaterial();
            visualRenderer.sortingOrder = 12;
        }

        Transform core = transform.Find("HealCore");
        if (core == null)
        {
            GameObject coreObj = new GameObject("HealCore");
            coreObj.transform.SetParent(transform, false);
            coreObj.transform.localScale = Vector3.one * 0.52f;
            SpriteRenderer coreSr = coreObj.AddComponent<SpriteRenderer>();
            coreSr.sprite = ProceduralSpriteUtility.GetCircleSprite();
            Color hdrCore = Color.Lerp(coreColor, Color.white, 0.35f) * 1.35f;
            hdrCore.a = 1f;
            coreSr.color = hdrCore;
            coreSr.sharedMaterial = GameParticlesUtility.GetSharedParticleMaterial();
            coreSr.sortingOrder = 13;
            _coreVisual = coreObj.transform;
        }
        else
        {
            _coreVisual = core;
        }

        _light2D = GetComponentInChildren<Light2D>();
        if (_light2D == null)
        {
            GameObject lObj = new GameObject("HealLight2D");
            lObj.transform.SetParent(transform, false);
            _light2D = lObj.AddComponent<Light2D>();
            _light2D.lightType = Light2D.LightType.Point;
        }

        _light2D.color = orbColor;
        _light2D.intensity = 1.05f;
        _light2D.pointLightInnerRadius = 0.35f;
        _light2D.pointLightOuterRadius = 3.2f;
        _light2D.falloffIntensity = 0.60f;
        _light2D.shadowsEnabled = false;
    }
}
