using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.Rendering.Universal;
using UnityEditor;
using UnityEditor.SceneManagement;

/// <summary>
/// Automatyczny konfigurator pełnej oprawy świetlnej i atmosferycznej 2D (URP 2D):
/// - Lokalna Maska Ciemności z miękkimi krawędziami i wycinaniem świateł (SoftDarknessMask2D),
/// - Promienie słońca (SunbeamGodRays2D) + pyłki/świetliki/zarodniki/żar (AmbientAtmosphere2D),
/// - Płynąca mgła przy ziemi (ScrollingMist2D),
/// - Wielowarstwowa paralaksa tła (ParallaxBackground2D),
/// - Delikatny URP Bloom i kinowa Winieta (AtmospherePostProcessController),
/// - Realne cienie 2D (ShadowCaster2D), pochodnie (Torch2D) i aury kotów (PlayerLightAura).
///
/// JAK DZIAŁA:
/// - Po skompilowaniu skryptów w Unity uruchamia się jednorazowo automatycznie (gdy nie ma jeszcze prefaba DarknessMaskZone2D).
/// - Można go też uruchomić ponownie w dowolnej chwili z górnego paska Unity:
///   CatPlatformer -> Apply Dynamic Lighting & Atmosphere Setup.
/// </summary>
[InitializeOnLoad]
public static class DynamicLightingAutoSetup
{
    private const string SetupVersionPrefKey = "CatPlatformer_LightingShadowsAndAnim_v7";
    private const string FontThemeAssetPath = "Assets/Resources/GameFontTheme.asset";
    private const string LightingZonePrefabPath = "Assets/Prefabs/Core/LightingZone2D.prefab";
    private const string PostProcessPrefabPath = "Assets/Prefabs/Core/AtmospherePostProcess.prefab";
    private const string TorchPrefabPath = "Assets/Prefabs/Mechanisms/Torch2D.prefab";
    private const string ShopPedestalPrefabPath = "Assets/Prefabs/Progression/ShopPedestal.prefab";
    private const string HealthPickupPrefabPath = "Assets/Prefabs/Progression/HealthPickup.prefab";
    private const string DarknessMaskPrefabPath = "Assets/Prefabs/Atmosphere/DarknessMaskZone2D.prefab";
    private const string WorldBoundsMaskPrefabPath = "Assets/Prefabs/Atmosphere/WorldBoundsDarknessMask2D.prefab";
    private const string DynamicVisibilityPrefabPath = "Assets/Prefabs/Atmosphere/DynamicVisibility2D.prefab";
    private const string SunbeamPrefabPath = "Assets/Prefabs/Atmosphere/SunbeamGodRays2D.prefab";
    private const string GroundMistPrefabPath = "Assets/Prefabs/Atmosphere/GroundMist2D.prefab";
    private const string AmbientParticlesPrefabPath = "Assets/Prefabs/Atmosphere/AmbientAtmosphere2D.prefab";

    static DynamicLightingAutoSetup()
    {
        EditorApplication.delayCall += RunOnceIfNeeded;
    }

