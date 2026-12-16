using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Strefa pokoju na mapie Metroidvanii (MapRoomZone) zasilająca minimalistyczną Mapę Świata z Fog of War (WorldMapUI).
/// Bez napisów z nazwami pokoi — rozróżnia strefy wyłącznie kolorami granic/wypełnienia (Biomy, Hub, Sekret, Arena Bossa)
/// oraz opcjonalnymi ikonami (Checkpoint, Kapliczka, Wnęka Sklepu, Boss).
///
/// JAK DZIAŁA:
/// - Rejestruje się w statycznej liście AllRooms, więc WorldMapUI odnajduje wszystkie pokoje automatycznie.
/// - Startuje jako nieodkryta ('isDiscovered = false' — Fog of War), chyba że zaznaczono 'startDiscovered = true'.
/// - W momencie wejścia któregokolwiek gracza w BoxCollider2D (isTrigger = true), pokój zostaje trwale odkryty!
///
/// JAK EDYTOWAĆ:
/// - Przeciągnij prefab MapRoomZone nad każdy pokój/korytarz w scenie WorldMap.unity i dopasuj BoxCollider2D.size.
/// - Wybierz 'Room Type' (Biome1_Courtyard, Hub, Secret, BossArena, Biome2_Gate), aby automatycznie dobrać kolor ramki.
/// - Zaznacz ikony (Has Checkpoint / Has Shrine / Has Shop Alcove / Has Boss) dla obiektów w tym pokoju.
/// </summary>
[RequireComponent(typeof(BoxCollider2D))]
public class MapRoomZone : MonoBehaviour
{
    public enum RoomType
    {
        Biome1_Courtyard,
        Hub,
        Secret,
        BossArena,
        Biome2_Gate,
        Biome2_WindSpires,
        Biome3_Catacombs,
        Biome4_Foundry
    }

    public static readonly List<MapRoomZone> AllRooms = new List<MapRoomZone>();

    [Header("Typ pokoju (kolorystyka na mapie)")]
    [SerializeField] private RoomType roomType = RoomType.Biome1_Courtyard;
    [SerializeField] private bool startDiscovered = false;

    [Header("Ikony na odkrytej mapie")]
    [SerializeField] private bool hasCheckpoint;
    [SerializeField] private bool hasShrine;
    [SerializeField] private bool hasShopAlcove;
    [SerializeField] private bool hasBoss;

    [Header("Stan w trakcie gry (tylko do odczytu)")]
    [SerializeField] private bool isDiscovered;

    private BoxCollider2D _box;

    public RoomType Type => roomType;
    public bool IsDiscovered => isDiscovered;
    public bool HasCheckpoint => hasCheckpoint;
    public bool HasShrine => hasShrine;
    public bool HasShopAlcove => hasShopAlcove;
    public bool HasBoss => hasBoss || roomType == RoomType.BossArena;
    public Bounds WorldBounds => _box != null ? _box.bounds : new Bounds(transform.position, Vector3.one * 8f);

    private void Reset()
    {
        _box = GetComponent<BoxCollider2D>();
        if (_box != null) _box.isTrigger = true;
    }

    private void Awake()
    {
        _box = GetComponent<BoxCollider2D>();
        if (_box != null) _box.isTrigger = true;
        if (startDiscovered) isDiscovered = true;
    }

    private void OnEnable()
    {
        if (!AllRooms.Contains(this)) AllRooms.Add(this);
    }

    private void OnDisable()
    {
        AllRooms.Remove(this);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (isDiscovered || other == null) return;
        if (other.GetComponentInParent<PlayerController>() != null)
        {
            Discover();
        }
    }

    public void Discover()
    {
        if (isDiscovered) return;
        isDiscovered = true;
        SaveGameManager.NotifyRoomDiscovered(this);
        GameBannerUI.ShowBanner(L.Get("banner.area_discovered_title"), L.Get("banner.area_discovered_sub"), GetBorderColor(), 2.0f);
    }

    /// <summary>
    /// Odtwarza stan odkrytego pokoju podczas wczytywania zapisu JSON (bez banera i auto-zapisu).
    /// </summary>
    public void DiscoverFromSave()
    {
        isDiscovered = true;
    }

    public Color GetFillColor()
    {
        switch (roomType)
        {
            case RoomType.Hub: return new Color(0.22f, 0.44f, 0.34f, 0.85f);
            case RoomType.Secret: return new Color(0.42f, 0.34f, 0.16f, 0.85f);
            case RoomType.BossArena: return new Color(0.46f, 0.12f, 0.22f, 0.92f);
            case RoomType.Biome2_Gate: return new Color(0.28f, 0.36f, 0.50f, 0.85f);
            case RoomType.Biome2_WindSpires: return new Color(0.18f, 0.36f, 0.48f, 0.85f);
            case RoomType.Biome3_Catacombs: return new Color(0.24f, 0.20f, 0.38f, 0.85f);
            case RoomType.Biome4_Foundry: return new Color(0.48f, 0.22f, 0.14f, 0.85f);
            default: return new Color(0.18f, 0.34f, 0.24f, 0.85f);
        }
    }

    public Color GetBorderColor()
    {
        switch (roomType)
        {
            case RoomType.Hub: return new Color(0.55f, 0.95f, 0.72f, 1f);
            case RoomType.Secret: return new Color(1.0f, 0.84f, 0.32f, 1f);
            case RoomType.BossArena: return new Color(1.0f, 0.25f, 0.35f, 1f);
            case RoomType.Biome2_Gate: return new Color(0.60f, 0.85f, 1.0f, 1f);
            default: return new Color(0.48f, 0.78f, 0.56f, 1f);
        }
    }

    private void OnDrawGizmosSelected()
    {
        BoxCollider2D box = GetComponent<BoxCollider2D>();
        if (box == null) return;
        Gizmos.color = GetBorderColor();
        Gizmos.DrawWireCube(box.bounds.center, box.bounds.size);
    }
}
