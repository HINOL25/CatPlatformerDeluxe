using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Strefa blokady kamery (np. pokój z zagadką lub arena bossa), która przełącza CoopSplitScreenCamera
/// w stały kadr obejmujący całe pomieszczenie.
///
/// JAK DZIAŁA:
/// - Śledzi, którzy gracze znajdują się wewnątrz triggera (_playersInside).
/// - Gdy warunek ShouldLock() jest spełniony (obaj gracze lub dowolny gracz), CoopSplitScreenCamera
///   wyłącza split-screen i płynnie przesuwa kamerę na środek strefy ('WorldCenter') z zoomem 'lockedOrthoSize'.
///
/// JAK EDYTOWAĆ:
/// - Dodaj obiekt z BoxCollider2D (Is Trigger = true) obejmujący pokój i dopasuj pomarańczową ramkę Gizmo
///   za pomocą 'Center Offset' i 'Locked Ortho Size'.
/// - Odznacz 'Require Both Players', jeśli kamera ma blokować się już po wejściu pierwszego gracza.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class CameraLockZone : MonoBehaviour
{
    [Header("Ustawienia blokady kamery")]
    [SerializeField] private Vector2 centerOffset = Vector2.zero;

    [Min(2f)]
    [SerializeField] private float lockedOrthoSize = 6.5f;

    [Tooltip("Jeśli true, kamera blokuje się dopiero gdy OBAJ gracze są w strefie; jeśli false, wystarczy jeden.")]
    [SerializeField] private bool requireBothPlayers = true;

    private readonly HashSet<PlayerController> _playersInside = new HashSet<PlayerController>();

    public Vector2 WorldCenter => (Vector2)transform.position + centerOffset;
    public float LockedOrthoSize => lockedOrthoSize;

    private void Reset()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
    }

    private void Awake()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
    }

    private void OnEnable()
    {
        Checkpoint.OnAllPlayersRespawnedAtCheckpoint += RefreshPlayersInside;
    }

    private void OnDisable()
    {
        Checkpoint.OnAllPlayersRespawnedAtCheckpoint -= RefreshPlayersInside;
    }

    /// <summary>
    /// Ponownie weryfikuje, którzy gracze faktycznie znajdują się w granicach strefy (np. po teleportacji na checkpoint).
    /// </summary>
    public void RefreshPlayersInside()
    {
        _playersInside.Clear();
        Collider2D col = GetComponent<Collider2D>();
        if (col == null) return;

        PlayerController[] all = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && col.OverlapPoint(all[i].transform.position))
            {
                _playersInside.Add(all[i]);
            }
        }
    }

    public bool ShouldLock(int totalPlayers)
    {
        // Usuwamy ewentualne zniszczone/wyłączone referencje przed sprawdzeniem.
        _playersInside.RemoveWhere(p => p == null || !p.gameObject.activeInHierarchy);
        if (_playersInside.Count == 0) return false;
        return requireBothPlayers ? _playersInside.Count >= Mathf.Max(1, totalPlayers) : true;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        PlayerController pc = other != null ? other.GetComponentInParent<PlayerController>() : null;
        if (pc != null) _playersInside.Add(pc);
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        PlayerController pc = other != null ? other.GetComponentInParent<PlayerController>() : null;
        if (pc != null) _playersInside.Remove(pc);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.8f);
        Gizmos.DrawWireCube((Vector2)transform.position + centerOffset, new Vector3(lockedOrthoSize * 2f * 1.777f, lockedOrthoSize * 2f, 0.1f));
    }
}