    private static void RunOnceIfNeeded()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorPrefs.GetBool(SetupVersionPrefKey, false) &&
            AssetDatabase.LoadAssetAtPath<GameFontTheme>(FontThemeAssetPath) != null &&
            AssetDatabase.LoadAssetAtPath<GameObject>(DarknessMaskPrefabPath) != null &&
            AssetDatabase.LoadAssetAtPath<GameObject>(WorldBoundsMaskPrefabPath) != null &&
            AssetDatabase.LoadAssetAtPath<GameObject>(DynamicVisibilityPrefabPath) != null &&
            AssetDatabase.LoadAssetAtPath<GameObject>(ShopPedestalPrefabPath) != null &&
            AssetDatabase.LoadAssetAtPath<GameObject>(HealthPickupPrefabPath) != null &&
            AssetDatabase.LoadAssetAtPath<GameObject>(SunbeamPrefabPath) != null &&
            AssetDatabase.LoadAssetAtPath<GameObject>(PostProcessPrefabPath) != null)
        {
            return;
        }

        ApplyAllLightingAndAtmosphere();
        EditorPrefs.SetBool(SetupVersionPrefKey, true);
    }

    [MenuItem("CatPlatformer/Apply Dynamic Lighting & Atmosphere Setup")]
    public static void ApplyAllLightingAndAtmosphere()
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning("[DynamicLightingAutoSetup] Zatrzymaj Play Mode przed uruchomieniem konfiguracji oświetlenia.");
            return;
        }

        if (!AssetDatabase.IsValidFolder("Assets/Prefabs/Atmosphere"))
        {
            AssetDatabase.CreateFolder("Assets/Prefabs", "Atmosphere");
        }

        EnsureFontThemeAsset();

        Material litMat = FindSpriteLitMaterial();
        EnsureAtmospherePrefabs(litMat);
        EnhanceExistingPrefabs(litMat);

        SetupWorldMapScene(litMat);
        SetupSampleScene(litMat);

        EditorSceneManager.OpenScene("Assets/Scenes/WorldMap.unity", OpenSceneMode.Single);
        AssetDatabase.SaveAssets();
        Debug.Log("[DynamicLightingAutoSetup] Pełny pakiet klimatu 2D (Maska Ciemności, God Rays, Mgła, Świetliki, Paralaksa, Bloom, Winieta, Cienie i Pochodnie) został skonfigurowany!");
    }

    private static void EnsureFontThemeAsset()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
        {
            AssetDatabase.CreateFolder("Assets", "Resources");
        }

        GameFontTheme theme = AssetDatabase.LoadAssetAtPath<GameFontTheme>(FontThemeAssetPath);
        if (theme == null)
        {
            theme = ScriptableObject.CreateInstance<GameFontTheme>();
            AssetDatabase.CreateAsset(theme, FontThemeAssetPath);
        }

        theme.regularFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/CormorantUnicase-Regular.ttf");
        theme.mediumFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/CormorantUnicase-Medium.ttf");
        theme.semiBoldFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/CormorantUnicase-SemiBold.ttf");
        theme.boldFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/CormorantUnicase-Bold.ttf");
        theme.lightFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/CormorantUnicase-Light.ttf");
        theme.wispCoinPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Progression/WispCoin.prefab");

        EditorUtility.SetDirty(theme);
        AssetDatabase.SaveAssets();
        GameFontUtility.InvalidateCache();
    }

    private static Material FindSpriteLitMaterial()
    {
        string[] guids = AssetDatabase.FindAssets("Sprite-Lit-Default t:Material");
        for (int i = 0; i < guids.Length; i++)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guids[i]));
            if (mat != null) return mat;
        }
        return null;
    }

    private static void EnsureAtmospherePrefabs(Material litMat)
    {
        Sprite sq = FindSquareSprite();

        // 1. LightingZone2D
        GameObject zoneTemp = new GameObject("LightingZone2D");
        BoxCollider2D zCol = zoneTemp.AddComponent<BoxCollider2D>();
        zCol.isTrigger = true;
        zCol.size = new Vector2(20f, 12f);
        zoneTemp.AddComponent<LightingZone2D>();
        PrefabUtility.SaveAsPrefabAsset(zoneTemp, LightingZonePrefabPath);
        Object.DestroyImmediate(zoneTemp);

        // 2. AtmospherePostProcess (Global URP Bloom + Dynamic Vignette)
        GameObject ppTemp = new GameObject("AtmospherePostProcess");
        ppTemp.AddComponent<AtmospherePostProcessController>();
        PrefabUtility.SaveAsPrefabAsset(ppTemp, PostProcessPrefabPath);
        Object.DestroyImmediate(ppTemp);

        // 3. Torch2D
        GameObject torchTemp = new GameObject("Torch2D");
        torchTemp.transform.localScale = new Vector3(0.32f, 0.72f, 1f);
        BoxCollider2D tCol = torchTemp.AddComponent<BoxCollider2D>();
        tCol.isTrigger = true;
        tCol.size = new Vector2(2.8f, 2.2f);
        SpriteRenderer tSr = torchTemp.AddComponent<SpriteRenderer>();
        tSr.sprite = sq;
        tSr.color = new Color(1.0f, 0.68f, 0.28f, 1f);
        tSr.sortingOrder = 1;
        if (litMat != null) tSr.sharedMaterial = litMat;
        torchTemp.AddComponent<TorchLight2D>();
        WorldObjectLabel lbl = torchTemp.AddComponent<WorldObjectLabel>();
        SerializedObject lblSo = new SerializedObject(lbl);
        lblSo.FindProperty("textScale").floatValue = 0.025f;
        lblSo.FindProperty("verticalOffset").floatValue = 0.45f;
        lblSo.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(torchTemp, TorchPrefabPath);
        Object.DestroyImmediate(torchTemp);

        // 4. DarknessMaskZone2D (lokalna maska ciemności z miękkimi krawędziami + wycinaniem świateł)
        GameObject dmTemp = new GameObject("DarknessMaskZone2D");
        SpriteRenderer dmSr = dmTemp.AddComponent<SpriteRenderer>();
        dmSr.sprite = sq;
        DarknessMaskZone2D dm = dmTemp.AddComponent<DarknessMaskZone2D>();
        SerializedObject dmSo = new SerializedObject(dm);
        dmSo.FindProperty("maskShader").objectReferenceValue = Shader.Find("Custom/SoftDarknessMask2D");
        dmSo.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(dmTemp, DarknessMaskPrefabPath);
        Object.DestroyImmediate(dmTemp);

        // 5. SunbeamGodRays2D
        GameObject rayTemp = new GameObject("SunbeamGodRays2D");
        SpriteRenderer raySr = rayTemp.AddComponent<SpriteRenderer>();
        raySr.sprite = sq;
        SunbeamGodRays2D ray = rayTemp.AddComponent<SunbeamGodRays2D>();
        SerializedObject raySo = new SerializedObject(ray);
        raySo.FindProperty("sunbeamShader").objectReferenceValue = Shader.Find("Custom/SunbeamGodRays2D");
        raySo.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(rayTemp, SunbeamPrefabPath);
        Object.DestroyImmediate(rayTemp);

        // 6. GroundMist2D
        GameObject mistTemp = new GameObject("GroundMist2D");
        SpriteRenderer mistSr = mistTemp.AddComponent<SpriteRenderer>();
        mistSr.sprite = sq;
        GroundMist2D mist = mistTemp.AddComponent<GroundMist2D>();
        SerializedObject mistSo = new SerializedObject(mist);
        mistSo.FindProperty("mistShader").objectReferenceValue = Shader.Find("Custom/ScrollingMist2D");
        mistSo.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(mistTemp, GroundMistPrefabPath);
        Object.DestroyImmediate(mistTemp);

        // 7. AmbientAtmosphere2D (Pyłki / Świetliki / Zarodniki / Żar)
        GameObject ambTemp = new GameObject("AmbientAtmosphere2D");
        ambTemp.AddComponent<AmbientAtmosphere2D>();
        PrefabUtility.SaveAsPrefabAsset(ambTemp, AmbientParticlesPrefabPath);
        Object.DestroyImmediate(ambTemp);

        // 8. WorldBoundsDarknessMask2D (izolacja ciemnością wszystkiego poza granicami gry)
        GameObject wbTemp = new GameObject("WorldBoundsDarknessMask2D");
        SpriteRenderer wbSr = wbTemp.AddComponent<SpriteRenderer>();
        wbSr.sprite = sq;
        WorldBoundsDarknessMask2D wb = wbTemp.AddComponent<WorldBoundsDarknessMask2D>();
        SerializedObject wbSo = new SerializedObject(wb);
        wbSo.FindProperty("boundsShader").objectReferenceValue = Shader.Find("Custom/WorldBoundsDarknessMask2D");
        wbSo.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(wbTemp, WorldBoundsMaskPrefabPath);
        Object.DestroyImmediate(wbTemp);

        // 9. DynamicVisibility2D (subtelne przyciemnienie obszarów poza linią wzroku obu graczy)
        GameObject dvTemp = new GameObject("DynamicVisibility2D");
        SpriteRenderer dvSr = dvTemp.AddComponent<SpriteRenderer>();
        dvSr.sprite = sq;
        DynamicVisibility2D dv = dvTemp.AddComponent<DynamicVisibility2D>();
        SerializedObject dvSo = new SerializedObject(dv);
        dvSo.FindProperty("visibilityShader").objectReferenceValue = Shader.Find("Custom/DynamicVisibility2D");
        dvSo.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(dvTemp, DynamicVisibilityPrefabPath);
        Object.DestroyImmediate(dvTemp);

        // 10. ShopPedestal (diegetyczny postument Sklepu w stylu Noita)
        GameObject shopTemp = new GameObject("ShopPedestal");
        shopTemp.transform.localScale = new Vector3(0.72f, 0.70f, 1f);
        BoxCollider2D shopCol = shopTemp.AddComponent<BoxCollider2D>();
        shopCol.isTrigger = true;
        shopCol.size = new Vector2(1.65f, 2.2f);
        SpriteRenderer shopSr = shopTemp.AddComponent<SpriteRenderer>();
        shopSr.sprite = sq;
        shopSr.color = new Color(0.42f, 0.39f, 0.48f, 1f);
        shopSr.sortingOrder = 2;
        if (litMat != null) shopSr.sharedMaterial = litMat;
        shopTemp.AddComponent<ShopPedestal>();
        PrefabUtility.SaveAsPrefabAsset(shopTemp, ShopPedestalPrefabPath);
        Object.DestroyImmediate(shopTemp);

        // 11. HealthPickup (obiekt odnawiający życie z konfigurowalną zmienną healAmount)
        GameObject healTemp = new GameObject("HealthPickup");
        healTemp.transform.localScale = new Vector3(0.58f, 0.58f, 1f);
        CircleCollider2D healCol = healTemp.AddComponent<CircleCollider2D>();
        healCol.isTrigger = true;
        healCol.radius = 0.65f;
        SpriteRenderer healSr = healTemp.AddComponent<SpriteRenderer>();
        healSr.sprite = ProceduralSpriteUtility.GetCircleSprite();
        healSr.color = new Color(0.28f, 0.96f, 0.56f, 1f);
        healSr.sortingOrder = 12;
        healTemp.AddComponent<HealthPickup>();
        WorldObjectLabel healLbl = healTemp.AddComponent<WorldObjectLabel>();
        SerializedObject healLblSo = new SerializedObject(healLbl);
        healLblSo.FindProperty("textScale").floatValue = 0.025f;
        healLblSo.FindProperty("verticalOffset").floatValue = 0.42f;
        healLblSo.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(healTemp, HealthPickupPrefabPath);
        Object.DestroyImmediate(healTemp);
    }

    private static void EnhanceExistingPrefabs(Material litMat)
    {
        // Włączamy Post-Processing (Bloom + Winieta) na CoopCamera.prefab
        string camPath = "Assets/Prefabs/Core/CoopCamera.prefab";
        GameObject camRoot = PrefabUtility.LoadPrefabContents(camPath);
        if (camRoot != null)
        {
            UniversalAdditionalCameraData uacd = camRoot.GetComponent<UniversalAdditionalCameraData>();
            if (uacd == null) uacd = camRoot.AddComponent<UniversalAdditionalCameraData>();
            uacd.renderPostProcessing = true;
            PrefabUtility.SaveAsPrefabAsset(camRoot, camPath);
            PrefabUtility.UnloadPrefabContents(camRoot);
        }

        // Gracze: PlayerLightAura + PlayerAnimatorBridge (gotowe pod przyszłe sprite-sheety!)
        foreach (string pPath in new[] { "Assets/Prefabs/Core/Player1_Kuro.prefab", "Assets/Prefabs/Core/Player2_Shiro.prefab" })
        {
            GameObject root = PrefabUtility.LoadPrefabContents(pPath);
            if (root == null) continue;
            PlayerLightAura aura = root.GetComponent<PlayerLightAura>();
            if (aura == null) aura = root.AddComponent<PlayerLightAura>();
            SerializedObject so = new SerializedObject(aura);
            so.FindProperty("lightEnabled").boolValue = false;
            so.FindProperty("autoColorByPlayerNumber").boolValue = true;
            so.FindProperty("castShadows").boolValue = true;
            so.FindProperty("shadowStrength").floatValue = 0.84f;
            so.ApplyModifiedPropertiesWithoutUndo();

            if (root.GetComponent<PlayerAnimatorBridge>() == null)
            {
                root.AddComponent<PlayerAnimatorBridge>();
            }

            ApplyLitMaterialRecursive(root, litMat);
            PrefabUtility.SaveAsPrefabAsset(root, pPath);
            PrefabUtility.UnloadPrefabContents(root);
        }

        // Światła Point Light 2D na obiektach kluczowych (Checkpoint, Kapliczka, Moneta, Boss)
        AddPointLightToPrefab("Assets/Prefabs/Progression/Checkpoint.prefab", "CheckpointLight2D",
            new Color(0.42f, 1.0f, 0.64f, 1f), 1.35f, 1.0f, 5.8f, castShadows: true, shadowStr: 0.62f, litMat);
        AddPointLightToPrefab("Assets/Prefabs/Progression/AbilityShrine.prefab", "ShrineLight2D",
            new Color(0.35f, 0.92f, 1.0f, 1f), 1.65f, 1.2f, 7.0f, castShadows: true, shadowStr: 0.65f, litMat);
        AddPointLightToPrefab("Assets/Prefabs/Progression/WispCoin.prefab", "CoinLight2D",
            new Color(1.0f, 0.88f, 0.36f, 1f), 0.80f, 0.25f, 2.5f, castShadows: false, shadowStr: 0f, litMat);
        AddPointLightToPrefab("Assets/Prefabs/Enemies/TwinPhaseBoss.prefab", "BossLight2D",
            new Color(0.95f, 0.38f, 0.58f, 1f), 1.65f, 1.5f, 8.2f, castShadows: false, shadowStr: 0f, litMat);

        // Ruchome/zniszczalne ściany rzucające cienie 2D (jawnie podpięte pod BoxCollider2D + wszystkie Sorting Layers!)
        foreach (string sPath in new[] {
            "Assets/Prefabs/Mechanisms/VerticalDoor.prefab",
            "Assets/Prefabs/Surfaces/BreakableWall.prefab",
            "Assets/Prefabs/Surfaces/NeutralWall.prefab" })
        {
            GameObject root = PrefabUtility.LoadPrefabContents(sPath);
            if (root == null) continue;
            ShadowCaster2D sc = root.GetComponent<ShadowCaster2D>();
            if (sc == null) sc = root.AddComponent<ShadowCaster2D>();
            ConfigureShadowCasterFromCollider(sc, root.GetComponent<Collider2D>());
            ApplyLitMaterialRecursive(root, litMat);
            PrefabUtility.SaveAsPrefabAsset(root, sPath);
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void AddPointLightToPrefab(string prefabPath, string childName, Color color,
        float intensity, float innerR, float outerR, bool castShadows, float shadowStr, Material litMat)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        if (root == null) return;

        Transform existing = root.transform.Find(childName);
        Light2D light = existing != null ? existing.GetComponent<Light2D>() : null;
        if (light == null)
        {
            GameObject go = new GameObject(childName);
            go.transform.SetParent(root.transform, false);
            light = go.AddComponent<Light2D>();
        }

        light.lightType = Light2D.LightType.Point;
        light.color = color;
        light.intensity = intensity;
        light.pointLightInnerRadius = innerR;
        light.pointLightOuterRadius = outerR;
        light.falloffIntensity = 0.58f;
        light.shadowsEnabled = castShadows;
        light.shadowIntensity = shadowStr;

        ApplyLitMaterialRecursive(root, litMat);
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        PrefabUtility.UnloadPrefabContents(root);
    }

    private static void SetupWorldMapScene(Material litMat)
    {
        EditorSceneManager.OpenScene("Assets/Scenes/WorldMap.unity", OpenSceneMode.Single);

        // Post-processing na głównej kamerze w scenie
        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            UniversalAdditionalCameraData uacd = mainCam.GetComponent<UniversalAdditionalCameraData>();
            if (uacd == null) uacd = mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            uacd.renderPostProcessing = true;
        }

        // Global Light 2D
        Light2D globalLight = FindGlobalLight();
        if (globalLight == null)
        {
            GameObject g = new GameObject("Global Light 2D");
            globalLight = g.AddComponent<Light2D>();
            globalLight.lightType = Light2D.LightType.Global;
        }
        globalLight.color = new Color(1.0f, 0.99f, 0.94f, 1f);
        globalLight.intensity = 0.96f;

        // Materiał Sprite-Lit-Default na świecie (bez ruszania etykiet i niestandardowych shaderów!)
        if (litMat != null)
        {
            foreach (TilemapRenderer tmr in Object.FindObjectsByType<TilemapRenderer>(FindObjectsSortMode.None))
            {
                tmr.sharedMaterial = litMat;
            }
            foreach (SpriteRenderer sr in Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
            {
                if (sr == null) continue;
                if (sr.GetComponent<DarknessMaskZone2D>() != null ||
                    sr.GetComponent<WorldBoundsDarknessMask2D>() != null ||
                    sr.GetComponent<DynamicVisibility2D>() != null ||
                    sr.GetComponent<SunbeamGodRays2D>() != null ||
                    sr.GetComponent<GroundMist2D>() != null) continue;
                if (sr.gameObject.name.StartsWith("Label_") ||
                    sr.gameObject.name == "FloatingRelic" ||
                    sr.gameObject.name == "RelicHalo" ||
                    sr.gameObject.name == "HealCore" ||
                    sr.GetComponent<HealthPickup>() != null) continue;
                sr.sharedMaterial = litMat;
            }
        }

        // Paralaksa na warstwach tła Normal BG (BG_Layer5 -> najdalej, BG_Layer1 -> najbliżej!)
        foreach (SpriteRenderer sr in Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
        {
            if (sr == null || !sr.gameObject.name.StartsWith("BG_Layer")) continue;
            ParallaxBackground2D p = sr.GetComponent<ParallaxBackground2D>();
            if (p == null) p = sr.gameObject.AddComponent<ParallaxBackground2D>();
            float px = 0.5f, py = 0.3f;
            if (sr.gameObject.name.StartsWith("BG_Layer5")) { px = 0.84f; py = 0.52f; }
            else if (sr.gameObject.name.StartsWith("BG_Layer4")) { px = 0.68f; py = 0.42f; }
            else if (sr.gameObject.name.StartsWith("BG_Layer3")) { px = 0.50f; py = 0.32f; }
            else if (sr.gameObject.name.StartsWith("BG_Layer2")) { px = 0.32f; py = 0.22f; }
            else if (sr.gameObject.name.StartsWith("BG_Layer1")) { px = 0.16f; py = 0.12f; }
            SerializedObject pSo = new SerializedObject(p);
            pSo.FindProperty("parallaxFactorX").floatValue = px;
            pSo.FindProperty("parallaxFactorY").floatValue = py;
            pSo.ApplyModifiedPropertiesWithoutUndo();
        }

        // Cienie 2D na GroundTilemap — KLUCZOWA POPRAWKA UNITY 6:
        // Jawnie przypinamy CompositeCollider2D (a NIE TilemapCollider2D, który po Merge ma 0 kształtów!)
        // oraz ShadowShape2DProvider_Collider2D i wszystkie warstwy Sorting Layers!
        Tilemap tm = Object.FindFirstObjectByType<Tilemap>();
        if (tm != null)
        {
            CompositeCollider2D compCol = tm.GetComponent<CompositeCollider2D>();
            ShadowCaster2D sc = tm.GetComponent<ShadowCaster2D>();
            if (sc == null) sc = tm.gameObject.AddComponent<ShadowCaster2D>();
            ConfigureShadowCasterFromCollider(sc, compCol != null ? (Collider2D)compCol : tm.GetComponent<Collider2D>());
        }

        // Upewniamy się, że wszystkie VerticalDoor w scenie też mają poprawnie podpięty ShadowCaster2D
        foreach (VerticalDoor door in Object.FindObjectsByType<VerticalDoor>(FindObjectsSortMode.None))
        {
            if (door == null) continue;
            ShadowCaster2D dsc = door.GetComponent<ShadowCaster2D>();
            if (dsc == null) dsc = door.gameObject.AddComponent<ShadowCaster2D>();
            ConfigureShadowCasterFromCollider(dsc, door.GetComponent<Collider2D>());
        }

        // Idempotentna przebudowa grupy atmosfery i oświetlenia
        GameObject oldRoot = GameObject.Find("--- LIGHTING & SHADOWS ---");
        if (oldRoot != null) Object.DestroyImmediate(oldRoot);

        GameObject lightRoot = new GameObject("--- LIGHTING & SHADOWS ---");
        Transform zonesRoot = new GameObject("LightingZones").transform; zonesRoot.SetParent(lightRoot.transform);
        Transform masksRoot = new GameObject("DarknessMasks").transform; masksRoot.SetParent(lightRoot.transform);
        Transform raysRoot = new GameObject("SunbeamGodRays").transform; raysRoot.SetParent(lightRoot.transform);
        Transform mistRoot = new GameObject("GroundMist").transform; mistRoot.SetParent(lightRoot.transform);
        Transform ambRoot = new GameObject("AmbientParticles").transform; ambRoot.SetParent(lightRoot.transform);
        Transform torchesRoot = new GameObject("Torches").transform; torchesRoot.SetParent(lightRoot.transform);

        // Globalny Post-Processing (Bloom + dynamiczna Winieta)
        GameObject ppPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PostProcessPrefabPath);
        GameObject ppGo = (GameObject)PrefabUtility.InstantiatePrefab(ppPrefab);
        ppGo.transform.SetParent(lightRoot.transform);

        // Specjalna Maska Ciemności Granic Świata (całkowicie odcina widoczność poza mapą!)
        GameObject wbPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorldBoundsMaskPrefabPath);
        if (wbPrefab != null)
        {
            GameObject wbGo = (GameObject)PrefabUtility.InstantiatePrefab(wbPrefab);
            wbGo.name = "WorldBoundsDarknessMask2D";
            wbGo.transform.SetParent(lightRoot.transform);
            WorldBoundsDarknessMask2D wbComp = wbGo.GetComponent<WorldBoundsDarknessMask2D>();
            if (wbComp != null)
            {
                // Uwzględniamy wąski korytarz skrótu powrotnego z areny bossa (BossReturnShortcutDoor przy X=30.5, Y=20)
                // łączący Room7_BossArena z Hubem / Room9_Biome2Ascent.
                SerializedObject wbSo = new SerializedObject(wbComp);
                SerializedProperty extraProp = wbSo.FindProperty("extraPlayableRects");
                if (extraProp != null)
                {
                    extraProp.arraySize = 1;
                    extraProp.GetArrayElementAtIndex(0).rectValue = new Rect(25f, 16f, 6f, 8f);
                }
                wbSo.FindProperty("wallPadding").floatValue = 1.1f;
                wbSo.FindProperty("edgeFeather").floatValue = 0.75f;
                wbSo.ApplyModifiedPropertiesWithoutUndo();
                wbComp.RefreshPlayableBounds(forceImmediate: true);
            }
        }

        // Subtelny system dynamicznej widoczności linii wzroku (przyciemnia pokoje/obszary za ścianami niewidoczne dla żadnego gracza)
        GameObject dvPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DynamicVisibilityPrefabPath);
        if (dvPrefab != null)
        {
            GameObject dvGo = (GameObject)PrefabUtility.InstantiatePrefab(dvPrefab);
            dvGo.name = "DynamicVisibility2D";
            dvGo.transform.SetParent(lightRoot.transform);
        }

        // --- 1. STREFY OŚWIETLENIA I WINIETY (LightingZone2D — zbalansowane pod Split-Screen!) ---
        CreateLightingZone("Lighting_01_SunlitHub", new Rect(0, 0, 88, 16),
            new Color(1.0f, 0.99f, 0.94f, 1f), 0.96f, LightingZone2D.PlayerLightBehavior.ForceOff, 1.0f,
            0.14f, new Color(0.04f, 0.05f, 0.08f, 1f), new Color(1.0f, 0.99f, 0.96f, 1f), 0, zonesRoot);

        CreateLightingZone("Lighting_01B_SunlitAscent", new Rect(0, 16, 26, 20),
            new Color(0.95f, 0.99f, 1.0f, 1f), 0.94f, LightingZone2D.PlayerLightBehavior.ForceOff, 1.0f,
            0.16f, new Color(0.03f, 0.06f, 0.08f, 1f), new Color(0.96f, 1.0f, 0.98f, 1f), 0, zonesRoot);

        CreateLightingZone("Lighting_02_ShrineSanctuary", new Rect(88, 0, 22, 14),
            new Color(0.72f, 0.86f, 1.0f, 1f), 0.62f, LightingZone2D.PlayerLightBehavior.ForceOn, 0.95f,
            0.26f, new Color(0.02f, 0.06f, 0.14f, 1f), new Color(0.92f, 0.97f, 1.0f, 1f), 2, zonesRoot);

        CreateLightingZone("Lighting_03_ClimbingShaft", new Rect(110, 0, 16, 30),
            new Color(0.80f, 0.88f, 0.96f, 1f), 0.70f, LightingZone2D.PlayerLightBehavior.ForceOn, 0.90f,
            0.22f, new Color(0.03f, 0.05f, 0.10f, 1f), Color.white, 1, zonesRoot);

        CreateLightingZone("Lighting_04_DarkSecretCavern", new Rect(126, 8, 14, 10),
            new Color(0.55f, 0.62f, 0.84f, 1f), 0.45f, LightingZone2D.PlayerLightBehavior.ForceOn, 1.22f,
            0.38f, new Color(0.01f, 0.02f, 0.07f, 1f), new Color(0.86f, 0.90f, 1.0f, 1f), 5, zonesRoot);

        CreateLightingZone("Lighting_05_TwilightChambers", new Rect(60, 16, 50, 14),
            new Color(0.76f, 0.70f, 0.92f, 1f), 0.56f, LightingZone2D.PlayerLightBehavior.ForceOn, 1.05f,
            0.29f, new Color(0.06f, 0.03f, 0.12f, 1f), new Color(0.95f, 0.92f, 1.0f, 1f), 2, zonesRoot);

        CreateLightingZone("Lighting_06_BossArena", new Rect(30, 16, 30, 16),
            new Color(0.82f, 0.64f, 0.76f, 1f), 0.48f, LightingZone2D.PlayerLightBehavior.ForceOn, 1.15f,
            0.36f, new Color(0.14f, 0.02f, 0.06f, 1f), new Color(1.0f, 0.93f, 0.94f, 1f), 4, zonesRoot);

        // --- 2. LOKALNE MASKI CIEMNOŚCI Z MIĘKKIMI KRAWĘDZIAMI (SoftDarknessMask2D — niezależne per pokój!) ---
        PlaceDarknessMask("DarkMask_02_ShrineSanctuary", new Rect(87.5f, 0, 23, 14),
            new Color(0.02f, 0.05f, 0.12f, 0.46f), new Vector4(3.2f, 3.2f, 1.5f, 1.5f), masksRoot);

        PlaceDarknessMask("DarkMask_03_ClimbingShaft", new Rect(110, 0, 16, 30),
            new Color(0.03f, 0.04f, 0.09f, 0.28f), new Vector4(2.8f, 2.5f, 2.0f, 2.0f), masksRoot);

        // Głęboka ciemna jaskinia — płynne 3.6u przejście przy wejściu od lewej, a w głębi pełny mrok rozcinany światłem!
        PlaceDarknessMask("DarkMask_04_DarkSecretCavern", new Rect(124.5f, 8, 16.5f, 10.5f),
            new Color(0.015f, 0.02f, 0.06f, 0.88f), new Vector4(3.8f, 1.2f, 1.2f, 1.2f), masksRoot);

        PlaceDarknessMask("DarkMask_05_TwilightChambers", new Rect(59.5f, 16, 51.5f, 14),
            new Color(0.05f, 0.03f, 0.11f, 0.52f), new Vector4(3.2f, 3.6f, 1.5f, 1.5f), masksRoot);

        PlaceDarknessMask("DarkMask_06_BossArena", new Rect(29.5f, 16, 31f, 16),
            new Color(0.08f, 0.02f, 0.06f, 0.60f), new Vector4(2.2f, 3.5f, 1.5f, 1.5f), masksRoot);

        // --- 3. PROMIENIE ŚWIATŁA SŁONECZNEGO / KSIĘŻYCOWEGO (SunbeamGodRays2D) ---
        PlaceSunbeams("Sunbeams_Hub", new Vector3(14.5f, 8.2f, 0f), new Vector2(18f, 12.5f),
            new Color(1.0f, 0.95f, 0.76f, 0.24f), 4.5f, 0.36f, raysRoot);
        PlaceSunbeams("Sunbeams_Gallery", new Vector3(48.0f, 7.2f, 0f), new Vector2(22f, 10.2f),
            new Color(1.0f, 0.96f, 0.80f, 0.18f), 5.2f, 0.30f, raysRoot);
        PlaceSunbeams("Sunbeams_WallJumpShrine", new Vector3(99.5f, 7.4f, 0f), new Vector2(9.5f, 10.2f),
            new Color(0.38f, 0.92f, 1.0f, 0.28f), 3.0f, 0.12f, raysRoot);
        PlaceSunbeams("Sunbeams_Biome2Ascent", new Vector3(13.0f, 25.5f, 0f), new Vector2(20f, 16f),
            new Color(0.86f, 1.0f, 0.88f, 0.22f), 4.8f, -0.28f, raysRoot);

        // --- 4. PŁYNĄCA MGŁA PRZY ZIEMI (GroundMist2D) ---
        PlaceGroundMist("Mist_SecretCavern", new Vector3(133.5f, 11.4f, 0f), new Vector2(12.5f, 2.8f),
            new Color(0.32f, 0.48f, 0.78f, 0.34f), mistRoot);
        PlaceGroundMist("Mist_TwilightSplit", new Vector3(96.5f, 19.3f, 0f), new Vector2(22f, 3.0f),
            new Color(0.55f, 0.44f, 0.78f, 0.28f), mistRoot);
        PlaceGroundMist("Mist_Antechamber", new Vector3(72.0f, 19.3f, 0f), new Vector2(18f, 2.8f),
            new Color(0.50f, 0.46f, 0.74f, 0.26f), mistRoot);
        PlaceGroundMist("Mist_BossArena", new Vector3(45.0f, 19.4f, 0f), new Vector2(25f, 3.2f),
            new Color(0.72f, 0.24f, 0.38f, 0.30f), mistRoot);

        // --- 5. PYŁKI / ŚWIETLIKI / ZARODNIKI / ŻAR (AmbientAtmosphere2D) ---
        PlaceAtmosphereParticles("DustMotes_Hub", new Vector3(15f, 8f, 0f), new Vector2(26f, 11f),
            AmbientAtmosphere2D.AtmospherePreset.SunlitDustMotes, 6.5f, ambRoot);
        PlaceAtmosphereParticles("DustMotes_Gallery", new Vector3(52f, 7f, 0f), new Vector2(38f, 9f),
            AmbientAtmosphere2D.AtmospherePreset.SunlitDustMotes, 6.0f, ambRoot);
        PlaceAtmosphereParticles("Fireflies_Shrine", new Vector3(99f, 7f, 0f), new Vector2(18f, 9f),
            AmbientAtmosphere2D.AtmospherePreset.MysticFireflies, 5.5f, ambRoot);
        PlaceAtmosphereParticles("Fireflies_SecretCavern", new Vector3(133.5f, 13.5f, 0f), new Vector2(11f, 6.5f),
            AmbientAtmosphere2D.AtmospherePreset.MysticFireflies, 6.0f, ambRoot);
        PlaceAtmosphereParticles("Spores_Twilight", new Vector3(84f, 23f, 0f), new Vector2(44f, 9f),
            AmbientAtmosphere2D.AtmospherePreset.TwilightSpores, 7.5f, ambRoot);
        PlaceAtmosphereParticles("Embers_BossArena", new Vector3(45f, 23.5f, 0f), new Vector2(25f, 10f),
            AmbientAtmosphere2D.AtmospherePreset.BossEmbers, 8.5f, ambRoot);

        // --- 6. POCHODNIE I KOKSOWNIKI 2D (Torch2D) ---
        Color warmAmber = new Color(1.0f, 0.68f, 0.28f, 1f);
        Color shrineCyan = new Color(0.36f, 0.90f, 1.0f, 1f);
        Color duskViolet = new Color(0.86f, 0.56f, 1.0f, 1f);
        Color bossCrimson = new Color(1.0f, 0.44f, 0.26f, 1f);

        PlaceTorch("Torch_HubShop_L", new Vector3(3.4f, 4.4f, 0f), warmAmber, 1.25f, 5.2f, startLit: true, torchesRoot);
        PlaceTorch("Torch_HubShop_R", new Vector3(9.4f, 4.4f, 0f), warmAmber, 1.25f, 5.2f, startLit: true, torchesRoot);
        PlaceTorch("Torch_Shrine_L", new Vector3(93.5f, 4.8f, 0f), shrineCyan, 1.45f, 6.4f, startLit: true, torchesRoot);
        PlaceTorch("Torch_Shrine_R", new Vector3(104.5f, 4.8f, 0f), shrineCyan, 1.45f, 6.4f, startLit: true, torchesRoot);
        PlaceTorch("Torch_Shaft_Low", new Vector3(115.6f, 8.2f, 0f), warmAmber, 1.35f, 6.0f, startLit: true, torchesRoot);
        PlaceTorch("Torch_Shaft_High", new Vector3(119.4f, 15.2f, 0f), warmAmber, 1.35f, 6.0f, startLit: true, torchesRoot);
        PlaceTorch("Torch_Secret_Entry", new Vector3(129.6f, 12.2f, 0f), warmAmber, 1.50f, 6.0f, startLit: true, torchesRoot);
        PlaceTorch("Torch_Secret_Unlit", new Vector3(136.8f, 12.2f, 0f), warmAmber, 1.70f, 7.4f, startLit: false, torchesRoot);
        PlaceTorch("Torch_Split_Mid", new Vector3(97.5f, 21.5f, 0f), duskViolet, 1.45f, 6.6f, startLit: true, torchesRoot);
        PlaceTorch("Torch_Antechamber", new Vector3(77.5f, 22.0f, 0f), warmAmber, 1.45f, 6.6f, startLit: true, torchesRoot);
        PlaceTorch("Torch_Boss_BL", new Vector3(34.2f, 21.8f, 0f), bossCrimson, 1.60f, 7.4f, startLit: true, torchesRoot);
        PlaceTorch("Torch_Boss_BR", new Vector3(55.8f, 21.8f, 0f), bossCrimson, 1.60f, 7.4f, startLit: true, torchesRoot);
        PlaceTorch("Torch_Boss_TL", new Vector3(37.5f, 27.6f, 0f), bossCrimson, 1.45f, 6.8f, startLit: true, torchesRoot);
        PlaceTorch("Torch_Boss_TR", new Vector3(52.5f, 27.6f, 0f), bossCrimson, 1.45f, 6.8f, startLit: true, torchesRoot);

        // --- 7. DIEGETYCZNY SKLEP W STYLU NOITA (4 postumenty w zarezerwowanej wnęce Huba!) ---
        GameObject oldShop = GameObject.Find("--- HUB NOITA SHOP ---");
        if (oldShop != null) Object.DestroyImmediate(oldShop);
        GameObject shopRoot = new GameObject("--- HUB NOITA SHOP ---");

        PlaceShopPedestal("Shop_MaxHP", "hub_shop_maxhp", ShopPedestal.ShopUpgradeType.MaxHealthBoost, 5,
            new Vector3(4.0f, 2.35f, 0f), shopRoot.transform);
        PlaceShopPedestal("Shop_Stamina", "hub_shop_stamina", ShopPedestal.ShopUpgradeType.StaminaAndBowSpeed, 6,
            new Vector3(5.6f, 2.35f, 0f), shopRoot.transform);
        PlaceShopPedestal("Shop_ArrowDmg", "hub_shop_arrowdmg", ShopPedestal.ShopUpgradeType.ArrowDamageBoost, 7,
            new Vector3(7.2f, 2.35f, 0f), shopRoot.transform);
        PlaceShopPedestal("Shop_ExtraArrow", "hub_shop_extraarrow", ShopPedestal.ShopUpgradeType.ExtraActiveArrow, 8,
            new Vector3(8.8f, 2.35f, 0f), shopRoot.transform);

        // --- 8. OBIEKTY ODNAWIAJĄCE ŻYCIE (HealthPickup) ---
        GameObject oldHeals = GameObject.Find("--- HEALTH PICKUPS ---");
        if (oldHeals != null) Object.DestroyImmediate(oldHeals);
        GameObject healsRoot = new GameObject("--- HEALTH PICKUPS ---");

        PlaceHealthPickup("HealthOrb_ClimbingShaft", 35f, healBoth: false, new Vector3(118.0f, 14.5f, 0f), healsRoot.transform);
        PlaceHealthPickup("HealthOrb_PreBoss", 50f, healBoth: true, new Vector3(64.5f, 19.6f, 0f), healsRoot.transform);

        EditorSceneManager.SaveOpenScenes();
    }

    private static void PlaceHealthPickup(string name, float healAmount, bool healBoth, Vector3 pos, Transform parent)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HealthPickupPrefabPath);
        if (prefab == null) return;
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.position = pos;

        HealthPickup hp = go.GetComponent<HealthPickup>();
        if (hp != null)
        {
            SerializedObject so = new SerializedObject(hp);
            so.FindProperty("healAmount").floatValue = healAmount;
            so.FindProperty("healBothPlayers").boolValue = healBoth;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    private static void PlaceShopPedestal(string name, string itemId, ShopPedestal.ShopUpgradeType upgradeType, int price, Vector3 pos, Transform parent)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ShopPedestalPrefabPath);
        if (prefab == null) return;
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.position = pos;

        ShopPedestal ped = go.GetComponent<ShopPedestal>();
        if (ped != null)
        {
            SerializedObject so = new SerializedObject(ped);
            so.FindProperty("shopItemId").stringValue = itemId;
            so.FindProperty("upgradeType").enumValueIndex = (int)upgradeType;
            so.FindProperty("priceCoins").intValue = price;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    private static void SetupSampleScene(Material litMat)
    {
        if (!System.IO.File.Exists("Assets/Scenes/SampleScene.unity")) return;
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);

        if (FindGlobalLight() == null)
        {
            GameObject g = new GameObject("Global Light 2D");
            Light2D gl = g.AddComponent<Light2D>();
            gl.lightType = Light2D.LightType.Global;
            gl.intensity = 0.95f;
        }

        if (Object.FindFirstObjectByType<AtmospherePostProcessController>() == null)
        {
            GameObject ppPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PostProcessPrefabPath);
            if (ppPrefab != null) PrefabUtility.InstantiatePrefab(ppPrefab);
        }

        if (Object.FindFirstObjectByType<WorldBoundsDarknessMask2D>() == null)
        {
            GameObject wbPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorldBoundsMaskPrefabPath);
            if (wbPrefab != null) PrefabUtility.InstantiatePrefab(wbPrefab);
        }

        if (Object.FindFirstObjectByType<DynamicVisibility2D>() == null)
        {
            GameObject dvPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DynamicVisibilityPrefabPath);
            if (dvPrefab != null) PrefabUtility.InstantiatePrefab(dvPrefab);
        }

        foreach (PlayerController pc in Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
        {
            if (pc.GetComponent<PlayerLightAura>() == null) pc.gameObject.AddComponent<PlayerLightAura>();
        }

        EditorSceneManager.SaveOpenScenes();
    }

    private static void CreateLightingZone(string name, Rect rect, Color color, float intensity,
        LightingZone2D.PlayerLightBehavior lightMode, float radMult,
        float vignetteIntensity, Color vignetteColor, Color moodFilter, int priority, Transform parent)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(LightingZonePrefabPath);
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.position = new Vector3(rect.center.x, rect.center.y, 0f);

        BoxCollider2D col = go.GetComponent<BoxCollider2D>();
        col.isTrigger = true;
        col.size = new Vector2(rect.width, rect.height);

        LightingZone2D zone = go.GetComponent<LightingZone2D>();
        SerializedObject so = new SerializedObject(zone);
        so.FindProperty("ambientColor").colorValue = color;
        so.FindProperty("ambientIntensity").floatValue = intensity;
        so.FindProperty("playerLightMode").enumValueIndex = (int)lightMode;
        so.FindProperty("playerLightRadiusMultiplier").floatValue = radMult;
        so.FindProperty("vignetteIntensity").floatValue = vignetteIntensity;
        so.FindProperty("vignetteColor").colorValue = vignetteColor;
        so.FindProperty("moodColorFilter").colorValue = moodFilter;
        so.FindProperty("priority").intValue = priority;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void PlaceDarknessMask(string name, Rect rect, Color darkCol, Vector4 softness, Transform parent)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DarknessMaskPrefabPath);
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.position = new Vector3(rect.center.x, rect.center.y, 0f);

        DarknessMaskZone2D dm = go.GetComponent<DarknessMaskZone2D>();
        SerializedObject so = new SerializedObject(dm);
        so.FindProperty("maskSize").vector2Value = new Vector2(rect.width, rect.height);
        so.FindProperty("darknessColor").colorValue = darkCol;
        so.FindProperty("edgeSoftness").vector4Value = softness;
        so.ApplyModifiedPropertiesWithoutUndo();
        dm.ApplyVisualSettings();
    }

    private static void PlaceSunbeams(string name, Vector3 pos, Vector2 size, Color col, float beamCount, float slant, Transform parent)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SunbeamPrefabPath);
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.position = pos;

        SunbeamGodRays2D rays = go.GetComponent<SunbeamGodRays2D>();
        SerializedObject so = new SerializedObject(rays);
        so.FindProperty("areaSize").vector2Value = size;
        so.FindProperty("rayColor").colorValue = col;
        so.FindProperty("beamCount").floatValue = beamCount;
        so.FindProperty("slant").floatValue = slant;
        so.ApplyModifiedPropertiesWithoutUndo();
        rays.ApplyProperties();
    }

    private static void PlaceGroundMist(string name, Vector3 pos, Vector2 size, Color col, Transform parent)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GroundMistPrefabPath);
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.position = pos;

        GroundMist2D mist = go.GetComponent<GroundMist2D>();
        SerializedObject so = new SerializedObject(mist);
        so.FindProperty("mistSize").vector2Value = size;
        so.FindProperty("mistColor").colorValue = col;
        so.ApplyModifiedPropertiesWithoutUndo();
        mist.ApplyProperties();
    }

    private static void PlaceAtmosphereParticles(string name, Vector3 pos, Vector2 size, AmbientAtmosphere2D.AtmospherePreset preset, float rate, Transform parent)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AmbientParticlesPrefabPath);
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.position = pos;

        AmbientAtmosphere2D amb = go.GetComponent<AmbientAtmosphere2D>();
        SerializedObject so = new SerializedObject(amb);
        so.FindProperty("preset").enumValueIndex = (int)preset;
        so.FindProperty("areaSize").vector2Value = size;
        so.FindProperty("emissionRate").floatValue = rate;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void PlaceTorch(string name, Vector3 pos, Color flameColor, float intensity, float outerR, bool startLit, Transform parent)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TorchPrefabPath);
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.position = pos;

        TorchLight2D torch = go.GetComponent<TorchLight2D>();
        SerializedObject so = new SerializedObject(torch);
        so.FindProperty("startLit").boolValue = startLit;
        so.FindProperty("flameColor").colorValue = flameColor;
        so.FindProperty("baseIntensity").floatValue = intensity;
        so.FindProperty("outerRadius").floatValue = outerR;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Light2D FindGlobalLight()
    {
        foreach (Light2D l in Object.FindObjectsByType<Light2D>(FindObjectsSortMode.None))
        {
            if (l != null && l.lightType == Light2D.LightType.Global) return l;
        }
        return null;
    }

    private static void ApplyLitMaterialRecursive(GameObject root, Material litMat)
    {
        if (litMat == null || root == null) return;
        foreach (SpriteRenderer sr in root.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (sr != null) sr.sharedMaterial = litMat;
        }
    }

    private static Sprite FindSquareSprite()
    {
        string[] guids = AssetDatabase.FindAssets("Square t:Sprite");
        if (guids.Length > 0)
        {
            Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(guids[0]));
            if (sp != null) return sp;
        }
        return AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
    }

    /// <summary>
    /// Konfiguruje ShadowCaster2D w Unity 6 URP 2D tak, aby jawnie korzystał z podanego Collider2D
    /// (szczególnie CompositeCollider2D na GroundTilemap!) i rzucał realne cienie na wszystkie warstwy Sorting Layers.
    /// </summary>
    private static void ConfigureShadowCasterFromCollider(ShadowCaster2D sc, Collider2D collider)
    {
        if (sc == null) return;

        sc.castingOption = ShadowCaster2D.ShadowCastingOptions.CastShadow;
        SerializedObject so = new SerializedObject(sc);

        // 1. Zastosuj cienie do WSZYSTKICH Sorting Layers (w tym Default = 0)
        SerializedProperty layersProp = so.FindProperty("m_ApplyToSortingLayers");
        if (layersProp != null)
        {
            SortingLayer[] allLayers = SortingLayer.layers;
            layersProp.arraySize = allLayers.Length;
            for (int i = 0; i < allLayers.Length; i++)
            {
                layersProp.GetArrayElementAtIndex(i).intValue = allLayers[i].id;
            }
        }

        // 2. Jawnie ustaw ShadowShape2DProvider_Collider2D i wskaż CompositeCollider2D / BoxCollider2D
        if (collider != null)
        {
            SerializedProperty srcProp = so.FindProperty("m_ShadowCastingSource");
            if (srcProp != null) srcProp.intValue = 2; // ShadowCastingSources.ShapeProvider

            SerializedProperty compProp = so.FindProperty("m_ShadowShape2DComponent");
            if (compProp != null) compProp.objectReferenceValue = collider;

            SerializedProperty provProp = so.FindProperty("m_ShadowShape2DProvider");
            if (provProp != null)
            {
                System.Type providerType = typeof(ShadowCaster2D).Assembly.GetType("UnityEngine.Rendering.Universal.ShadowShape2DProvider_Collider2D");
                if (providerType != null)
                {
                    provProp.managedReferenceValue = System.Activator.CreateInstance(providerType);
                }
            }
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(sc);

        // Wymuszamy natychmiastowe przebudowanie siatki cienia z nowego źródła
        sc.enabled = false;
        sc.enabled = true;
    }
}
