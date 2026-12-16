using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;

/// <summary>
/// Narzędzie Edytora (BiomeRuleTileBuilder) generujące:
/// 1. Gotowy, w pełni skonfigurowany 'Assets/Tiles/Biome1_RuleTile.asset' (21 reguł autotilingu:
///    cienkie platformy, cienkie filary, pojedyncze bloki, wszystkie 4 narożniki zewnętrzne,
///    krawędzie trawy/ścian/sufitu, wszystkie 4 narożniki wewnętrzne z mchem oraz wypełnienie).
/// 2. Gotową paletę 'Assets/Tiles/Biome1_Palette.prefab' do bezpośredniego użycia w oknie Window -> 2D -> Tile Palette.
/// 3. Jednym kliknięciem konwertuje GroundTilemap w aktywnej scenie na Biome1_RuleTile.
///
/// JAK DZIAŁA:
/// - Wczytuje sprite'y z arkusza 'Assets/Tiles/Biome1_FloorTiles.png' po nazwach Biome1_r{wiersz}_c{kolumna}.
/// - Tworzy reguły RuleTile.TilingRule od najbardziej szczegółowych (1-kafelkowe platformy/filary)
///   po ogólne krawędzie i środek (kolejność w RuleTile ma znaczenie — pierwsza pasująca wygrywa!).
/// - Zapisuje prefab palety zgodny z formatem Unity Tile Palette (Grid + GridPalette sub-asset + Layer1 Tilemap).
///
/// JAK EDYTOWAĆ:
/// - Menu Unity: CatPlatformer -> Create Biome1 RuleTile & Tile Palette.
/// - Menu Unity: CatPlatformer -> Convert Current Scene Tilemap to Biome1 RuleTile.
/// </summary>
public static class BiomeRuleTileBuilder
{
    public const string RuleTileAssetPath = "Assets/Tiles/Biome1_RuleTile.asset";
    public const string PaletteAssetPath = "Assets/Tiles/Biome1_Palette.prefab";
    private const string FloorSheetPath = "Assets/Tiles/Biome1_FloorTiles.png";

    private const int T = RuleTile.TilingRuleOutput.Neighbor.This;
    private const int N = RuleTile.TilingRuleOutput.Neighbor.NotThis;
    private const int A = 0; // Dowolny sąsiad (ignorowany w danej regule)

    [MenuItem("CatPlatformer/Create Biome1 RuleTile & Tile Palette")]
    public static BiomeAutoRuleTile CreateRuleTileAndPalette()
    {
        BiomeAutoRuleTile ruleTile = CreateOrUpdateRuleTile();
        if (ruleTile == null) return null;

        CreateOrUpdateTilePalette(ruleTile);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Selection.activeObject = ruleTile;
        EditorGUIUtility.PingObject(ruleTile);
        Debug.Log($"[BiomeRuleTileBuilder] Utworzono '{RuleTileAssetPath}' ({ruleTile.m_TilingRules.Count} reguł) oraz gotową paletę '{PaletteAssetPath}'!");
        return ruleTile;
    }

