using UnityEngine;

/// <summary>
/// Ukośne promienie światła słonecznego / księżycowego (shader Custom/SunbeamGodRays2D).
/// Nadają lokacjom (Hub, Kapliczka, Górne Podejście) głębię i baśniowy klimat w stylu Hollow Knight: Greenpath / Ori.
///
/// JAK DZIAŁA:
/// - Renderuje addytywną warstwę delikatnie falujących smug światła o zadanym rozmiarze 'areaSize', kolorze i kącie pochylenia.
/// - Działa zarówno w trakcie gry, jak i w podglądzie Scene View ([ExecuteAlways]).
///
/// JAK EDYTOWAĆ:
/// - Ustaw 'Area Size' (szerokość i wysokość obszaru smug) oraz 'Ray Color' (ciepły krem w Hubie, chłodny cyjan w Kapliczce).
/// - Reguluj 'Beam Count' (gęstość smug), 'Slant' (kąt pochylenia) oraz 'Scroll Speed'.
/// </summary>
[ExecuteAlways]
public class SunbeamGodRays2D : MonoBehaviour
{
    private static readonly int PropRayColor = Shader.PropertyToID("_RayColor");
    private static readonly int PropBeamCount = Shader.PropertyToID("_BeamCount");
    private static readonly int PropSlant = Shader.PropertyToID("_Slant");
    private static readonly int PropScrollSpeed = Shader.PropertyToID("_ScrollSpeed");
    private static readonly int PropShimmerSpeed = Shader.PropertyToID("_ShimmerSpeed");

    [Header("Rozmiar i wygląd smug")]
    [SerializeField] private Vector2 areaSize = new Vector2(14f, 11f);
    [SerializeField] private Color rayColor = new Color(1.0f, 0.95f, 0.78f, 0.22f);

    [Range(1f, 12f)]
    [SerializeField] private float beamCount = 4.5f;

    [Range(-1.2f, 1.2f)]
    [SerializeField] private float slant = 0.35f;

    [Range(-1f, 1f)]
    [SerializeField] private float scrollSpeed = 0.06f;

    [Range(0f, 4f)]
    [SerializeField] private float shimmerSpeed = 0.8f;

    [SerializeField] private int sortingOrder = 14;
    [SerializeField] private Shader sunbeamShader;

    private SpriteRenderer _sr;
    private Material _mat;

    private void OnEnable()
    {
        EnsureSetup();
        ApplyProperties();
    }

    private void OnValidate()
    {
        areaSize = new Vector2(Mathf.Max(1f, areaSize.x), Mathf.Max(1f, areaSize.y));
        ApplyProperties();
    }

    private void OnDestroy()
    {
        if (_mat != null)
        {
            if (Application.isPlaying) Destroy(_mat);
            else DestroyImmediate(_mat);
            _mat = null;
        }
    }

    private void EnsureSetup()
    {
        _sr = GetComponent<SpriteRenderer>();
        if (_sr == null) _sr = gameObject.AddComponent<SpriteRenderer>();
        if (_sr.sprite == null) _sr.sprite = ProceduralSpriteUtility.GetSquareSprite();

        Shader sh = sunbeamShader != null ? sunbeamShader : Shader.Find("Custom/SunbeamGodRays2D");
        if (sh != null && (_mat == null || _mat.shader != sh))
        {
            if (_mat != null)
            {
                if (Application.isPlaying) Destroy(_mat);
                else DestroyImmediate(_mat);
            }
            _mat = new Material(sh) { name = $"SunbeamMat_{gameObject.name}" };
            _sr.sharedMaterial = _mat;
        }
    }

    public void ApplyProperties()
    {
        if (_sr == null) _sr = GetComponent<SpriteRenderer>();
        if (_sr == null) return;

        Vector2 spSize = _sr.sprite != null ? (Vector2)_sr.sprite.bounds.size : Vector2.one;
        transform.localScale = new Vector3(
            spSize.x > 0.001f ? areaSize.x / spSize.x : areaSize.x,
            spSize.y > 0.001f ? areaSize.y / spSize.y : areaSize.y,
            1f);
        _sr.sortingOrder = sortingOrder;
        _sr.color = Color.white;

        if (_mat != null)
        {
            _mat.SetColor(PropRayColor, rayColor);
            _mat.SetFloat(PropBeamCount, beamCount);
            _mat.SetFloat(PropSlant, slant);
            _mat.SetFloat(PropScrollSpeed, scrollSpeed);
            _mat.SetFloat(PropShimmerSpeed, shimmerSpeed);
        }
    }
}
