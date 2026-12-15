using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Narzędzie wspomagające dla solo developera (SoloDevTester): pozwala jednej osobie wygodnie testować
/// wszystkie obecne i przyszłe zagadki co-op, płyty naciskowe, lustra, revive oraz walkę z bossem
/// za pomocą jednego zestawu klawiszy (WASD + Space + Shift + E lub Pad #1)!
///
/// JAK DZIAŁA:
/// - Domyślnie jest WYŁĄCZONE (nie ingeruje w normalną grę we 2 osoby). Włączasz/wyłączasz je klawiszem F1
///   (lub z Menu Pauzy -> "Solo Dev Mode").
/// - Gdy tryb Solo Dev jest aktywny:
///   * TAB — błyskawicznie przełącza sterowanie między P1 (Kuro) a P2 (Shiro) na tych samych klawiszach WASD/Pad #1!
///   * F2  — włącza/wyłącza automatyczne podążanie drugiego kota (AI Follow): gdy włączone, partner biegnie za Tobą
///           i teleportuje się obok po większym oddaleniu; gdy wyłączone, stoi w miejscu (idealne na PressurePlate!).
///   * F3  — natychmiast teleportuje nieaktywnego partnera tuż obok Ciebie (np. żeby wejść razem na Arenę Bossa!).
///   * F4  — tryb Synchronizacji (sterujesz OBOMA kotami jednocześnie tymi samymi klawiszami).
///   * F5  — natychmiast przenosi obu graczy przed wejście na Arenę Bossa (BossArena_Checkpoint).
///   * F6  — God Mode (nieśmiertelność obu graczy do wygodnego testowania wzorców bossa).
///   * F7  — Test Revive (kładzie nieaktywnego partnera w stan Powalony obok Ciebie, by przetestować podnoszenie).
///   * F8  — Odblokowuje wszystkie umiejętności i typy strzał dla obu kotów.
/// - Wyłączenie trybu Solo Dev (F1) natychmiast przywraca oryginalne przypisanie klawiszy/padów z CoopSessionConfig!
///
/// JAK EDYTOWAĆ:
/// - Zaznacz 'Start In Solo Dev Mode' na GameUI, jeśli podczas tworzenia poziomów chcesz startować od razu w trybie solo.
/// - W finalnym buildzie dla graczy odznacz 'Allow In Release Builds', aby skróty F1-F8 działały tylko w Edytorze / Development Build.
/// </summary>
public class SoloDevTester : MonoBehaviour
{
    public static SoloDevTester Instance { get; private set; }

    [Header("Konfiguracja Solo Dev Mode")]
    [Tooltip("Jeśli false, narzędzie wyłączy się automatycznie w produkcyjnym buildzie (poza Unity Editor i Development Build).")]
    [SerializeField] private bool allowInReleaseBuilds = false;

    [Tooltip("Jeśli true, gra startuje od razu w trybie Solo Dev (wygodne podczas szybkich testów poziomów).")]
    [SerializeField] private bool startInSoloDevMode = false;

    [Tooltip("Prędkość podążania nieaktywnego partnera w trybie Partner Auto-Follow (F2).")]
    [Min(1f)]
    [SerializeField] private float partnerFollowSpeed = 6.5f;

    [Tooltip("Dystans, powyżej którego partner w trybie Auto-Follow płynnie teleportuje się obok aktywnego gracza.")]
    [Min(3f)]
    [SerializeField] private float partnerWarpDistance = 7.5f;

    [Header("Stan (tylko do odczytu)")]
    [SerializeField] private bool soloModeActive;
    [SerializeField] private int activePlayerNumber = 1;
    [SerializeField] private bool partnerAutoFollow = false;
    [SerializeField] private bool syncBothPlayers = false;
    [SerializeField] private bool godModeActive = false;

    private PlayerController _p1;
    private PlayerController _p2;
    private PlayerArrowShooter _s1;
    private PlayerArrowShooter _s2;
    private PlayerVitals _v1;
    private PlayerVitals _v2;

