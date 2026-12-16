using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// <summary>
/// Generator pustego poziomu bazowego (EmptyLayoutLevelBuilder) odwzorowujący w 100% dostarczony schemat mapy
/// (29 pokoi, wszystkie przejścia otwarte poza 2 zamkniętymi drzwiami czerwonymi, brak przeszkód, platform,
/// przeciwników ani zagadek — czysta baza pod późniejszy Level Design).
///
/// JAK DZIAŁA:
/// - Tworzy nową scenę 'Assets/Scenes/Biome1_EmptyLayout.unity' (nie modyfikuje WorldMap.unity ani SampleScene.unity).
/// - Buduje Tilemapę z kafelków Biomu 1 (Assets/Tiles/Biome1/) z pełnym autotilingiem 9-slice + narożniki wewnętrzne,
///   CompositeCollider2D na warstwie Ground oraz ShadowCaster2D (URP 2D).
/// - W skali 1 kratka schematu = 3 kafelki Unity (ściany działowe 2 kafelki grubości) odtwarza wszystkie 29 pokoi
///   oraz wszystkie 31 otwartych przejść (niebieskie i pomarańczowe) + 2 zamknięte drzwi VerticalDoor (czerwone).
/// - Dodaje wyłącznie podstawową oprawę wizualną i systemową gry: tło paralaksy Normal BG (5 warstw),
///   Global Light 2D, AtmospherePostProcess (Bloom + Winieta), WorldBoundsDarknessMask2D (izolacja poza mapą),
///   DynamicVisibility2D, 29 stref MapRoomZone (Mapa Świata + Fog of War), kamerę CoopCamera, graczy Kuro/Shiro
///   w punkcie Start oraz GameSystemsUI.
///
/// JAK EDYTOWAĆ:
/// - Uruchom w dowolnej chwili z menu Unity: CatPlatformer -> Build Empty Layout Level (Biome1_EmptyLayout).
/// - Jeśli chcesz zmienić proporcje całej mapy, zmień stałą 'Scale' (domyślnie 3 = 1 kratka schematu to 3 kafelki).
/// - Aby dodać lub zmienić kształt pokoju/przejścia, edytuj tablice 'Rooms' oraz 'Passages' poniżej.
/// </summary>
public static class EmptyLayoutLevelBuilder
{
    public const string TargetScenePath = "Assets/Scenes/Biome1_EmptyLayout.unity";

    // Skala: 1 kratka siatki z dostarczonego schematu = 3 kafelki Unity (1x1).
    // Dzięki temu nawet najwęższy korytarz (2 kratki) ma 4 kafelki prześwitu w środku,
    // a ściany między sąsiednimi pokojami mają równe 2 kafelki grubości (trawa + kamień).
    private const int Scale = 3;
    private const int GridWidthDots = 152;
    private const int GridHeightDots = 44;
    private const int OuterShellThickness = 6; // Grubość kamiennej skorupy (6 gładko zespala wszystkie zewnętrzne ściany pięter)
    private const int Pad = 8;                 // Zapas indeksów tablicy siatki
    private const int MapTileW = GridWidthDots * Scale + Pad * 2;
    private const int MapTileH = GridHeightDots * Scale + Pad * 2;

    private struct RoomDef
    {
        public string Id;
        public string Name;
        public int Gx0, Gy0, Gx1, Gy1;
        public MapRoomZone.RoomType RoomType;
        public bool StartDiscovered;
        public bool HasBoss;
        public bool HasShrine;

        public RoomDef(string id, string name, int gx0, int gy0, int gx1, int gy1,
            MapRoomZone.RoomType type = MapRoomZone.RoomType.Biome1_Courtyard,
            bool startDiscovered = false, bool hasBoss = false, bool hasShrine = false)
        {
            Id = id;
            Name = name;
            Gx0 = gx0;
            Gy0 = gy0;
            Gx1 = gx1;
            Gy1 = gy1;
            RoomType = type;
            StartDiscovered = startDiscovered;
            HasBoss = hasBoss;
            HasShrine = hasShrine;
        }

        public int Ix0 => Gx0 * Scale + 1;
        public int Ix1 => Gx1 * Scale - 2;
        public int Iy0 => Gy0 * Scale + 1;
        public int Iy1 => Gy1 * Scale - 2;
    }

    private enum PassageOrientation { VerticalWall, HorizontalFloor }
    private enum PassageKind { BlueOpen, OrangeOpen, RedLockedDoor }

    private struct PassageDef
    {
        public PassageKind Kind;
        public PassageOrientation Orientation;
        public int WallGridCoord; // Współrzędna ściany w kratkach schematu (ściana to WallGridCoord*Scale - 1 .. WallGridCoord*Scale)
        public int TileStart;     // Pierwszy kafelek otworu (Y dla pionowej ściany, X dla poziomej podłogi/sufitu)
        public int TileSpan;      // Rozmiar otworu w kafelkach (domyślnie 4)
        public string DoorName;   // Opcjonalna nazwa dla czerwonych zamkniętych drzwi

        public PassageDef(PassageKind kind, PassageOrientation ori, int wallGrid, int tileStart, int span = 4, string doorName = null)
        {
            Kind = kind;
            Orientation = ori;
            WallGridCoord = wallGrid;
            TileStart = tileStart;
            TileSpan = span;
            DoorName = doorName;
        }
    }