    [MenuItem("CatPlatformer/Convert Current Scene Tilemap to Biome1 RuleTile")]
    public static void ConvertActiveSceneTilemapToRuleTile()
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning("[BiomeRuleTileBuilder] Zatrzymaj Play Mode przed konwersją Tilemapy.");
            return;
        }

        BiomeAutoRuleTile ruleTile = AssetDatabase.LoadAssetAtPath<BiomeAutoRuleTile>(RuleTileAssetPath);
        if (ruleTile == null)
        {
            ruleTile = CreateRuleTileAndPalette();
        }
        if (ruleTile == null) return;

        Tilemap tm = FindGroundTilemap();
        if (tm == null)
        {
            Debug.LogWarning("[BiomeRuleTileBuilder] Nie znaleziono GroundTilemap w aktywnej scenie.");
            return;
        }

        ConvertTilemapToRuleTile(tm, ruleTile);
        EditorSceneManager.MarkSceneDirty(tm.gameObject.scene);
        EditorSceneManager.SaveOpenScenes();
        Debug.Log($"[BiomeRuleTileBuilder] Przekonwertowano Tilemapę '{tm.name}' w scenie '{tm.gameObject.scene.name}' na Biome1_RuleTile!");
    }

    public static void ConvertTilemapToRuleTile(Tilemap tm, BiomeAutoRuleTile ruleTile)
    {
        if (tm == null || ruleTile == null) return;

        tm.CompressBounds();
        BoundsInt bounds = tm.cellBounds;
        TileBase[] all = tm.GetTilesBlock(bounds);
        List<Vector3Int> positions = new List<Vector3Int>(all.Length);
        List<TileBase> tiles = new List<TileBase>(all.Length);

        int idx = 0;
        for (int z = bounds.zMin; z < bounds.zMax; z++)
        {
            for (int y = bounds.yMin; y < bounds.yMax; y++)
            {
                for (int x = bounds.xMin; x < bounds.xMax; x++)
                {
                    if (all[idx] != null)
                    {
                        positions.Add(new Vector3Int(x, y, z));
                        tiles.Add(ruleTile);
                    }
                    idx++;
                }
            }
        }

        tm.SetTiles(positions.ToArray(), tiles.ToArray());
        tm.RefreshAllTiles();

        CompositeCollider2D comp = tm.GetComponent<CompositeCollider2D>();
        if (comp != null) comp.GenerateGeometry();

        ShadowCaster2D sc = tm.GetComponent<ShadowCaster2D>();
        if (sc != null)
        {
            sc.enabled = false;
            sc.enabled = true;
        }
    }

    public static BiomeAutoRuleTile CreateOrUpdateRuleTile()
    {
        Dictionary<string, Sprite> sprites = LoadBiome1Sprites();
        if (sprites.Count == 0)
        {
            Debug.LogError($"[BiomeRuleTileBuilder] Nie znaleziono sprite'ów w '{FloorSheetPath}'.");
            return null;
        }

        Sprite Get(string name, string fallback = "Biome1_r1_c1")
        {
            if (sprites.TryGetValue(name, out Sprite sp) && sp != null) return sp;
            if (sprites.TryGetValue(fallback, out Sprite fb)) return fb;
            return null;
        }

        BiomeAutoRuleTile ruleTile = AssetDatabase.LoadAssetAtPath<BiomeAutoRuleTile>(RuleTileAssetPath);
        if (ruleTile == null)
        {
            ruleTile = ScriptableObject.CreateInstance<BiomeAutoRuleTile>();
            AssetDatabase.CreateAsset(ruleTile, RuleTileAssetPath);
        }

        ruleTile.mergeWithAnyTile = true;
        ruleTile.m_DefaultSprite = Get("Biome1_r0_c1"); // Ikona w Tile Palette: czytelny kafelek z zieloną trawą!
        ruleTile.m_DefaultColliderType = Tile.ColliderType.Grid;
        ruleTile.m_TilingRules = new List<RuleTile.TilingRule>();

        // =========================================================================
        // KOLEJNOŚĆ REGUŁ (od najbardziej specyficznych do ogólnych — 1. trafiona wygrywa!)
        // Siatka sąsiadów 3x3:
        //   ul  u  ur
        //    l [X]  r
        //   dl  d  dr
        // T = sąsiad solidny, N = puste powietrze, A = dowolny
        // =========================================================================

        // --- 1. Pojedynczy blok 1x1 ---
        AddRule(ruleTile, Get("Biome1_r3_c6"),
            A, N, A,
            N,    N,
            A, N, A);

        // --- 2. Cienka pozioma platforma (wysokość 1 kafelek: !U && !D) ---
        AddRule(ruleTile, Get("Biome1_r5_c6"), // Lewy koniec cienkiej platformy
            A, N, A,
            N,    T,
            A, N, A);
        AddRule(ruleTile, Get("Biome1_r5_c8"), // Prawy koniec cienkiej platformy
            A, N, A,
            T,    N,
            A, N, A);
        AddRule(ruleTile, Get("Biome1_r5_c7"), // Środek cienkiej platformy
            A, N, A,
            T,    T,
            A, N, A);

        // --- 3. Cienki pionowy filar / ściana (szerokość 1 kafelek: !L && !R) ---
        AddRule(ruleTile, Get("Biome1_r3_c6"), // Górny szczyt filaru (z trawą)
            A, N, A,
            N,    N,
            A, T, A);
        AddRule(ruleTile, Get("Biome1_r4_c6"), // Dolne zakończenie filaru
            A, T, A,
            N,    N,
            A, N, A);
        AddRule(ruleTile, Get("Biome1_r1_c3"), // Środek cienkiego filaru (kamień z obu stron)
            A, T, A,
            N,    N,
            A, T, A);

        // --- 4. Zewnętrzne narożniki (3x3) ---
        AddRule(ruleTile, Get("Biome1_r0_c0"), // Górny-lewy narożnik z trawą
            A, N, A,
            N,    T,
            A, T, A);
        AddRule(ruleTile, Get("Biome1_r0_c2"), // Górny-prawy narożnik z trawą
            A, N, A,
            T,    N,
            A, T, A);
        AddRule(ruleTile, Get("Biome1_r2_c0"), // Dolny-lewy narożnik sufitu
            A, T, A,
            N,    T,
            A, N, A);
        AddRule(ruleTile, Get("Biome1_r2_c2"), // Dolny-prawy narożnik sufitu
            A, T, A,
            T,    N,
            A, N, A);

        // --- 5. Krawędzie zewnętrzne (podłoga z trawą, sufit, ściana lewa/prawa) ---
        AddRule(ruleTile, Get("Biome1_r0_c1"), // Podłoga z zieloną trawą
            A, N, A,
            T,    T,
            A, T, A);
        AddRule(ruleTile, Get("Biome1_r2_c1"), // Kamienny sufit
            A, T, A,
            T,    T,
            A, N, A);
        AddRule(ruleTile, Get("Biome1_r1_c0"), // Lewa krawędź ściany
            A, T, A,
            N,    T,
            A, T, A);
        AddRule(ruleTile, Get("Biome1_r1_c2"), // Prawa krawędź ściany
            A, T, A,
            T,    N,
            A, T, A);

        // --- 6. Narożniki wewnętrzne (wszystkie 4 strony kardynalne pełne, 1 przekątna to powietrze pokoju!) ---
        // Górne narożniki wewnętrzne z płynnym przejściem trawy w ścianę (r3_c4 = góra-lewo, r3_c5 = góra-prawo):
        AddRule(ruleTile, Get("Biome1_r3_c4"), // Powietrze po przekątnej góra-lewo (!UL)
            N, T, A,
            T,    T,
            A, T, A);
        AddRule(ruleTile, Get("Biome1_r3_c5"), // Powietrze po przekątnej góra-prawo (!UR)
            A, T, N,
            T,    T,
            A, T, A);
        // Dolne narożniki wewnętrzne (sufit spotyka ścianę pokoju — r0_c8 / r0_c6):
        AddRule(ruleTile, Get("Biome1_r0_c8"), // Powietrze po przekątnej dół-lewo (!DL)
            A, T, A,
            T,    T,
            N, T, A);
        AddRule(ruleTile, Get("Biome1_r0_c6"), // Powietrze po przekątnej dół-prawo (!DR)
            A, T, A,
            T,    T,
            A, T, N);

        // --- 7. Pełne wypełnienie ciemnym kamieniem (wszyscy 8 sąsiadów pełnych / fallback) ---
        AddRule(ruleTile, Get("Biome1_r1_c1"),
            A, A, A,
            A,    A,
            A, A, A);

        EditorUtility.SetDirty(ruleTile);
        return ruleTile;
    }

    private static void AddRule(BiomeAutoRuleTile ruleTile, Sprite sprite,
        int ul, int u, int ur,
        int l,         int r,
        int dl, int d, int dr)
    {
        RuleTile.TilingRule rule = new RuleTile.TilingRule
        {
            m_Sprites = new[] { sprite },
            m_ColliderType = Tile.ColliderType.Grid,
            m_NeighborPositions = new List<Vector3Int>(),
            m_Neighbors = new List<int>()
        };

        void Put(int dx, int dy, int state)
        {
            if (state == A) return;
            rule.m_NeighborPositions.Add(new Vector3Int(dx, dy, 0));
            rule.m_Neighbors.Add(state);
        }

        Put(-1,  1, ul); Put(0,  1, u); Put(1,  1, ur);
        Put(-1,  0, l);                 Put(1,  0, r);
        Put(-1, -1, dl); Put(0, -1, d); Put(1, -1, dr);

        ruleTile.m_TilingRules.Add(rule);
    }

    /// <summary>
    /// Tworzy gotowy prefab palety Unity Tile Palette (Assets/Tiles/Biome1_Palette.prefab)
    /// z Biome1_RuleTile gotowym do kliknięcia w oknie Window -> 2D -> Tile Palette!
    /// </summary>
    private static void CreateOrUpdateTilePalette(BiomeAutoRuleTile ruleTile)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PaletteAssetPath) != null)
        {
            AssetDatabase.DeleteAsset(PaletteAssetPath);
        }

        GameObject root = new GameObject("Biome1_Palette");
        Grid grid = root.AddComponent<Grid>();
        grid.cellSize = Vector3.one;
        grid.cellLayout = GridLayout.CellLayout.Rectangle;

        GameObject layer = new GameObject("Layer1");
        layer.transform.SetParent(root.transform, false);
        Tilemap tm = layer.AddComponent<Tilemap>();
        TilemapRenderer tmr = layer.AddComponent<TilemapRenderer>();
        tmr.sortingOrder = 0;

        // (0, 0) = główny pędzel Biome1_RuleTile (automatycznie maluje wszystko!)
        tm.SetTile(new Vector3Int(0, 0, 0), ruleTile);

        // (2, 0) i (3, 0) = opcjonalne dekoracyjne stalaktyty na sufity z tego samego tilesetu
        TileBase stal1 = AssetDatabase.LoadAssetAtPath<TileBase>("Assets/Tiles/Biome1/Biome1_r3_c7.asset");
        TileBase stal2 = AssetDatabase.LoadAssetAtPath<TileBase>("Assets/Tiles/Biome1/Biome1_r3_c8.asset");
        if (stal1 != null) tm.SetTile(new Vector3Int(2, 0, 0), stal1);
        if (stal2 != null) tm.SetTile(new Vector3Int(3, 0, 0), stal2);

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PaletteAssetPath);
        Object.DestroyImmediate(root);

        if (prefab != null)
        {
            GridPalette paletteSettings = ScriptableObject.CreateInstance<GridPalette>();
            paletteSettings.name = "Palette Settings";
            paletteSettings.cellSizing = GridPalette.CellSizing.Automatic;
            paletteSettings.transparencySortMode = TransparencySortMode.Default;
            AssetDatabase.AddObjectToAsset(paletteSettings, prefab);
            EditorUtility.SetDirty(prefab);
        }
    }

    private static Dictionary<string, Sprite> LoadBiome1Sprites()
    {
        Dictionary<string, Sprite> dict = new Dictionary<string, Sprite>();
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(FloorSheetPath);
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is Sprite sp)
            {
                dict[sp.name] = sp;
            }
        }
        return dict;
    }

    private static Tilemap FindGroundTilemap()
    {
        Tilemap[] all = Object.FindObjectsByType<Tilemap>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].name == "GroundTilemap") return all[i];
        }
        return all.Length > 0 ? all[0] : null;
    }
}
