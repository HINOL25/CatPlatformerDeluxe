using UnityEngine;

/// <summary>
/// Warstwa wolno płynącej mgły przy ziemi (shader Custom/ScrollingMist2D) do ciemnych jaskiń,
/// Komnaty Podziału i Areny Bossa. Nie wymaga żadnych tekstur szumu (proceduralny FBM).
///
/// JAK DZIAŁA:
/// - Renderuje dwuwarstwowy, proceduralny szum mgły poruszający się w przeciwnych kierunkach,
///   gęstszy przy samej podłodze i miękko rozpływający się ku górze oraz po bokach.
///
/// JAK EDYTOWAĆ:
/// - Dopasuj 'Mist Size' (szerokość pokoju x wysokość mgły, np. 26 x 3.2) oraz 'Mist Color' (błękit, fiolet, szkarłat).
/// - Zmień 'Noise Scale' i 'Density', aby uzyskać lekką mgiełkę albo gęste opary.
/// </summary>
[ExecuteAlways]
public class GroundMist2D : MonoBehaviour
{
    private static readonly int PropMistColor = Shader.PropertyToID("_MistColor");
    private static readonly int PropScale = Shader.PropertyToID("_Scale");
    private static readonly int PropDensity = Shader.PropertyToID("_Density");

    [Header("Parametry mgły")]
    [SerializeField] private Vector2 mistSize = new Vector2(18f, 3.2f);
    [SerializeField] private Color mistColor = new Color(0.56f, 0.66f, 0.88f, 0.28f);

    [Range(0.5f, 12f)]
    [SerializeField] private float noiseScale = 3.2f;

    [Range(0.2f, 2.5f)]
    [SerializeField] private float density = 1.15f;

    [SerializeField] private int sortingOrder = 12;
    [SerializeField] private Shader mistShader;

    private SpriteRenderer _sr;
    private Material _mat;

    private void OnEnable()
    {
        EnsureSetup();
        ApplyProperties();
    }

    private void OnValidate()
    {
        mistSize = new Vector2(Mathf.Max(1f, mistSize.x), Mathf.Max(0.5f, mistSize.y));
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

        Shader sh = mistShader != null ? mistShader : Shader.Find("Custom/ScrollingMist2D");
        if (sh != null && (_mat == null || _mat.shader != sh))
        {
            if (_mat != null)
            {
                if (Application.isPlaying) Destroy(_mat);
                else DestroyImmediate(_mat);
            }
            _mat = new Material(sh) { name = $"GroundMistMat_{gameObject.name}" };
            _sr.sharedMaterial = _mat;
        }
    }

    public void ApplyProperties()
    {
        if (_sr == null) _sr = GetComponent<SpriteRenderer>();
        if (_sr == null) return;

        Vector2 spSize = _sr.sprite != null ? (Vector2)_sr.sprite.bounds.size : Vector2.one;
        transform.localScale = new Vector3(
            spSize.x > 0.001f ? mistSize.x / spSize.x : mistSize.x,
            spSize.y > 0.001f ? mistSize.y / spSize.y : mistSize.y,
            1f);
        _sr.sortingOrder = sortingOrder;
        _sr.color = Color.white;

        if (_mat != null)
        {
            _mat.SetColor(PropMistColor, mistColor);
            _mat.SetFloat(PropScale, noiseScale);
            _mat.SetFloat(PropDensity, density);
        }
    }
}