    // 29 pokoi dokładnie 1:1 wg dostarczonego layoutu (5 zamkniętych luk między pokojami pozostaje litą skałą).
    private static readonly RoomDef[] Rooms =
    {
        new RoomDef("R00", "Room00_Start",            0, 10,  26, 16, MapRoomZone.RoomType.Hub, startDiscovered: true),
        new RoomDef("R01", "Room01_StartShaft",       9, 16,  12, 20),
        new RoomDef("R03", "Room02_UpperWestHall",   12, 17,  26, 20),
        new RoomDef("R04", "Room03_WestChamber",     26, 17,  36, 26),
        new RoomDef("R06", "Room04_LowerWest",       26,  5,  36, 12),
        new RoomDef("R07", "Room05_LongTunnel",      26, 14,  52, 16),
        new RoomDef("R08", "Room06_LowerVault",      36,  5,  47,  9),
        new RoomDef("R09", "Room07_UpperBridge",     36, 23,  44, 26),
        new RoomDef("R10", "Room08_MidWestRoom",     44, 20,  52, 26),
        new RoomDef("R11", "Room09_TunnelDrop",      47,  7,  49, 14),
        new RoomDef("R12", "Room10_MidShaft",        52, 14,  56, 23),
        new RoomDef("R13", "Room11_GreatHall",       56, 14,  73, 23),
        new RoomDef("R14", "Room12_UpperGallery",    59, 30,  76, 37),
        new RoomDef("R15", "Room13_SummitShaft",     72, 37,  76, 44),
        new RoomDef("R16", "Room14_CentralShaft",    73, 14,  76, 26),
        new RoomDef("R17", "Room15_EndSanctum",      76, 37,  93, 44, MapRoomZone.RoomType.Biome2_Gate),
        new RoomDef("R18", "Room16_CentralTower",    76, 17,  93, 34),
        new RoomDef("R19", "Room17_LowerCentral",    76, 10,  93, 17),
        new RoomDef("R20", "Room18_BossApproach",    87,  6, 101, 10),
        new RoomDef("R21", "Room19_DoubleJumpHall",  87,  0, 127,  6, MapRoomZone.RoomType.Secret, hasShrine: true),
        new RoomDef("R22", "Room20_UpperEastHall",   93, 28, 110, 34),
        new RoomDef("R24", "Room21_MidEastBridge",   93, 17, 101, 20),
        new RoomDef("R26", "Room22_LowerConnector",  93, 10, 100, 13),
        new RoomDef("R27", "Room23_BossArena",      101,  6, 118, 20, MapRoomZone.RoomType.BossArena, hasBoss: true),
        new RoomDef("R28", "Room24_BossDropShaft",  102, 20, 107, 28),
        new RoomDef("R29", "Room25_EastBridge",     118, 17, 127, 20),
        new RoomDef("R31", "Room26_EastTower",      127,  0, 130, 21),
        new RoomDef("R32", "Room27_FarEastUpper",   130, 13, 139, 16),
        new RoomDef("R33", "Room28_FarEastHall",    130,  4, 152, 13),
    };

