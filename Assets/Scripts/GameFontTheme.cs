using UnityEngine;

/// <summary>
/// Zasób ScriptableObject (Assets/Resources/GameFontTheme.asset) przechowujący referencje do wszystkich
/// wag nowej czcionki Cormorant Unicase (Regular, Medium, SemiBold, Bold, Light).
/// Dzięki zapisaniu w folderze Resources, Unity automatycznie dołącza pliki .ttf do buildów Steam/Windows
/// bez konieczności przenoszenia ich z głównego folderu Assets/!
///
/// JAK EDYTOWAĆ:
/// - Aby podmienić czcionkę w całej grze jednocześnie (UI, HUD, Menu, Mapa, Sklep, Etykiety),
///   podmień pliki Font w zasobie Assets/Resources/GameFontTheme.asset!
/// </summary>
[CreateAssetMenu(fileName = "GameFontTheme", menuName = "CatPlatformer/Game Font Theme")]
public class GameFontTheme : ScriptableObject
{
    [Header("Wagi czcionki Cormorant Unicase")]
    public Font regularFont;
    public Font mediumFont;
    public Font semiBoldFont;
    public Font boldFont;
    public Font lightFont;

    [Header("Wspólne referencje zasobów (dla dropów w runtime)")]
    [Tooltip("Prefab WispCoin używany jako wzór grafiki i animacji dla monet wypadających z przeciwników i bossów.")]
    public GameObject wispCoinPrefab;
}

/// <summary>
/// Centralny pomocnik czcionek gry (Cormorant Unicase z bezpiecznym fallbackiem do LegacyRuntime.ttf).
/// Używany przez wszystkie panele UI (CoopHUD, MainMenu, PauseMenu, WorldMap, GameBanner, BossHealthBar,
/// SoloDevTester, InteractionPrompt) oraz napisy w świecie gry (ShopPedestal, WorldObjectLabel, wrogowie).
///
/// JAK DZIAŁA:
/// - Wczytuje raz zasób Resources/GameFontTheme (w Edytorze dodatkowo potrafi wczytać pliki .ttf bezpośrednio z Assets/
///   nawet zanim zasób zostanie wygenerowany).
/// - Metoda ApplyToTextMesh() poprawnie podmienia ZARÓWNO TextMesh.font, JAK I MeshRenderer.sharedMaterial
///   na materiał atlasu czcionki (bez tego Unity rysowałoby zepsute prostokąty!).
/// </summary>
public static class GameFontUtility
{
    private static GameFontTheme _cachedTheme;
    private static bool _themeLoaded;
    private static Font _fallbackFont;

    public static Font GetSemiBold()
    {
        EnsureLoaded();
        if (_cachedTheme != null)
        {
            if (_cachedTheme.semiBoldFont != null) return _cachedTheme.semiBoldFont;
            if (_cachedTheme.mediumFont != null) return _cachedTheme.mediumFont;
            if (_cachedTheme.regularFont != null) return _cachedTheme.regularFont;
            if (_cachedTheme.boldFont != null) return _cachedTheme.boldFont;
        }
        return GetEditorOrFallback("Assets/CormorantUnicase-SemiBold.ttf");
    }

    public static Font GetBold()
    {
        EnsureLoaded();
        if (_cachedTheme != null)
        {
            if (_cachedTheme.boldFont != null) return _cachedTheme.boldFont;
            if (_cachedTheme.semiBoldFont != null) return _cachedTheme.semiBoldFont;
            if (_cachedTheme.regularFont != null) return _cachedTheme.regularFont;
        }
        return GetEditorOrFallback("Assets/CormorantUnicase-Bold.ttf");
    }

    public static Font GetMedium()
    {
        EnsureLoaded();
        if (_cachedTheme != null)
        {
            if (_cachedTheme.mediumFont != null) return _cachedTheme.mediumFont;
            if (_cachedTheme.regularFont != null) return _cachedTheme.regularFont;
            if (_cachedTheme.semiBoldFont != null) return _cachedTheme.semiBoldFont;
        }
        return GetEditorOrFallback("Assets/CormorantUnicase-Medium.ttf");
    }

    public static Font GetRegular()
    {
        EnsureLoaded();
        if (_cachedTheme != null)
        {
            if (_cachedTheme.regularFont != null) return _cachedTheme.regularFont;
            if (_cachedTheme.mediumFont != null) return _cachedTheme.mediumFont;
        }
        return GetEditorOrFallback("Assets/CormorantUnicase-Regular.ttf");
    }

    public static Font GetLight()
    {
        EnsureLoaded();
        if (_cachedTheme != null && _cachedTheme.lightFont != null) return _cachedTheme.lightFont;
        return GetEditorOrFallback("Assets/CormorantUnicase-Light.ttf");
    }

    /// <summary>
    /// Bezpiecznie przypisuje czcionkę Cormorant Unicase do komponentu TextMesh (wraz z poprawnym materiałem atlasu!).
    /// </summary>
    public static void ApplyToTextMesh(TextMesh textMesh, bool useBold = true)
    {
        if (textMesh == null) return;
        Font f = useBold ? GetBold() : GetSemiBold();
        if (f == null) return;

        textMesh.font = f;
        // Ponieważ używamy dedykowanej wagi .ttf (Bold / SemiBold), nie nakładamy sztucznego pogrubienia Unity.
        textMesh.fontStyle = FontStyle.Normal;

        MeshRenderer mr = textMesh.GetComponent<MeshRenderer>();
        if (mr != null && f.material != null)
        {
            int savedOrder = mr.sortingOrder;
            mr.sharedMaterial = f.material;
            mr.sortingOrder = savedOrder;
        }
    }

    public static GameObject GetWispCoinPrefab()
    {
        EnsureLoaded();
        if (_cachedTheme != null && _cachedTheme.wispCoinPrefab != null)
        {
            return _cachedTheme.wispCoinPrefab;
        }
#if UNITY_EDITOR
        return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Progression/WispCoin.prefab");
#else
        return null;
#endif
    }

    public static void InvalidateCache()
    {
        _themeLoaded = false;
        _cachedTheme = null;
    }

    private static void EnsureLoaded()
    {
        if (_themeLoaded) return;
        _themeLoaded = true;
        _cachedTheme = Resources.Load<GameFontTheme>("GameFontTheme");
    }

    private static Font GetEditorOrFallback(string editorAssetPath)
    {
#if UNITY_EDITOR
        Font edFont = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>(editorAssetPath);
        if (edFont != null) return edFont;
#endif
        if (_fallbackFont == null)
        {
            _fallbackFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
        return _fallbackFont;
    }
}
