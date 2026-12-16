using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Diegetyczny postument sklepu w stylu gry Noita (bez okna sklepu — zakup następuje bezpośrednio w świecie gry!).
/// Postument wyświetla lewitujący relikt, subtelną poświatę 2D oraz cenę w WispCoinach tuż przy obiekcie.
/// Podejście wyświetla pełną nazwę i koszt w InteractionPromptUI, a wciśnięcie Interakcji (E / Enter / Y)
/// natychmiast pobiera wspólne monety, nakłada ulepszenie na OBU graczy (Kuro i Shiro) i zapisuje zakup w JSON!
///
/// JAK DZIAŁA:
/// - Wybierz 'Upgrade Type' i 'Price Coins' w Inspektorze (plus opcjonalne unikalne 'Shop Item Id' dla systemu zapisu).
/// - Po zakupie postument zmienia wygląd na pusty/wykupiony, znika lewitujący przedmiot i światło,
///   a statystyki obu kotów zostają natychmiast ulepszone (również automatycznie odtwarzane przy wczytaniu slotu!).
/// - Przy braku wystarczającej liczby monet postument delikatnie się trzęsie, sypie czerwonymi iskrami i gra SfxType.ShopDenied.
///
/// JAK EDYTOWAĆ:
/// - Przeciągnij prefab ShopPedestal.prefab do wnęki sklepu w Hubie (lub nowego biomu), wybierz 'Upgrade Type'
///   i ustaw unikalne 'Shop Item Id' (np. "hub_shop_maxhp").
/// - Możesz wpisać własną nazwę i krótki opis w 'Display Title' i 'Display Description' albo zostawić puste,
///   aby skrypt automatycznie wygenerował polskie opisy i kolory dla wybranego typu ulepszenia.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class ShopPedestal : MonoBehaviour, IInteractable
{
    public enum ShopUpgradeType
    {
        MaxHealthBoost,
        StaminaAndBowSpeed,
        ArrowDamageBoost,
        ExtraActiveArrow,
        UnlockFireArrow,
        UnlockHeavyArrow,
        UnlockGrappleArrow,
        UnlockArmorPiercingArrow
    }

    [Header("Oferta sklepu (Styl Noita)")]
    [Tooltip("Unikalny identyfikator tego przedmiotu używany przez SaveGameManager (zostaw puste, by użyć nazwy obiektu).")]
    [SerializeField] private string shopItemId = "";

    [SerializeField] private ShopUpgradeType upgradeType = ShopUpgradeType.MaxHealthBoost;

    [Min(1)]
    [SerializeField] private int priceCoins = 5;

    [Tooltip("Opcjonalna własna nazwa (puste = automatyczna nazwa polska dla wybranego ulepszenia).")]
    [SerializeField] private string displayTitle = "";

    [Tooltip("Opcjonalny krótki opis pokazywany na banerze po zakupie (puste = automatyczny).")]
    [SerializeField] private string displayDescription = "";

    [Header("Wygląd postumentu i reliktu")]
    [SerializeField] private SpriteRenderer pedestalRenderer;
    [SerializeField] private Color pedestalColor = new Color(0.42f, 0.39f, 0.48f, 1f);
    [SerializeField] private Color soldPedestalColor = new Color(0.24f, 0.24f, 0.28f, 0.85f);
    [SerializeField] private float relicHoverHeight = 0.72f;
    [SerializeField] private float bobAmplitude = 0.08f;
    [SerializeField] private float bobSpeed = 3.2f;

    [Header("Zdarzenia (Events)")]
    public UnityEvent<PlayerController> onPurchased;

    [Header("Stan w trakcie gry (tylko do odczytu)")]
    [SerializeField] private bool isPurchased;

    private Transform _relicRoot;
    private SpriteRenderer _relicRenderer;
    private SpriteRenderer _haloRenderer;
    private Light2D _pedestalLight;
    private GameObject _priceTagObj;
    private TextMesh _priceTextMesh;
    private Vector3 _basePosition;
    private float _deniedShakeTimer;
    private int _lastObservedCoins = -1;

    public string ShopItemId => string.IsNullOrEmpty(shopItemId) ? gameObject.name : shopItemId;
    public ShopUpgradeType UpgradeType => upgradeType;
    public int PriceCoins => priceCoins;
    public bool IsPurchased => isPurchased;

    public string InteractionPrompt
    {
        get
        {
            if (isPurchased) return string.Empty;
            string title = ResolveTitle();
            bool canAfford = CoinPickup.TotalCoinsCollected >= priceCoins;
            return canAfford
                ? L.Format("shop.prompt_buy", title, priceCoins)
                : L.Format("shop.prompt_poor", title, CoinPickup.TotalCoinsCollected, priceCoins);
        }
    }

    private void Reset()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
        pedestalRenderer = GetComponent<SpriteRenderer>();
    }

    private void Awake()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
        if (pedestalRenderer == null) pedestalRenderer = GetComponent<SpriteRenderer>();

        _basePosition = transform.position;
        EnsureVisuals();
        RefreshVisualState();
    }

    private void OnEnable()
    {
        CoinPickup.OnCoinsChanged += HandleCoinsChanged;
        LocalizationManager.OnLanguageChanged += HandleLanguageChanged;
    }

    private void OnDisable()
    {
        CoinPickup.OnCoinsChanged -= HandleCoinsChanged;
        LocalizationManager.OnLanguageChanged -= HandleLanguageChanged;
    }

    private void HandleLanguageChanged(GameLanguage _)
    {
        RefreshPriceTag();
    }

    private void OnDestroy()
    {
        if (_priceTagObj != null)
        {
            Destroy(_priceTagObj);
            _priceTagObj = null;
        }
    }

    private void Update()
    {
        if (_deniedShakeTimer > 0f)
        {
            _deniedShakeTimer -= Time.deltaTime;
            float shake = Mathf.Sin(_deniedShakeTimer * 52f) * 0.08f * Mathf.Clamp01(_deniedShakeTimer / 0.28f);
            transform.position = _basePosition + new Vector3(shake, 0f, 0f);
            if (_deniedShakeTimer <= 0f)
            {
                transform.position = _basePosition;
            }
        }

        if (!isPurchased && _relicRoot != null)
        {
            float bob = Mathf.Sin(Time.time * bobSpeed + _basePosition.x * 1.7f) * bobAmplitude;
            _relicRoot.localPosition = new Vector3(0f, relicHoverHeight + bob, 0f);

            if (_haloRenderer != null)
            {
                float pulse = 0.86f + 0.16f * Mathf.Sin(Time.time * 4.2f + _basePosition.x);
                _haloRenderer.transform.localScale = Vector3.one * (0.92f * pulse);
            }
        }

        if (_priceTagObj != null)
        {
            _priceTagObj.transform.position = _basePosition + new Vector3(0f, -0.58f, 0f);
        }

        if (_lastObservedCoins != CoinPickup.TotalCoinsCollected)
        {
            _lastObservedCoins = CoinPickup.TotalCoinsCollected;
            RefreshPriceTag();
        }
    }

    public bool CanInteract(PlayerController player)
    {
        return !isPurchased && player != null && !player.IsDowned;
    }

    public void Interact(PlayerController player)
    {
        if (!CoopNet.IsAuthoritative) return;
        if (!CanInteract(player)) return;

        if (!CoinPickup.TrySpendCoins(priceCoins))
        {
            _deniedShakeTimer = 0.28f;
            AudioManager.Play(SfxType.ShopDenied);
            GameParticlesUtility.SpawnDamageSparks(_basePosition + Vector3.up * 0.55f, new Color(1f, 0.30f, 0.28f, 1f), 7);
            return;
        }

        isPurchased = true;
        ApplyUpgradeToAllPlayers(upgradeType);
        RefreshVisualState();

        Color accent = ResolveAccentColor();
        AudioManager.Play(SfxType.ShopBuy);
        GameParticlesUtility.SpawnBurst(
            _basePosition + Vector3.up * relicHoverHeight, accent,
            count: 26, minSpeed: 2.2f, maxSpeed: 6.4f, minSize: 0.10f, maxSize: 0.22f,
            lifetime: 0.65f, gravity: 1.0f, directionAngle: 90f, arcSpread: 360f, sortingOrder: 40);

        GameBannerUI.ShowBanner(L.Format("shop.banner_bought", ResolveTitle()), ResolveDescription(), accent, 2.8f);
        onPurchased?.Invoke(player);
        CoopNet.BroadcastEvent(CoopNetEvent.Create(CoopNetEventKind.ShopItemPurchased, ShopItemId, (int)upgradeType));
        SaveGameManager.NotifyShopItemPurchased(ShopItemId);
    }

    /// <summary>
    /// Oznacza postument jako wykupiony podczas wczytywania zapisu JSON i nakłada efekt ulepszenia na graczy.
    /// </summary>
    public void MarkPurchasedFromSave(bool applyEffectToPlayers = true)
    {
        if (isPurchased) return;
        isPurchased = true;
        if (applyEffectToPlayers)
        {
            ApplyUpgradeToAllPlayers(upgradeType);
        }
        RefreshVisualState();
    }

    /// <summary>
    /// Aplikuje efekt ulepszenia ze sklepu do OBU kotów na scenie (Kuro i Shiro).
    /// </summary>
    public static void ApplyUpgradeToAllPlayers(ShopUpgradeType type)
    {
        PlayerController[] players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        for (int i = 0; i < players.Length; i++)
        {
            PlayerController pc = players[i];
            if (pc == null) continue;
            PlayerVitals vitals = pc.GetComponent<PlayerVitals>();
            PlayerArrowShooter shooter = pc.GetComponent<PlayerArrowShooter>();

            switch (type)
            {
                case ShopUpgradeType.MaxHealthBoost:
                    if (vitals != null)
                    {
                        vitals.MaxHealth += 25f;
                        vitals.Heal(25f);
                    }
                    break;

                case ShopUpgradeType.StaminaAndBowSpeed:
                    if (vitals != null)
                    {
                        vitals.StaminaRegenRate *= 1.40f;
                        vitals.StaminaRegenDelay *= 0.75f;
                    }
                    if (shooter != null)
                    {
                        shooter.MaxChargeTime = Mathf.Max(0.45f, shooter.MaxChargeTime * 0.80f);
                    }
                    break;

                case ShopUpgradeType.ArrowDamageBoost:
                    if (shooter != null)
                    {
                        shooter.BaseArrowDamage *= 1.25f;
                    }
                    break;

                case ShopUpgradeType.ExtraActiveArrow:
                    if (shooter != null && shooter.MaxActiveArrows > 0)
                    {
                        shooter.MaxActiveArrows += 1;
                    }
                    break;

                case ShopUpgradeType.UnlockFireArrow:
                    if (shooter != null)
                    {
                        shooter.SetArrowTypeUnlocked(ArrowType.Fire, true);
                        shooter.SetArrowType(ArrowType.Fire);
                    }
                    break;

                case ShopUpgradeType.UnlockHeavyArrow:
                    if (shooter != null)
                    {
                        shooter.SetArrowTypeUnlocked(ArrowType.Heavy, true);
                        shooter.SetArrowType(ArrowType.Heavy);
                    }
                    break;

                case ShopUpgradeType.UnlockGrappleArrow:
                    if (shooter != null)
                    {
                        shooter.SetArrowTypeUnlocked(ArrowType.Grapple, true);
                        shooter.SetArrowType(ArrowType.Grapple);
                    }
                    break;

                case ShopUpgradeType.UnlockArmorPiercingArrow:
                    if (shooter != null)
                    {
                        shooter.SetArrowTypeUnlocked(ArrowType.ArmorPiercing, true);
                        shooter.SetArrowType(ArrowType.ArmorPiercing);
                    }
                    break;
            }
        }
    }

    private void HandleCoinsChanged(int _)
    {
        RefreshPriceTag();
    }

    private void EnsureVisuals()
    {
        Color accent = ResolveAccentColor();

        if (pedestalRenderer != null)
        {
            if (pedestalRenderer.sprite == null)
            {
                pedestalRenderer.sprite = ProceduralSpriteUtility.GetSquareSprite();
            }
            pedestalRenderer.sortingOrder = 2;
        }

        // Lewitujący relikt ponad postumentem (w Unlit HDR, by pięknie mienił się nawet w półmroku!)
        Transform existingRelic = transform.Find("FloatingRelic");
        if (existingRelic != null)
        {
            _relicRoot = existingRelic;
            _relicRenderer = _relicRoot.GetComponent<SpriteRenderer>();
        }
        else
        {
            GameObject rObj = new GameObject("FloatingRelic");
            rObj.transform.SetParent(transform, false);
            rObj.transform.localPosition = new Vector3(0f, relicHoverHeight, 0f);
            rObj.transform.localScale = new Vector3(0.46f, 0.46f, 1f);
            _relicRoot = rObj.transform;

            _relicRenderer = rObj.AddComponent<SpriteRenderer>();
            _relicRenderer.sprite = ResolveRelicSprite();
            _relicRenderer.sharedMaterial = GameParticlesUtility.GetSharedParticleMaterial();
            _relicRenderer.sortingOrder = 14;

            GameObject haloObj = new GameObject("RelicHalo");
            haloObj.transform.SetParent(_relicRoot, false);
            haloObj.transform.localScale = Vector3.one * 1.45f;
            _haloRenderer = haloObj.AddComponent<SpriteRenderer>();
            _haloRenderer.sprite = ProceduralSpriteUtility.GetCircleSprite();
            _haloRenderer.sharedMaterial = GameParticlesUtility.GetSharedParticleMaterial();
            _haloRenderer.sortingOrder = 13;
        }

        if (_relicRenderer != null)
        {
            Color hdr = Color.Lerp(accent, Color.white, 0.25f) * 1.35f;
            hdr.a = 1f;
            _relicRenderer.color = hdr;
        }
        if (_haloRenderer != null)
        {
            _haloRenderer.color = new Color(accent.r, accent.g, accent.b, 0.45f);
        }

        // Subtelne światło 2D na postumencie
        _pedestalLight = GetComponentInChildren<Light2D>();
        if (_pedestalLight == null)
        {
            GameObject lObj = new GameObject("ShopPedestalLight2D");
            lObj.transform.SetParent(transform, false);
            lObj.transform.localPosition = new Vector3(0f, relicHoverHeight, 0f);
            _pedestalLight = lObj.AddComponent<Light2D>();
            _pedestalLight.lightType = Light2D.LightType.Point;
        }
        _pedestalLight.color = accent;
        _pedestalLight.intensity = 1.05f;
        _pedestalLight.pointLightInnerRadius = 0.45f;
        _pedestalLight.pointLightOuterRadius = 3.2f;
        _pedestalLight.falloffIntensity = 0.62f;
        _pedestalLight.shadowsEnabled = false;

        // Diegetyczna tabliczka z ceną w przestrzeni świata (niezależna od skali postumentu!)
        if (_priceTagObj == null && Application.isPlaying)
        {
            _priceTagObj = new GameObject($"{gameObject.name}_PriceTag");
            _priceTagObj.transform.position = _basePosition + new Vector3(0f, -0.58f, 0f);
            _priceTagObj.transform.localScale = Vector3.one * 0.032f;

            _priceTextMesh = _priceTagObj.AddComponent<TextMesh>();
            _priceTextMesh.anchor = TextAnchor.MiddleCenter;
            _priceTextMesh.alignment = TextAlignment.Center;
            _priceTextMesh.fontSize = 48;
            _priceTextMesh.characterSize = 0.16f;
            MeshRenderer mr = _priceTagObj.GetComponent<MeshRenderer>();
            if (mr != null) mr.sortingOrder = 54;
            GameFontUtility.ApplyToTextMesh(_priceTextMesh, useBold: true);
        }
    }

    private void RefreshVisualState()
    {
        if (pedestalRenderer != null)
        {
            pedestalRenderer.color = isPurchased ? soldPedestalColor : pedestalColor;
        }

        if (_relicRoot != null)
        {
            _relicRoot.gameObject.SetActive(!isPurchased);
        }

        if (_pedestalLight != null)
        {
            _pedestalLight.enabled = !isPurchased;
        }

        RefreshPriceTag();
    }

    private void RefreshPriceTag()
    {
        if (_priceTextMesh == null) return;

        if (isPurchased)
        {
            _priceTextMesh.text = L.Get("shop.sold");
            _priceTextMesh.color = new Color(0.55f, 0.58f, 0.65f, 0.85f);
            return;
        }

        bool canAfford = CoinPickup.TotalCoinsCollected >= priceCoins;
        _priceTextMesh.text = $"{ResolveShortTag()}\n{priceCoins} Wisp";
        _priceTextMesh.color = canAfford
            ? new Color(1.0f, 0.90f, 0.35f, 1f)
            : new Color(1.0f, 0.42f, 0.42f, 0.92f);
    }

    private Sprite ResolveRelicSprite()
    {
        switch (upgradeType)
        {
            case ShopUpgradeType.ArrowDamageBoost:
            case ShopUpgradeType.ExtraActiveArrow:
            case ShopUpgradeType.UnlockFireArrow:
            case ShopUpgradeType.UnlockHeavyArrow:
            case ShopUpgradeType.UnlockGrappleArrow:
            case ShopUpgradeType.UnlockArmorPiercingArrow:
                return ProceduralSpriteUtility.GetArrowSprite();
            default:
                return ProceduralSpriteUtility.GetCircleSprite();
        }
    }

    private Color ResolveAccentColor()
    {
        switch (upgradeType)
        {
            case ShopUpgradeType.MaxHealthBoost: return new Color(1.0f, 0.34f, 0.46f, 1f);
            case ShopUpgradeType.StaminaAndBowSpeed: return new Color(0.28f, 0.94f, 0.82f, 1f);
            case ShopUpgradeType.ArrowDamageBoost: return new Color(1.0f, 0.78f, 0.24f, 1f);
            case ShopUpgradeType.ExtraActiveArrow: return new Color(0.76f, 0.48f, 1.0f, 1f);
            case ShopUpgradeType.UnlockFireArrow: return new Color(1.0f, 0.48f, 0.14f, 1f);
            default: return new Color(0.85f, 0.92f, 1.0f, 1f);
        }
    }

    private string ResolveShortTag()
    {
        switch (upgradeType)
        {
            case ShopUpgradeType.MaxHealthBoost: return L.Get("shop.tag_hp");
            case ShopUpgradeType.StaminaAndBowSpeed: return L.Get("shop.tag_stamina");
            case ShopUpgradeType.ArrowDamageBoost: return L.Get("shop.tag_dmg");
            case ShopUpgradeType.ExtraActiveArrow: return L.Get("shop.tag_arrow");
            case ShopUpgradeType.UnlockFireArrow: return L.Get("ability.FireArrow");
            case ShopUpgradeType.UnlockHeavyArrow: return L.Get("ability.HeavyArrow");
            case ShopUpgradeType.UnlockGrappleArrow: return L.Get("ability.GrappleArrow");
            case ShopUpgradeType.UnlockArmorPiercingArrow: return L.Get("ability.ArmorPiercingArrow");
            default: return "UPGRADE";
        }
    }

    private string ResolveTitle()
    {
        if (!string.IsNullOrEmpty(displayTitle)) return displayTitle;
        switch (upgradeType)
        {
            case ShopUpgradeType.MaxHealthBoost: return L.Get("shop.title_hp");
            case ShopUpgradeType.StaminaAndBowSpeed: return L.Get("shop.title_stamina");
            case ShopUpgradeType.ArrowDamageBoost: return L.Get("shop.title_dmg");
            case ShopUpgradeType.ExtraActiveArrow: return L.Get("shop.title_arrow");
            case ShopUpgradeType.UnlockFireArrow: return L.Get("ability.FireArrow");
            case ShopUpgradeType.UnlockHeavyArrow: return L.Get("ability.HeavyArrow");
            case ShopUpgradeType.UnlockGrappleArrow: return L.Get("ability.GrappleArrow");
            case ShopUpgradeType.UnlockArmorPiercingArrow: return L.Get("ability.ArmorPiercingArrow");
            default: return upgradeType.ToString();
        }
    }

    private string ResolveDescription()
    {
        if (!string.IsNullOrEmpty(displayDescription)) return displayDescription;
        switch (upgradeType)
        {
            case ShopUpgradeType.MaxHealthBoost: return L.Get("shop.desc_hp");
            case ShopUpgradeType.StaminaAndBowSpeed: return L.Get("shop.desc_stamina");
            case ShopUpgradeType.ArrowDamageBoost: return L.Get("shop.desc_dmg");
            case ShopUpgradeType.ExtraActiveArrow: return L.Get("shop.desc_arrow");
            default: return L.Get("banner.ability_unlocked_sub");
        }
    }
}
