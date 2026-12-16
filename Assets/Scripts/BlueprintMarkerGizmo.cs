using UnityEngine;

/// <summary>
/// Czysto edytorski znacznik orientacyjny na mapie (BlueprintMarkerGizmo) — niewidoczny w trakcie rozgrywki!
/// Rysuje w oknie Scene View kolorowy kształt zgodny z legendą planu poziomu (Start, Koniec, Double Jump, Boss Fight),
/// ułatwiając późniejszy Level Design bez dodawania jakichkolwiek koliderów, obiektów czy logiki gry.
///
/// JAK DZIAŁA:
/// - W Play Mode / buildzie nie robi absolutnie nic (brak kolidera, brak renderera, brak logiki sieciowej).
/// - W Edytorze Unity (OnDrawGizmos) rysuje kolorowe koło lub romb dokładnie w punkcie z projektu mapy.
///
/// JAK EDYTOWAĆ:
/// - Możesz swobodnie przesunąć lub usunąć ten obiekt, gdy umieścisz już docelowy element poziomu (np. bossa lub kapliczkę).
/// - Zmień 'Marker Kind' lub 'Gizmo Radius' w Inspektorze, aby dopasować widoczność w Scene View.
/// </summary>
public class BlueprintMarkerGizmo : MonoBehaviour
{
    public enum MarkerKind
    {
        Start,
        End,
        DoubleJump,
        BossFight
    }

    [Header("Konfiguracja znacznika (tylko Scene View)")]
    [SerializeField] private MarkerKind markerKind = MarkerKind.Start;

    [Min(0.2f)]
    [SerializeField] private float gizmoRadius = 1.4f;

    public MarkerKind Kind => markerKind;

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        Vector3 p = transform.position;
        Color col = GetColor();

        Gizmos.color = new Color(col.r, col.g, col.b, 0.35f);
        if (markerKind == MarkerKind.BossFight)
        {
            DrawDiamond(p, gizmoRadius * 1.35f);
            Gizmos.color = col;
            DrawDiamond(p, gizmoRadius * 1.35f);
            DrawDiamond(p, gizmoRadius * 0.9f);
        }
        else
        {
            Gizmos.DrawSphere(p, gizmoRadius * 0.7f);
            Gizmos.color = col;
            Gizmos.DrawWireSphere(p, gizmoRadius);
        }
    }

    private Color GetColor()
    {
        switch (markerKind)
        {
            case MarkerKind.Start: return new Color(1.0f, 0.82f, 0.20f, 1f);
            case MarkerKind.End: return new Color(0.95f, 0.28f, 0.72f, 1f);
            case MarkerKind.DoubleJump: return new Color(0.32f, 0.88f, 0.42f, 1f);
            case MarkerKind.BossFight: return new Color(0.92f, 0.22f, 0.16f, 1f);
            default: return Color.white;
        }
    }

    private static void DrawDiamond(Vector3 c, float r)
    {
        Vector3 top = c + Vector3.up * r;
        Vector3 right = c + Vector3.right * r;
        Vector3 bot = c + Vector3.down * r;
        Vector3 left = c + Vector3.left * r;
        Gizmos.DrawLine(top, right);
        Gizmos.DrawLine(right, bot);
        Gizmos.DrawLine(bot, left);
        Gizmos.DrawLine(left, top);
    }
#endif
}