    // Wszystkie 33 przejścia ze schematu:
    // - 21 niebieskich (otwarte)
    // - 10 pomarańczowych (pozostawione jako otwarte zgodnie z instrukcją)
    // - 2 czerwone (zablokowane drzwiami VerticalDoor z requireTrigger = true)
    private static readonly PassageDef[] Passages =
    {
        // --- Niebieskie (otwarte) ---
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.HorizontalFloor, 16,  29, 4), // R00 <-> R01
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.VerticalWall,    12,  52, 4), // R01 <-> R03
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.VerticalWall,    26,  31, 4), // R00 <-> R06
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.VerticalWall,    26,  52, 4), // R03 <-> R04
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.VerticalWall,    36,  16, 4), // R06 <-> R08
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.VerticalWall,    36,  70, 4), // R04 <-> R09
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.HorizontalFloor, 14, 142, 4), // R07 <-> R11
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.VerticalWall,    52,  61, 4), // R10 <-> R12
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.VerticalWall,    56,  61, 4), // R12 <-> R13
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.VerticalWall,    73,  43, 4), // R13 <-> R16
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.HorizontalFloor, 37, 220, 4), // R14 <-> R15
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.VerticalWall,    76, 112, 4), // R15 <-> R17
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.VerticalWall,    76,  43, 4), // R16 <-> R19
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.HorizontalFloor,  6, 268, 4), // R20 <-> R21
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.VerticalWall,    93,  31, 4), // R19 <-> R26
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.VerticalWall,    93,  94, 4), // R18 <-> R22
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.VerticalWall,    93,  52, 4), // R18 <-> R24
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.HorizontalFloor, 10, 287, 4), // R26 <-> R20
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.HorizontalFloor, 28, 311, 4), // R22 <-> R28
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.VerticalWall,   118,  52, 4), // R27 <-> R29
        new PassageDef(PassageKind.BlueOpen, PassageOrientation.VerticalWall,   127,   1, 4), // R21 <-> R31

        // --- Pomarańczowe (pozostawione jako dostępne przejścia) ---
        new PassageDef(PassageKind.OrangeOpen, PassageOrientation.VerticalWall,    26, 43, 4), // R00 <-> R07
        new PassageDef(PassageKind.OrangeOpen, PassageOrientation.VerticalWall,    44, 72, 4), // R09 <-> R10
        new PassageDef(PassageKind.OrangeOpen, PassageOrientation.VerticalWall,    76, 73, 4), // R16 <-> R18
        new PassageDef(PassageKind.OrangeOpen, PassageOrientation.VerticalWall,    76, 94, 4), // R14 <-> R18
        new PassageDef(PassageKind.OrangeOpen, PassageOrientation.VerticalWall,   101, 52, 4), // R24 <-> R27
        new PassageDef(PassageKind.OrangeOpen, PassageOrientation.HorizontalFloor, 20, 311, 4), // R28 <-> R27
        new PassageDef(PassageKind.OrangeOpen, PassageOrientation.VerticalWall,   127, 52, 4), // R29 <-> R31
        new PassageDef(PassageKind.OrangeOpen, PassageOrientation.VerticalWall,   130, 25, 4), // R31 <-> R33
        new PassageDef(PassageKind.OrangeOpen, PassageOrientation.VerticalWall,   130, 40, 4), // R31 <-> R32
        new PassageDef(PassageKind.OrangeOpen, PassageOrientation.HorizontalFloor, 13, 409, 4), // R32 <-> R33

        // --- Czerwone (drzwi zamknięte!) ---
        new PassageDef(PassageKind.RedLockedDoor, PassageOrientation.VerticalWall,   0, 31, 4, "Door_Start_WestLocked"),
        new PassageDef(PassageKind.RedLockedDoor, PassageOrientation.VerticalWall, 101, 19, 4, "Door_BossApproach_Locked"),
    };

    private struct Biome1Tiles
    {
        public TileBase TopLeft, TopMid, TopRight;
        public TileBase MidLeft, SolidFill, MidRight;
        public TileBase BotLeft, BotMid, BotRight;
        public TileBase ThinHorizMid, ThinVertMid, ThinTopSingle;
        public TileBase InnerDR, InnerDL, InnerUR, InnerUL;
    }

    [MenuItem("CatPlatformer/Build Empty Layout Level (Biome1_EmptyLayout)")]
    public static void BuildEmptyLayoutScene()
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning("[EmptyLayoutLevelBuilder] Zatrzymaj Play Mode przed wygenerowaniem nowego poziomu.");
            return;
        }

        // Tworzymy całkiem nową, pustą scenę — istniejące sceny (WorldMap, SampleScene) zostają nietknięte.
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        Material litMat = FindSpriteLitMaterial();
        int groundLayer = LayerMask.NameToLayer("Ground");
        if (groundLayer < 0) groundLayer = 0;

        // 1. Siata kafelkowa (kształt 29 pokoi + otwarte przejścia + wycięcia na 2 czerwone drzwi)
        bool[,] carvedAir = BuildCarvedAirMask();
        bool[,] solidTiles = BuildSolidShellMask(carvedAir);

        GameObject worldGeoRoot = new GameObject("--- WORLD GEOMETRY ---");
        Tilemap groundTilemap = BuildGroundTilemap(worldGeoRoot.transform, solidTiles, litMat, groundLayer);

        // 2. Zamknięte drzwi (WYŁĄCZNIE 2 czerwone przejścia ze schematu)
        GameObject doorsRoot = new GameObject("--- LOCKED DOORS (RED) ---");
        PlaceRedLockedDoors(doorsRoot.transform, litMat, groundLayer);

        // 3. Podstawowe tło paralaksy (Normal BG — 5 warstw) pokrywające cały obszar mapy (także w Split-Screenie!)
        GameObject bgRoot = new GameObject("--- BACKGROUND (PARALLAX) ---");
        BuildParallaxBackground(bgRoot.transform, litMat);

        // 4. Strefy mapy Świata / Fog of War (wszystkie 29 pokoi 1:1 ze schematem!)
        GameObject zonesRoot = new GameObject("--- WORLD MAP ZONES (FOG OF WAR) ---");
        BuildMapRoomZones(zonesRoot.transform);

        // 5. Podstawowe światło, Post-Processing, Maska Granic Świata i Dynamiczna Widoczność
        Physics2D.SyncTransforms();
        GameObject lightRoot = new GameObject("--- LIGHTING & ATMOSPHERE ---");
        BuildBaseLightingAndMasks(lightRoot.transform);

        // 6. Core: Gracze Kuro & Shiro na punkcie Start, Kamera Co-op i GameSystemsUI
        GameObject coreRoot = new GameObject("--- CORE ---");
        BuildCoreObjects(coreRoot.transform);

        // 7. Czysto edytorskie znaczniki (niewidoczne w grze) wskazujące Start, Double Jump, Boss Fight i Koniec
        GameObject markersRoot = new GameObject("--- BLUEPRINT MARKERS (EDITOR ONLY) ---");
        BuildBlueprintMarkers(markersRoot.transform);

        // Wymuszamy odświeżenie kolidera kompozytowego i cieni 2D przed zapisem sceny
        CompositeCollider2D compCol = groundTilemap.GetComponent<CompositeCollider2D>();
        if (compCol != null) compCol.GenerateGeometry();

        ShadowCaster2D sc = groundTilemap.GetComponent<ShadowCaster2D>();
        if (sc != null) ConfigureShadowCasterFromCollider(sc, compCol);

        // Zapisujemy nową scenę
        if (!AssetDatabase.IsValidFolder("Assets/Scenes"))
        {
            AssetDatabase.CreateFolder("Assets", "Scenes");
        }

        bool saved = EditorSceneManager.SaveScene(scene, TargetScenePath);
        EnsureSceneInBuildSettings(TargetScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[EmptyLayoutLevelBuilder] Wygenerowano nowy pusty poziom '{TargetScenePath}' (saved={saved}): " +
                  $"{Rooms.Length} pokoi, 31 otwartych przejść, 2 zamknięte drzwi (czerwone), skala 1 kratka = {Scale} kafelki.");
    }

    private static bool[,] BuildCarvedAirMask()
    {
        bool[,] air = new bool[MapTileW, MapTileH];

        // Wyrzeźbienie wnętrz wszystkich 29 pokoi
        for (int i = 0; i < Rooms.Length; i++)
        {
            RoomDef r = Rooms[i];
            CarveRect(air, r.Ix0, r.Iy0, r.Ix1, r.Iy1);
        }

        // Wyrzeźbienie wszystkich 33 przejść (otwarte niebieskie + pomarańczowe + wnęki pod 2 czerwone drzwi)
        for (int i = 0; i < Passages.Length; i++)
        {
            PassageDef p = Passages[i];
            if (p.Orientation == PassageOrientation.VerticalWall)
            {
                if (p.WallGridCoord == 0)
                {
                    // Zewnętrzna zachodnia brama w pokoju Start (wnęka o głębokości 1 kafelka przy lewej ścianie)
                    CarveRect(air, 0, p.TileStart, 0, p.TileStart + p.TileSpan - 1);
                }
                else
                {
                    int wx0 = p.WallGridCoord * Scale - 1;
                    int wx1 = p.WallGridCoord * Scale;
                    CarveRect(air, wx0, p.TileStart, wx1, p.TileStart + p.TileSpan - 1);
                }
            }
            else
            {
                int wy0 = p.WallGridCoord * Scale - 1;
                int wy1 = p.WallGridCoord * Scale;
                CarveRect(air, p.TileStart, wy0, p.TileStart + p.TileSpan - 1, wy1);
            }
        }

        return air;
    }

    /// <summary>
    /// Buduje zwartą, zoptymalizowaną siatkę kafelków litych:
    /// 1. Otacza każdy wyrzeźbiony pokój/przejście solidną kamienną skorupą o grubości OuterShellThickness (4 kafelki).
    /// 2. Wypełnia w całości 5 zamkniętych kieszeni między pokojami (by w Scene View nie było „dziur" w skale).
    /// </summary>
    private static bool[,] BuildSolidShellMask(bool[,] air)
    {
        bool[,] solid = new bool[MapTileW, MapTileH];

        // 1. Skorupa wokół każdej komórki powietrza (odległość Czebyszewa <= OuterShellThickness)
        for (int y = 0; y < MapTileH; y++)
        {
            for (int x = 0; x < MapTileW; x++)
            {
                if (!air[x, y]) continue;
                int xMin = Mathf.Max(0, x - OuterShellThickness);
                int xMax = Mathf.Min(MapTileW - 1, x + OuterShellThickness);
                int yMin = Mathf.Max(0, y - OuterShellThickness);
                int yMax = Mathf.Min(MapTileH - 1, y + OuterShellThickness);
                for (int ny = yMin; ny <= yMax; ny++)
                {
                    for (int nx = xMin; nx <= xMax; nx++)
                    {
                        if (!air[nx, ny]) solid[nx, ny] = true;
                    }
                }
            }
        }

        // 2. Flood-fill z zewnętrznej krawędzi (0,0), aby wykryć zamknięte kieszenie między pokojami i wypełnić je skałą
        bool[,] exterior = new bool[MapTileW, MapTileH];
        Queue<Vector2Int> q = new Queue<Vector2Int>();
        for (int x = 0; x < MapTileW; x++)
        {
            TryEnqueueExterior(x, 0, air, solid, exterior, q);
            TryEnqueueExterior(x, MapTileH - 1, air, solid, exterior, q);
        }
        for (int y = 0; y < MapTileH; y++)
        {
            TryEnqueueExterior(0, y, air, solid, exterior, q);
            TryEnqueueExterior(MapTileW - 1, y, air, solid, exterior, q);
        }

        while (q.Count > 0)
        {
            Vector2Int c = q.Dequeue();
            TryEnqueueExterior(c.x + 1, c.y, air, solid, exterior, q);
            TryEnqueueExterior(c.x - 1, c.y, air, solid, exterior, q);
            TryEnqueueExterior(c.x, c.y + 1, air, solid, exterior, q);
            TryEnqueueExterior(c.x, c.y - 1, air, solid, exterior, q);
        }

        for (int y = 0; y < MapTileH; y++)
        {
            for (int x = 0; x < MapTileW; x++)
            {
                if (!air[x, y] && !exterior[x, y])
                {
                    solid[x, y] = true;
                }
            }
        }

        return solid;
    }

    private static void TryEnqueueExterior(int x, int y, bool[,] air, bool[,] solid, bool[,] exterior, Queue<Vector2Int> q)
    {
        if (x < 0 || x >= MapTileW || y < 0 || y >= MapTileH) return;
        if (exterior[x, y] || air[x, y] || solid[x, y]) return;
        exterior[x, y] = true;
        q.Enqueue(new Vector2Int(x, y));
    }

    private static void CarveRect(bool[,] air, int tx0, int ty0, int tx1, int ty1)
    {
        for (int y = ty0; y <= ty1; y++)
        {
            int gy = y + Pad;
            if (gy < 0 || gy >= MapTileH) continue;
            for (int x = tx0; x <= tx1; x++)
            {
                int gx = x + Pad;
                if (gx < 0 || gx >= MapTileW) continue;
                air[gx, gy] = true;
            }
        }
    }

    private static Tilemap BuildGroundTilemap(Transform parent, bool[,] solid, Material litMat, int groundLayer)
    {
        GameObject gridGo = new GameObject("WorldGrid");
        gridGo.transform.SetParent(parent, false);
        Grid grid = gridGo.AddComponent<Grid>();
        grid.cellSize = Vector3.one;

        GameObject tmGo = new GameObject("GroundTilemap");
        tmGo.transform.SetParent(gridGo.transform, false);
        tmGo.layer = groundLayer;
        tmGo.tag = "Ground";

        Tilemap tm = tmGo.AddComponent<Tilemap>();
        TilemapRenderer tmr = tmGo.AddComponent<TilemapRenderer>();
        tmr.sortingOrder = 0;
        if (litMat != null) tmr.sharedMaterial = litMat;

        Rigidbody2D rb = tmGo.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Static;

        TilemapCollider2D tmCol = tmGo.AddComponent<TilemapCollider2D>();
        tmCol.compositeOperation = Collider2D.CompositeOperation.Merge;

        CompositeCollider2D compCol = tmGo.AddComponent<CompositeCollider2D>();
        compCol.geometryType = CompositeCollider2D.GeometryType.Polygons;
        compCol.generationType = CompositeCollider2D.GenerationType.Synchronous;

        ShadowCaster2D sc = tmGo.AddComponent<ShadowCaster2D>();

        BiomeAutoRuleTile ruleTile = AssetDatabase.LoadAssetAtPath<BiomeAutoRuleTile>(BiomeRuleTileBuilder.RuleTileAssetPath);
        if (ruleTile == null)
        {
            ruleTile = BiomeRuleTileBuilder.CreateRuleTileAndPalette();
        }

        Biome1Tiles tiles = ruleTile == null ? LoadBiome1Tiles() : default;
        List<Vector3Int> positions = new List<Vector3Int>(16000);
        List<TileBase> tileList = new List<TileBase>(16000);

        for (int gy = 0; gy < MapTileH; gy++)
        {
            for (int gx = 0; gx < MapTileW; gx++)
            {
                if (!solid[gx, gy]) continue;
                TileBase chosen = ruleTile != null ? (TileBase)ruleTile : PickAutoTile(solid, gx, gy, tiles);
                if (chosen == null) continue;
                positions.Add(new Vector3Int(gx - Pad, gy - Pad, 0));
                tileList.Add(chosen);
            }
        }

        tm.SetTiles(positions.ToArray(), tileList.ToArray());
        tm.RefreshAllTiles();
        tm.CompressBounds();
        ConfigureShadowCasterFromCollider(sc, compCol);
        return tm;
    }

    private static Biome1Tiles LoadBiome1Tiles()
    {
        TileBase Load(string name) => AssetDatabase.LoadAssetAtPath<TileBase>($"Assets/Tiles/Biome1/{name}.asset");

        TileBase solidFill = Load("Biome1_r1_c1");
        TileBase LoadOrFill(string name) => Load(name) ?? solidFill;

        return new Biome1Tiles
        {
            TopLeft = LoadOrFill("Biome1_r0_c0"),
            TopMid = LoadOrFill("Biome1_r0_c1"),
            TopRight = LoadOrFill("Biome1_r0_c2"),
            MidLeft = LoadOrFill("Biome1_r1_c0"),
            SolidFill = solidFill,
            MidRight = LoadOrFill("Biome1_r1_c2"),
            BotLeft = LoadOrFill("Biome1_r2_c0"),
            BotMid = LoadOrFill("Biome1_r2_c1"),
            BotRight = LoadOrFill("Biome1_r2_c2"),
            ThinHorizMid = LoadOrFill("Biome1_r5_c7"),
            ThinVertMid = LoadOrFill("Biome1_r4_c6"),
            ThinTopSingle = LoadOrFill("Biome1_r3_c6"),
            InnerDR = LoadOrFill("Biome1_r0_c6"),
            InnerDL = LoadOrFill("Biome1_r0_c8"),
            InnerUR = LoadOrFill("Biome1_r2_c6"),
            InnerUL = LoadOrFill("Biome1_r2_c8"),
        };
    }

    private static bool IsSolidAt(bool[,] solid, int gx, int gy)
    {
        if (gx < 0 || gx >= MapTileW || gy < 0 || gy >= MapTileH) return false;
        return solid[gx, gy];
    }

    /// <summary>
    /// Dobiera kafelki Biomu 1 (trawiasta podłoga, kamienny sufit, ściany boczne i gładkie narożniki wewnętrzne).
    /// </summary>
    private static TileBase PickAutoTile(bool[,] solid, int x, int y, Biome1Tiles t)
    {
        bool u = IsSolidAt(solid, x, y + 1);
        bool d = IsSolidAt(solid, x, y - 1);
        bool l = IsSolidAt(solid, x - 1, y);
        bool r = IsSolidAt(solid, x + 1, y);

        if (!u)
        {
            if (!l && !r) return t.ThinTopSingle;
            if (!l) return t.TopLeft;
            if (!r) return t.TopRight;
            if (!d) return t.ThinHorizMid;
            return t.TopMid;
        }

        if (!d)
        {
            if (!l) return t.BotLeft;
            if (!r) return t.BotRight;
            return t.BotMid;
        }

        if (!l && !r) return t.ThinVertMid;
        if (!l) return t.MidLeft;
        if (!r) return t.MidRight;

        // Wszystkie 4 kierunki kardynalne lite — sprawdzamy narożniki wewnętrzne (pokój spotyka narożnik ściany)
        bool ul = IsSolidAt(solid, x - 1, y + 1);
        bool ur = IsSolidAt(solid, x + 1, y + 1);
        bool dl = IsSolidAt(solid, x - 1, y - 1);
        bool dr = IsSolidAt(solid, x + 1, y - 1);

        if (!dr) return t.InnerDR;
        if (!dl) return t.InnerDL;
        if (!ur) return t.InnerUR;
        if (!ul) return t.InnerUL;

        return t.SolidFill;
    }

    /// <summary>
    /// Stawia WYŁĄCZNIE 2 czerwone zamknięte drzwi (VerticalDoor) dokładnie w miejscach z layoutu:
    /// 1. Zachodnie drzwi pokoju startowego (R00).
    /// 2. Drzwi między korytarzem podejścia (R20) a Areną Bossa (R27).
    /// </summary>
    private static void PlaceRedLockedDoors(Transform parent, Material litMat, int groundLayer)
    {
        GameObject doorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Mechanisms/VerticalDoor.prefab");

        for (int i = 0; i < Passages.Length; i++)
        {
            PassageDef p = Passages[i];
            if (p.Kind != PassageKind.RedLockedDoor) continue;

            GameObject go;
            if (doorPrefab != null)
            {
                go = (GameObject)PrefabUtility.InstantiatePrefab(doorPrefab);
            }
            else
            {
                go = new GameObject(p.DoorName ?? "LockedDoor");
                go.AddComponent<SpriteRenderer>();
                go.AddComponent<BoxCollider2D>();
                Rigidbody2D rb = go.AddComponent<Rigidbody2D>();
                rb.bodyType = RigidbodyType2D.Kinematic;
                go.AddComponent<VerticalDoor>();
            }

            go.name = p.DoorName ?? $"LockedDoor_{i}";
            go.transform.SetParent(parent, false);
            go.layer = groundLayer;

            float worldCenterY = p.TileStart + p.TileSpan * 0.5f;
            float worldCenterX = p.WallGridCoord == 0 ? 0.5f : p.WallGridCoord * Scale;
            float targetWidth = p.WallGridCoord == 0 ? 1.0f : 1.6f;
            float targetHeight = p.TileSpan;

            go.transform.position = new Vector3(worldCenterX, worldCenterY, 0f);

            SpriteRenderer sr = go.GetComponent<SpriteRenderer>();
            Vector2 baseSpriteSize = (sr != null && sr.sprite != null) ? (Vector2)sr.sprite.bounds.size : Vector2.one;
            float sx = baseSpriteSize.x > 0.001f ? targetWidth / baseSpriteSize.x : targetWidth;
            float sy = baseSpriteSize.y > 0.001f ? targetHeight / baseSpriteSize.y : targetHeight;
            go.transform.localScale = new Vector3(sx, sy, 1f);

            VerticalDoor door = go.GetComponent<VerticalDoor>();
            if (door != null)
            {
                SerializedObject so = new SerializedObject(door);
                so.FindProperty("requireTrigger").boolValue = true;
                so.FindProperty("startOpen").boolValue = false;
                so.FindProperty("openOffset").vector2Value = new Vector2(0f, targetHeight + 0.25f);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            if (sr != null)
            {
                sr.color = new Color(0.76f, 0.22f, 0.22f, 1f);
                sr.sortingOrder = 4;
                if (litMat != null) sr.sharedMaterial = litMat;
            }

            ShadowCaster2D sc = go.GetComponent<ShadowCaster2D>();
            if (sc == null) sc = go.AddComponent<ShadowCaster2D>();
            ConfigureShadowCasterFromCollider(sc, go.GetComponent<Collider2D>());
        }
    }

    /// <summary>
    /// Tworzy płynne, 5-warstwowe tło paralaksy Biomu 1 (Normal BG) z bezszwowym przedłużeniem nieba (góra)
    /// oraz głębi lasu/podziemi (dół) poruszającymi się synchronicznie z warstwami — ZERO poziomych szwów
    /// od najniższej sali (Y=0) po sam szczyt (Y=132), także w pełnym Split-Screenie!
    /// </summary>
    private static void BuildParallaxBackground(Transform parent, Material litMat)
    {
        const string bgDir = "Assets/2D_Assets/Enviro/GandalfHardcore FREE Platformer Assets/GandalfHardcore Background layers/Normal BG";

        // 5 warstw Normal BG (Layer 5 = najdalsze niebo, Layer 1 = najbliższa sylwetka lasu)
        float[] parallaxX = { 0.14f, 0.28f, 0.44f, 0.62f, 0.80f };
        float[] parallaxY = { 0.12f, 0.20f, 0.28f, 0.36f, 0.44f };
        int[] sortOrders = { -16, -17, -18, -19, -20 };
        Color bgTint = new Color(0.82f, 0.88f, 0.85f, 1f);

        // Dokładne kolory krawędzi Normal BG (po przemnożeniu przez bgTint = 100% bezszwowe przejście!)
        Color layer5TopSkyColor = new Color(128f / 255f * bgTint.r, 194f / 255f * bgTint.g, 206f / 255f * bgTint.b, 1f);
        Color layer1BottomForestColor = new Color(54f / 255f * bgTint.r, 66f / 255f * bgTint.g, 42f / 255f * bgTint.b, 1f);
        Sprite sq = FindSquareSprite();

        // 0. Jednolity panel awaryjny bardzo daleko w tle (gdyby kamera wyszła daleko poza krawędź)
        GameObject skyBacking = new GameObject("BG_SkyBackdrop");
        skyBacking.transform.SetParent(parent, false);
        skyBacking.transform.position = new Vector3(GridWidthDots * Scale * 0.5f, GridHeightDots * Scale * 0.5f, 0f);
        skyBacking.transform.localScale = new Vector3(GridWidthDots * Scale + 400f, GridHeightDots * Scale + 300f, 1f);
        SpriteRenderer backingSr = skyBacking.AddComponent<SpriteRenderer>();
        backingSr.sprite = sq;
        backingSr.color = layer5TopSkyColor;
        backingSr.sortingOrder = -25;
        if (litMat != null) backingSr.sharedMaterial = litMat;

        // Jedna spójna panorama lasu/gór w dużej skali (20 => 204.8 jednostek szerokości na segment).
        // WSZYSTKIE 5 warstw wyrównujemy dokładnie po DOLNEJ krawędzi (horizonBottomY = 40), ponieważ
        // sprite'y Layer 1..4 są przycięte u góry przez importera Unity (różne bounds.extents.y).
        // Dzięki temu warstwy lasu, gór i nieba leżą dokładnie w oryginalnej kompozycji artysty,
        // a przedłużenia nieba (góra) i głębi lasu (dół) stykają się bezszwowo bez żadnej szczeliny!
        const float tileScale = 20f;
        const float tileWidthWorld = 10.24f * tileScale;  // 204.8
        const float horizonBottomY = 40f;
        const int horizTiles = 4;                         // 819.2 jednostek szerokości (pokrywa całą mapę z ogromnym zapasem!)
        const float firstTileX = -70f;
        float totalStripWidth = horizTiles * tileWidthWorld;
        float stripCenterX = firstTileX + (horizTiles - 1) * tileWidthWorld * 0.5f;

        for (int layerIdx = 5; layerIdx >= 1; layerIdx--)
        {
            string spritePath = $"{bgDir}/GandalfHardcore Background layers_layer {layerIdx}.png";
            Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
            if (sp == null)
            {
                Debug.LogWarning($"[EmptyLayoutLevelBuilder] Nie znaleziono sprite'a tła: {spritePath}");
                continue;
            }

            float scaledHalfH = sp.bounds.extents.y * tileScale;
            float layerCenterY = horizonBottomY + scaledHalfH;
            float layerTopY = horizonBottomY + scaledHalfH * 2f;

            // Grupa warstwy z jednym wspólnym ParallaxBackground2D — wszystkie kafelki i przedłużenia
            // tej warstwy ruszają się w 100% synchronicznie (zero szczelin ani rozjazdów!).
            GameObject layerGroup = new GameObject($"BG_Layer{layerIdx}");
            layerGroup.transform.SetParent(parent, false);
            layerGroup.transform.position = new Vector3(stripCenterX, layerCenterY, 0f);

            ParallaxBackground2D p = layerGroup.AddComponent<ParallaxBackground2D>();
            SerializedObject pSo = new SerializedObject(p);
            pSo.FindProperty("parallaxFactorX").floatValue = parallaxX[layerIdx - 1];
            pSo.FindProperty("parallaxFactorY").floatValue = parallaxY[layerIdx - 1];
            pSo.ApplyModifiedPropertiesWithoutUndo();

            for (int col = 0; col < horizTiles; col++)
            {
                float worldX = firstTileX + col * tileWidthWorld;

                GameObject tileGo = new GameObject($"BG_Layer{layerIdx}_{col}");
                tileGo.transform.SetParent(layerGroup.transform, false);
                tileGo.transform.position = new Vector3(worldX, layerCenterY, 0f);
                tileGo.transform.localScale = new Vector3(tileScale, tileScale, 1f);

                SpriteRenderer sr = tileGo.AddComponent<SpriteRenderer>();
                sr.sprite = sp;
                sr.color = bgTint;
                sr.sortingOrder = sortOrders[layerIdx - 1];
                if (litMat != null) sr.sharedMaterial = litMat;
            }

            // Bezszwowe przedłużenie nieba nad Layer 5 (zachodzi 1 jednostkę na górę Layer 5)
            if (layerIdx == 5)
            {
                const float extH = 180f;
                GameObject skyExt = new GameObject("BG_Layer5_SkyExtension");
                skyExt.transform.SetParent(layerGroup.transform, false);
                skyExt.transform.position = new Vector3(stripCenterX, layerTopY + extH * 0.5f - 1.0f, 0f);
                skyExt.transform.localScale = new Vector3(totalStripWidth + 120f, extH, 1f);
                SpriteRenderer extSr = skyExt.AddComponent<SpriteRenderer>();
                extSr.sprite = sq;
                extSr.color = layer5TopSkyColor;
                extSr.sortingOrder = sortOrders[4];
                if (litMat != null) extSr.sharedMaterial = litMat;
            }

            // Bezszwowe przedłużenie głębokiego lasu/podziemi pod Layer 1 (zachodzi 1 jednostkę na dół Layer 1)
            if (layerIdx == 1)
            {
                const float extH = 180f;
                GameObject groundExt = new GameObject("BG_Layer1_ForestDepthExtension");
                groundExt.transform.SetParent(layerGroup.transform, false);
                groundExt.transform.position = new Vector3(stripCenterX, horizonBottomY - extH * 0.5f + 1.0f, 0f);
                groundExt.transform.localScale = new Vector3(totalStripWidth + 120f, extH, 1f);
                SpriteRenderer extSr = groundExt.AddComponent<SpriteRenderer>();
                extSr.sprite = sq;
                extSr.color = layer1BottomForestColor;
                extSr.sortingOrder = sortOrders[0];
                if (litMat != null) extSr.sharedMaterial = litMat;
            }
        }
    }

    private static void BuildMapRoomZones(Transform parent)
    {
        GameObject roomPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Core/MapRoomZone.prefab");

        for (int i = 0; i < Rooms.Length; i++)
        {
            RoomDef r = Rooms[i];
            GameObject go = roomPrefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(roomPrefab)
                : new GameObject(r.Name);

            go.name = r.Name;
            go.transform.SetParent(parent, false);

            float minX = r.Gx0 * Scale;
            float maxX = r.Gx1 * Scale;
            float minY = r.Gy0 * Scale;
            float maxY = r.Gy1 * Scale;

            go.transform.position = new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, 0f);

            BoxCollider2D col = go.GetComponent<BoxCollider2D>();
            if (col == null) col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(maxX - minX, maxY - minY);

            MapRoomZone zone = go.GetComponent<MapRoomZone>();
            if (zone == null) zone = go.AddComponent<MapRoomZone>();

            SerializedObject so = new SerializedObject(zone);
            so.FindProperty("roomType").enumValueIndex = (int)r.RoomType;
            so.FindProperty("startDiscovered").boolValue = r.StartDiscovered;
            so.FindProperty("hasCheckpoint").boolValue = false;
            so.FindProperty("hasShrine").boolValue = r.HasShrine;
            so.FindProperty("hasShopAlcove").boolValue = false;
            so.FindProperty("hasBoss").boolValue = r.HasBoss;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    private static void BuildBaseLightingAndMasks(Transform parent)
    {
        // 1. Bazowe światło dzienne Global Light 2D
        GameObject glGo = new GameObject("Global Light 2D");
        glGo.transform.SetParent(parent, false);
        Light2D gl = glGo.AddComponent<Light2D>();
        gl.lightType = Light2D.LightType.Global;
        gl.color = new Color(1.0f, 0.99f, 0.94f, 1f);
        gl.intensity = 0.96f;

        // 2. Post-Processing (subtelny URP Bloom + lekka kinowa winieta)
        GameObject ppPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Core/AtmospherePostProcess.prefab");
        if (ppPrefab != null)
        {
            GameObject ppGo = (GameObject)PrefabUtility.InstantiatePrefab(ppPrefab);
            ppGo.transform.SetParent(parent, false);
        }

        // 3. Maska Granic Świata (automatycznie wycina wszystkie 29 MapRoomZone i izoluje pustkę poza mapą!)
        GameObject wbPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Atmosphere/WorldBoundsDarknessMask2D.prefab");
        if (wbPrefab != null)
        {
            GameObject wbGo = (GameObject)PrefabUtility.InstantiatePrefab(wbPrefab);
            wbGo.name = "WorldBoundsDarknessMask2D";
            wbGo.transform.SetParent(parent, false);

            WorldBoundsDarknessMask2D wb = wbGo.GetComponent<WorldBoundsDarknessMask2D>();
            if (wb != null)
            {
                SerializedObject so = new SerializedObject(wb);
                so.FindProperty("useMapRoomZones").boolValue = true;
                so.FindProperty("wallPadding").floatValue = 1.25f;
                so.FindProperty("edgeFeather").floatValue = 0.75f;
                so.FindProperty("outerWorldMargin").floatValue = 120f;
                so.ApplyModifiedPropertiesWithoutUndo();
                wb.RefreshPlayableBounds(forceImmediate: true);
            }
        }

        // 4. Dynamiczna widoczność linii wzroku (subtelnie przyciemnia pokoje za ścianami, wyłączona w Scene View Edytora)
        GameObject dvPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Atmosphere/DynamicVisibility2D.prefab");
        if (dvPrefab != null)
        {
            GameObject dvGo = (GameObject)PrefabUtility.InstantiatePrefab(dvPrefab);
            dvGo.name = "DynamicVisibility2D";
            dvGo.transform.SetParent(parent, false);
        }

        // 5. Bazowa słoneczna strefa oświetlenia dla całej mapy (wyłącza latarki kotów na starcie; gotowa do rozbicia per pokój)
        GameObject lzPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Core/LightingZone2D.prefab");
        if (lzPrefab != null)
        {
            GameObject lzGo = (GameObject)PrefabUtility.InstantiatePrefab(lzPrefab);
            lzGo.name = "Lighting_BaseDaylight";
            lzGo.transform.SetParent(parent, false);
            lzGo.transform.position = new Vector3(GridWidthDots * Scale * 0.5f, GridHeightDots * Scale * 0.5f, 0f);

            BoxCollider2D col = lzGo.GetComponent<BoxCollider2D>();
            if (col != null)
            {
                col.isTrigger = true;
                col.size = new Vector2(GridWidthDots * Scale + 16f, GridHeightDots * Scale + 16f);
            }

            LightingZone2D zone = lzGo.GetComponent<LightingZone2D>();
            if (zone != null)
            {
                SerializedObject so = new SerializedObject(zone);
                so.FindProperty("ambientColor").colorValue = new Color(1.0f, 0.99f, 0.94f, 1f);
                so.FindProperty("ambientIntensity").floatValue = 0.96f;
                so.FindProperty("playerLightMode").enumValueIndex = (int)LightingZone2D.PlayerLightBehavior.ForceOff;
                so.FindProperty("vignetteIntensity").floatValue = 0.14f;
                so.FindProperty("priority").intValue = 0;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }

    private static void BuildCoreObjects(Transform parent)
    {
        // Pozycja Start ze schematu: żółta kropka w R00 (gx ≈ 3.5, podłoga R00 to Y = 31.0)
        Vector3 p1Spawn = new Vector3(10.2f, 31.5f, 0f);
        Vector3 p2Spawn = new Vector3(12.2f, 31.5f, 0f);

        GameObject p1Prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Core/Player1_Kuro.prefab");
        GameObject p2Prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Core/Player2_Shiro.prefab");
        GameObject camPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Core/CoopCamera.prefab");
        GameObject uiPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Core/GameSystemsUI.prefab");

        Transform p1Tr = null;
        Transform p2Tr = null;

        if (p1Prefab != null)
        {
            GameObject p1 = (GameObject)PrefabUtility.InstantiatePrefab(p1Prefab);
            p1.name = "Player1_Kuro";
            p1.transform.SetParent(parent, false);
            p1.transform.position = p1Spawn;
            p1Tr = p1.transform;
        }

        if (p2Prefab != null)
        {
            GameObject p2 = (GameObject)PrefabUtility.InstantiatePrefab(p2Prefab);
            p2.name = "Player2_Shiro";
            p2.transform.SetParent(parent, false);
            p2.transform.position = p2Spawn;
            p2Tr = p2.transform;
        }

        if (camPrefab != null)
        {
            GameObject camGo = (GameObject)PrefabUtility.InstantiatePrefab(camPrefab);
            camGo.name = "CoopCamera";
            camGo.transform.SetParent(parent, false);
            camGo.transform.position = new Vector3(11.2f, 35.0f, -10f);

            UniversalAdditionalCameraData uacd = camGo.GetComponent<UniversalAdditionalCameraData>();
            if (uacd == null) uacd = camGo.AddComponent<UniversalAdditionalCameraData>();
            uacd.renderPostProcessing = true;

            CoopSplitScreenCamera split = camGo.GetComponent<CoopSplitScreenCamera>();
            if (split != null)
            {
                SerializedObject so = new SerializedObject(split);
                so.FindProperty("player1").objectReferenceValue = p1Tr;
                so.FindProperty("player2").objectReferenceValue = p2Tr;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        if (uiPrefab != null)
        {
            GameObject uiGo = (GameObject)PrefabUtility.InstantiatePrefab(uiPrefab);
            uiGo.name = "GameSystemsUI";
            uiGo.transform.SetParent(parent, false);
        }
    }

    private static void BuildBlueprintMarkers(Transform parent)
    {
        // Dokładne punkty orientacyjne z legendy schematu (widoczne tylko jako Gizmo w Scene View, 0 koliderów)
        CreateMarker("Marker_Start",      new Vector3(11.0f,  32.5f, 0f), BlueprintMarkerGizmo.MarkerKind.Start,      parent);
        CreateMarker("Marker_DoubleJump", new Vector3(325.5f,  7.5f, 0f), BlueprintMarkerGizmo.MarkerKind.DoubleJump, parent);
        CreateMarker("Marker_BossFight",  new Vector3(330.0f, 33.0f, 0f), BlueprintMarkerGizmo.MarkerKind.BossFight,  parent);
        CreateMarker("Marker_End",        new Vector3(271.5f, 118.0f, 0f), BlueprintMarkerGizmo.MarkerKind.End,       parent);
    }

    private static void CreateMarker(string name, Vector3 pos, BlueprintMarkerGizmo.MarkerKind kind, Transform parent)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        BlueprintMarkerGizmo gizmo = go.AddComponent<BlueprintMarkerGizmo>();
        SerializedObject so = new SerializedObject(gizmo);
        so.FindProperty("markerKind").enumValueIndex = (int)kind;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void EnsureSceneInBuildSettings(string scenePath)
    {
        EditorBuildSettingsScene[] existing = EditorBuildSettings.scenes;
        for (int i = 0; i < existing.Length; i++)
        {
            if (existing[i].path == scenePath) return;
        }

        List<EditorBuildSettingsScene> list = new List<EditorBuildSettingsScene>(existing)
        {
            new EditorBuildSettingsScene(scenePath, true)
        };
        EditorBuildSettings.scenes = list.ToArray();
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

    private static void ConfigureShadowCasterFromCollider(ShadowCaster2D sc, Collider2D collider)
    {
        if (sc == null) return;

        sc.castingOption = ShadowCaster2D.ShadowCastingOptions.CastShadow;
        SerializedObject so = new SerializedObject(sc);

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

        if (collider != null)
        {
            SerializedProperty srcProp = so.FindProperty("m_ShadowCastingSource");
            if (srcProp != null) srcProp.intValue = 2;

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
        sc.enabled = false;
        sc.enabled = true;
    }
}