    // Zapamiętane oryginalne bindy graczy (do czystego przywrócenia po wyłączeniu Solo Dev Mode).
    private PlayerController.ControlScheme _origP2Scheme = PlayerController.ControlScheme.Arrows;
    private Key _origP2Dash = Key.RightCtrl;
    private Key _origP2Interact = Key.Enter;
    private Key _origP2Shoot = Key.RightShift;

    private GameObject _hudRoot;
    private Text _hudStatusText;
    private Text _hudHintText;
    private SpriteRenderer _activeMarkerRenderer;

    public bool IsSoloModeActive => soloModeActive;
    public bool AllowInReleaseBuilds => allowInReleaseBuilds;

    private void Awake()
    {
#if !UNITY_EDITOR && !DEVELOPMENT_BUILD
        if (!allowInReleaseBuilds)
        {
            enabled = false;
            return;
        }
#endif
        Instance = this;
        ResolvePlayers();
        CacheOriginalBindings();
        BuildDevHud();
        CreateActivePlayerMarker();
    }

    private void Start()
    {
        if (startInSoloDevMode)
        {
            SetSoloMode(true);
        }
        else
        {
            SetSoloMode(false);
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (_activeMarkerRenderer != null) Destroy(_activeMarkerRenderer.gameObject);
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        // Klawisz F1 zawsze przełącza Solo Dev Mode (chyba że otwarte jest Menu Główne).
        if (!MainMenuController.IsMenuOpen && kb.f1Key.wasPressedThisFrame)
        {
            SetSoloMode(!soloModeActive);
            return;
        }

        if (!soloModeActive || Time.timeScale <= 0f) return;

        if (_p1 == null || _p2 == null) ResolvePlayers();

        if (kb.tabKey.wasPressedThisFrame)
        {
            SwitchActivePlayer();
        }
        else if (kb.f2Key.wasPressedThisFrame)
        {
            partnerAutoFollow = !partnerAutoFollow;
            if (partnerAutoFollow) syncBothPlayers = false;
            ApplySoloInputRouting();
            RefreshDevHud();
        }
        else if (kb.f3Key.wasPressedThisFrame)
        {
            TeleportPartnerToActive();
        }
        else if (kb.f4Key.wasPressedThisFrame)
        {
            syncBothPlayers = !syncBothPlayers;
            if (syncBothPlayers) partnerAutoFollow = false;
            ApplySoloInputRouting();
            RefreshDevHud();
        }
        else if (kb.f5Key.wasPressedThisFrame)
        {
            TeleportBothToBossArena();
        }
        else if (kb.f6Key.wasPressedThisFrame)
        {
            ToggleGodMode();
        }
        else if (kb.f7Key.wasPressedThisFrame)
        {
            TriggerTestReviveScenario();
        }
        else if (kb.f8Key.wasPressedThisFrame)
        {
            UnlockAllAbilitiesForBoth();
        }

        UpdateActivePlayerMarker();
    }

    private void FixedUpdate()
    {
        if (!soloModeActive || !partnerAutoFollow || syncBothPlayers) return;
        UpdatePartnerFollow();
    }

    public void SetSoloMode(bool active)
    {
        soloModeActive = active;

        if (soloModeActive)
        {
            ResolvePlayers();
            ApplySoloInputRouting();
        }
        else
        {
            partnerAutoFollow = false;
            syncBothPlayers = false;
            RestoreNormalCoopBindings();
        }

        if (_hudRoot != null) _hudRoot.SetActive(soloModeActive);
        if (_activeMarkerRenderer != null) _activeMarkerRenderer.enabled = soloModeActive;
        RefreshDevHud();
    }

    public void SwitchActivePlayer()
    {
        syncBothPlayers = false;
        activePlayerNumber = activePlayerNumber == 1 ? 2 : 1;
        ApplySoloInputRouting();
        AudioManager.Play(SfxType.UiClick, 0.7f);
        RefreshDevHud();
    }

    public void TeleportPartnerToActive()
    {
        PlayerController active = GetActivePlayer();
        PlayerController partner = GetInactivePlayer();
        if (active == null || partner == null) return;

        Vector3 offset = new Vector3(-active.FacingDirection.x * 0.95f, 0.1f, 0f);
        Vector3 dest = active.transform.position + offset;

        partner.ResetMovementStateOnRespawn();
        partner.transform.position = dest;
        Rigidbody2D rb = partner.GetComponent<Rigidbody2D>();
        if (rb != null)
        {
            rb.position = dest;
            rb.linearVelocity = Vector2.zero;
        }

        GameParticlesUtility.SpawnJumpBurst(dest, new Color(0.55f, 0.9f, 1f, 0.9f), 8);
        AudioManager.Play(SfxType.Dash, 0.6f);
    }

    public void TeleportBothToBossArena()
    {
        GameObject cp = GameObject.Find("BossArena_Checkpoint");
        Vector3 target = cp != null ? cp.transform.position + new Vector3(0f, 0.5f, 0f) : new Vector3(-13.5f, -2.6f, 0f);

        if (_v1 != null) _v1.RespawnAt(target + new Vector3(-0.45f, 0f, 0f));
        if (_v2 != null) _v2.RespawnAt(target + new Vector3(0.45f, 0f, 0f));

        AudioManager.Play(SfxType.CheckpointActivate);
    }

    public void ToggleGodMode()
    {
        godModeActive = !godModeActive;
        if (_v1 != null) _v1.GodMode = godModeActive;
        if (_v2 != null) _v2.GodMode = godModeActive;
        AudioManager.Play(SfxType.UiClick);
        RefreshDevHud();
    }

    public void TriggerTestReviveScenario()
    {
        PlayerController active = GetActivePlayer();
        PlayerController partner = GetInactivePlayer();
        if (active == null || partner == null) return;

        TeleportPartnerToActive();
        PlayerVitals pv = partner.GetComponent<PlayerVitals>();
        if (pv != null && !pv.IsDowned)
        {
            bool prevGod = pv.GodMode;
            pv.GodMode = false;
            pv.TakeDamage(pv.MaxHealth, ignoreInvulnerability: false);
            pv.GodMode = prevGod;
        }
    }

    public void UnlockAllAbilitiesForBoth()
    {
        PlayerController[] pcs = { _p1, _p2 };
        PlayerArrowShooter[] shooters = { _s1, _s2 };

        for (int i = 0; i < pcs.Length; i++)
        {
            if (pcs[i] == null) continue;
            pcs[i].DashUnlocked = true;
            pcs[i].DoubleJumpEnabled = true;
            pcs[i].WallJumpUnlocked = true;
        }

        for (int i = 0; i < shooters.Length; i++)
        {
            if (shooters[i] == null) continue;
            shooters[i].SetArrowTypeUnlocked(ArrowType.Heavy, true);
            shooters[i].SetArrowTypeUnlocked(ArrowType.Grapple, true);
            shooters[i].SetArrowTypeUnlocked(ArrowType.ArmorPiercing, true);
            shooters[i].SetArrowTypeUnlocked(ArrowType.Fire, true);
        }

        AudioManager.Play(SfxType.AbilityUnlock);
    }

    private void UpdatePartnerFollow()
    {
        PlayerController active = GetActivePlayer();
        PlayerController partner = GetInactivePlayer();
        if (active == null || partner == null || partner.IsDowned) return;

        Rigidbody2D pRb = partner.GetComponent<Rigidbody2D>();
        if (pRb == null) return;

        Vector2 toActive = (Vector2)active.transform.position - pRb.position;
        float dist = toActive.magnitude;

        if (dist >= partnerWarpDistance)
        {
            TeleportPartnerToActive();
            return;
        }

        if (Mathf.Abs(toActive.x) > 1.35f)
        {
            float dir = Mathf.Sign(toActive.x);
            pRb.linearVelocity = new Vector2(dir * partnerFollowSpeed, pRb.linearVelocity.y);
            SpriteRenderer sr = partner.GetComponent<SpriteRenderer>();
            if (sr != null) sr.flipX = dir < 0f;

            // Jeśli aktywny gracz jest wyraźnie wyżej, a partner stoi na ziemi, wykonujemy pomocniczy podskok.
            if (toActive.y > 1.25f && partner.IsGrounded)
            {
                pRb.linearVelocity = new Vector2(pRb.linearVelocity.x, partner.JumpSpeed * 0.95f);
            }
        }
    }

    private void ApplySoloInputRouting()
    {
        if (_p1 == null || _p2 == null) return;

        if (_s1 != null) _s1.CancelAimIfActive();
        if (_s2 != null) _s2.CancelAimIfActive();

        // Obaj dostają wygodny zestaw klawiszy WASD/Space/Shift/E (ale aktywny tylko jeden lub obaj przy F4).
        _p1.Scheme = PlayerController.ControlScheme.WASD;
        _p1.DashKey = Key.LeftShift;
        _p1.InteractKey = Key.E;
        if (_s1 != null) _s1.ShootKey = Key.Space;

        _p2.Scheme = PlayerController.ControlScheme.WASD;
        _p2.DashKey = Key.LeftShift;
        _p2.InteractKey = Key.E;
        if (_s2 != null) _s2.ShootKey = Key.Space;

        if (syncBothPlayers)
        {
            _p1.ApplyInputProfile(true, PlayerController.GamepadAssignmentMode.FixedIndex, 0);
            _p2.ApplyInputProfile(true, PlayerController.GamepadAssignmentMode.FixedIndex, 0);
        }
        else if (activePlayerNumber == 1)
        {
            _p1.ApplyInputProfile(true, PlayerController.GamepadAssignmentMode.FixedIndex, 0);
            _p2.ApplyInputProfile(false, PlayerController.GamepadAssignmentMode.Disabled, 0);
        }
        else
        {
            _p1.ApplyInputProfile(false, PlayerController.GamepadAssignmentMode.Disabled, 0);
            _p2.ApplyInputProfile(true, PlayerController.GamepadAssignmentMode.FixedIndex, 0);
        }
    }

    private void RestoreNormalCoopBindings()
    {
        if (_p1 != null)
        {
            _p1.Scheme = PlayerController.ControlScheme.WASD;
            _p1.DashKey = Key.LeftShift;
            _p1.InteractKey = Key.E;
            if (_s1 != null) _s1.ShootKey = Key.Space;
        }

        if (_p2 != null)
        {
            _p2.Scheme = _origP2Scheme;
            _p2.DashKey = _origP2Dash;
            _p2.InteractKey = _origP2Interact;
            if (_s2 != null) _s2.ShootKey = _origP2Shoot;
        }

        CoopSessionConfig.ApplyToScenePlayers();
    }

    private void ResolvePlayers()
    {
        PlayerController[] all = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].PlayerNumber == 1 || all[i].gameObject.name == "Player1")
            {
                _p1 = all[i];
                _s1 = _p1.GetComponent<PlayerArrowShooter>();
                _v1 = _p1.GetComponent<PlayerVitals>();
            }
            else if (all[i].PlayerNumber == 2 || all[i].gameObject.name == "Player2")
            {
                _p2 = all[i];
                _s2 = _p2.GetComponent<PlayerArrowShooter>();
                _v2 = _p2.GetComponent<PlayerVitals>();
            }
        }
    }

    private void CacheOriginalBindings()
    {
        if (_p2 != null)
        {
            _origP2Scheme = _p2.Scheme;
            _origP2Dash = _p2.DashKey;
            _origP2Interact = _p2.InteractKey;
        }
        if (_s2 != null) _origP2Shoot = _s2.ShootKey;
    }

    private PlayerController GetActivePlayer() => activePlayerNumber == 1 ? _p1 : _p2;
    private PlayerController GetInactivePlayer() => activePlayerNumber == 1 ? _p2 : _p1;

    private void CreateActivePlayerMarker()
    {
        GameObject obj = new GameObject("SoloDev_ActiveMarker");
        _activeMarkerRenderer = obj.AddComponent<SpriteRenderer>();
        _activeMarkerRenderer.sprite = ProceduralSpriteUtility.GetCircleSprite();
        _activeMarkerRenderer.color = new Color(0.25f, 1f, 0.55f, 0.9f);
        _activeMarkerRenderer.sortingOrder = 22;
        obj.transform.localScale = new Vector3(0.22f, 0.22f, 1f);
        _activeMarkerRenderer.enabled = false;
    }

    private void UpdateActivePlayerMarker()
    {
        if (_activeMarkerRenderer == null) return;
        PlayerController active = GetActivePlayer();
        if (active == null || syncBothPlayers)
        {
            _activeMarkerRenderer.enabled = false;
            return;
        }

        _activeMarkerRenderer.enabled = true;
        float bob = Mathf.Sin(Time.unscaledTime * 7f) * 0.08f;
        _activeMarkerRenderer.transform.position = active.transform.position + new Vector3(0f, 0.92f + bob, 0f);
        _activeMarkerRenderer.color = activePlayerNumber == 1
            ? new Color(0.30f, 0.65f, 1f, 0.95f)
            : new Color(1f, 0.88f, 0.35f, 0.95f);
    }

    private void BuildDevHud()
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        GameObject canvasObj = new GameObject("SoloDevHUD_Canvas");
        canvasObj.transform.SetParent(transform, false);
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        _hudRoot = new GameObject("SoloDevBar");
        _hudRoot.transform.SetParent(canvasObj.transform, false);
        RectTransform rt = _hudRoot.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -76f);
        rt.sizeDelta = new Vector2(1060f, 54f);

        Image bg = _hudRoot.AddComponent<Image>();
        bg.color = new Color(0.06f, 0.14f, 0.12f, 0.88f);

        GameObject statusObj = new GameObject("Status");
        statusObj.transform.SetParent(_hudRoot.transform, false);
        RectTransform sRt = statusObj.AddComponent<RectTransform>();
        sRt.anchorMin = new Vector2(0f, 0.5f);
        sRt.anchorMax = new Vector2(1f, 1f);
        sRt.offsetMin = Vector2.zero;
        sRt.offsetMax = Vector2.zero;
        _hudStatusText = statusObj.AddComponent<Text>();
        _hudStatusText.font = font;
        _hudStatusText.fontSize = 16;
        _hudStatusText.alignment = TextAnchor.MiddleCenter;
        _hudStatusText.color = new Color(0.45f, 1f, 0.65f, 1f);

        GameObject hintObj = new GameObject("Hint");
        hintObj.transform.SetParent(_hudRoot.transform, false);
        RectTransform hRt = hintObj.AddComponent<RectTransform>();
        hRt.anchorMin = new Vector2(0f, 0f);
        hRt.anchorMax = new Vector2(1f, 0.5f);
        hRt.offsetMin = Vector2.zero;
        hRt.offsetMax = Vector2.zero;
        _hudHintText = hintObj.AddComponent<Text>();
        _hudHintText.font = font;
        _hudHintText.fontSize = 13;
        _hudHintText.alignment = TextAnchor.MiddleCenter;
        _hudHintText.color = new Color(0.85f, 0.92f, 0.90f, 0.95f);
        _hudHintText.text = "TAB: Switch Cat | F2: Auto-Follow | F3: Warp Partner | F4: Sync Both | F5: Boss Arena | F6: God Mode | F7: Test Revive | F8: Unlock All | F1: Exit Solo Dev";

        _hudRoot.SetActive(false);
    }

    private void RefreshDevHud()
    {
        if (_hudStatusText == null) return;
        string who = syncBothPlayers ? "BOTH CATS (SYNC)" : (activePlayerNumber == 1 ? "P1 KURO" : "P2 SHIRO");
        string followStr = partnerAutoFollow ? "ON" : "OFF";
        string godStr = godModeActive ? "ON" : "OFF";
        _hudStatusText.text = $"[SOLO DEV MODE]  Controlling: {who}   |   Partner Follow: {followStr}   |   God Mode: {godStr}";
    }
}
