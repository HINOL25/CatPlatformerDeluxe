using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Lokalna Maska Ciemności 2D z miękkimi, płynnymi krawędziami (shader Custom/SoftDarknessMask2D).
/// Pozwala przyciemnić WYBRANE lokacje (np. ciemną jaskinię, kapliczkę, arenę bossa) niezależnie od reszty mapy —
/// działa idealnie nawet przy wejściu w kadr sąsiedniego słonecznego pokoju oraz na dzielonym ekranie (Split-Screen)!
///
/// JAK DZIAŁA:
/// - Renderuje w przestrzeni świata prostokątną maskę o rozmiarze 'maskSize' z płynnym zanikaniem krawędzi
///   (osobno dla lewej, prawej, dolnej i górnej krawędzi — dzięki temu wejście do jaskini płynnie przechodzi w mrok!).
/// - Raz na klatkę zbiera wszystkie aktywne światła Point Light 2D na scenie (aury kotów PlayerLightAura,
///   pochodnie TorchLight2D, strzały, checkpointy, kapliczki, monety, bossa) i przekazuje je do shadera,
///   który dynamicznie wycina w masce miękkie kręgi światła!
/// - Warstwa sortowania ('sortingOrder = 35') przyciemnia świat i postaci, ale zostawia dopiski WorldObjectLabel
///   oraz cały interfejs HUD / Mapę w 100% czytelne.
///
/// JAK EDYTOWAĆ:
/// - Przeciągnij prefab DarknessMaskZone2D nad dowolny ciemny pokój i ustaw 'Mask Size' (szerokość x wysokość w jednostkach świata).
/// - Ustaw 'Darkness Color' (im wyższa Alpha, np. 0.88, tym głębsza ciemność; np. 0.40 dla delikatnego półmroku).
/// - Ustaw 'Edge Softness' (L, R, B, T) w jednostkach świata — np. 3.5 przy otwartym wejściu daje bardzo płynne przejście!
/// - Przypisz shader 'Custom/SoftDarknessMask2D' w polu 'Mask Shader' (zapobiega usunięciu w buildzie).
/// </summary>
[ExecuteAlways]
public class DarknessMaskZone2D : MonoBehaviour
{
    private const int MaxShaderLights = 32;
    private static readonly int PropLights = Shader.PropertyToID("_DarkMaskLights");
    private static readonly int PropLightCount = Shader.PropertyToID("_DarkMaskLightCount");
    private static readonly int PropMaskColor = Shader.PropertyToID("_MaskColor");
    private static readonly int PropRectSize = Shader.PropertyToID("_RectSize");
    private static readonly int PropEdgeSoftness = Shader.PropertyToID("_EdgeSoftness");
    private static readonly int PropLightCarve = Shader.PropertyToID("_LightCarveStrength");

    private static readonly Vector4[] SharedLightArray = new Vector4[MaxShaderLights];
    private static readonly List<Light2D> CachedPointLights = new List<Light2D>();
    private static int _lastLightUploadFrame = -1;
    private static float _lastLightScanTime = -99f;

    [Header("Rozmiar i kolor maski ciemności")]
    [Tooltip("Rozmiar maski w jednostkach świata (szerokość, wysokość).")]
    [SerializeField] private Vector2 maskSize = new Vector2(18f, 12f);

    [Tooltip("Kolor i siła przyciemnienia (Alpha: 0.35 = lekki półmrok, 0.88 = głęboka ciemna jaskinia).")]
    [SerializeField] private Color darknessColor = new Color(0.03f, 0.04f, 0.09f, 0.85f);

    [Header("Miękkie krawędzie (płynne przejście w jednostkach świata)")]
    [Tooltip("Szerokość płynnego przejścia na krawędziach: X = Lewa, Y = Prawa, Z = Dół, W = Góra.")]
    [SerializeField] private Vector4 edgeSoftness = new Vector4(3.2f, 3.2f, 2.2f, 2.2f);

    [Tooltip("Jak mocno światła Point Light 2D rozjaśniają/przebijają tę maskę ciemności.")]
    [Range(0f, 1.5f)]
    [SerializeField] private float lightCarveStrength = 0.78f;

    [Header("Renderowanie")]
    [Tooltip("Sorting Order powyżej kafelków/postaci (0..20), ale poniżej etykiet WorldObjectLabel (55).")]
    [SerializeField] private int sortingOrder = 35;

    [SerializeField] private Shader maskShader;

    private SpriteRenderer _sr;
    private Material _instanceMat;

    public Vector2 MaskSize { get => maskSize; set { maskSize = value; ApplyVisualSettings(); } }
    public Color DarknessColor { get => darknessColor; set { darknessColor = value; ApplyVisualSettings(); } }

    private void OnEnable()
    {
        EnsureRendererAndMaterial();
        ApplyVisualSettings();
    }

    private void OnValidate()
    {
        maskSize = new Vector2(Mathf.Max(1f, maskSize.x), Mathf.Max(1f, maskSize.y));
        edgeSoftness = new Vector4(
            Mathf.Max(0f, edgeSoftness.x),
            Mathf.Max(0f, edgeSoftness.y),
            Mathf.Max(0f, edgeSoftness.z),
            Mathf.Max(0f, edgeSoftness.w));
        ApplyVisualSettings();
    }

    private void OnDestroy()
    {
        if (_instanceMat != null)
        {
            if (Application.isPlaying) Destroy(_instanceMat);
            else DestroyImmediate(_instanceMat);
            _instanceMat = null;
        }
    }

    private void LateUpdate()
    {
        if (Time.frameCount != _lastLightUploadFrame)
        {
            _lastLightUploadFrame = Time.frameCount;
            UploadSceneLightsToShader();
        }
    }

    private void EnsureRendererAndMaterial()
    {
        _sr = GetComponent<SpriteRenderer>();
        if (_sr == null) _sr = gameObject.AddComponent<SpriteRenderer>();

        if (_sr.sprite == null)
        {
            _sr.sprite = ProceduralSpriteUtility.GetSquareSprite();
        }

        Shader resolved = maskShader != null ? maskShader : Shader.Find("Custom/SoftDarknessMask2D");
        if (resolved != null && (_instanceMat == null || _instanceMat.shader != resolved))
        {
            if (_instanceMat != null)
            {
                if (Application.isPlaying) Destroy(_instanceMat);
                else DestroyImmediate(_instanceMat);
            }
            _instanceMat = new Material(resolved) { name = $"DarknessMaskMat_{gameObject.name}" };
            _sr.sharedMaterial = _instanceMat;
        }
    }

    public void ApplyVisualSettings()
    {
        if (_sr == null) _sr = GetComponent<SpriteRenderer>();
        if (_sr == null) return;

        // Dopasowujemy skalę obiektu dokładnie pod zadany rozmiar maski w świecie (bazowy sprite ma rozmiar 1x1).
        Vector2 spriteSize = _sr.sprite != null ? (Vector2)_sr.sprite.bounds.size : Vector2.one;
        float sx = spriteSize.x > 0.001f ? maskSize.x / spriteSize.x : maskSize.x;
        float sy = spriteSize.y > 0.001f ? maskSize.y / spriteSize.y : maskSize.y;
        transform.localScale = new Vector3(sx, sy, 1f);

        _sr.sortingOrder = sortingOrder;
        _sr.color = Color.white;

        if (_instanceMat != null)
        {
            _instanceMat.SetColor(PropMaskColor, darknessColor);
            _instanceMat.SetVector(PropRectSize, new Vector4(maskSize.x, maskSize.y, 0f, 0f));
            _instanceMat.SetVector(PropEdgeSoftness, edgeSoftness);
            _instanceMat.SetFloat(PropLightCarve, lightCarveStrength);
        }
    }

    private static void UploadSceneLightsToShader()
    {
        float now = Application.isPlaying ? Time.unscaledTime : (float)Time.realtimeSinceStartup;
        if (now - _lastLightScanTime > 0.25f || CachedPointLights.Count == 0)
        {
            _lastLightScanTime = now;
            CachedPointLights.Clear();
            Light2D[] all = FindObjectsByType<Light2D>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].lightType == Light2D.LightType.Point)
                {
                    CachedPointLights.Add(all[i]);
                }
            }
        }

        int count = 0;
        for (int i = CachedPointLights.Count - 1; i >= 0 && count < MaxShaderLights; i--)
        {
            Light2D l = CachedPointLights[i];
            if (l == null)
            {
                CachedPointLights.RemoveAt(i);
                continue;
            }
            if (!l.enabled || !l.gameObject.activeInHierarchy || l.intensity <= 0.02f || l.pointLightOuterRadius <= 0.05f)
            {
                continue;
            }

            Vector3 p = l.transform.position;
            float strength = Mathf.Clamp(l.intensity * 0.85f, 0.1f, 1.4f);
            SharedLightArray[count++] = new Vector4(p.x, p.y, l.pointLightOuterRadius, strength);
        }

        Shader.SetGlobalInt(PropLightCount, count);
        if (count > 0)
        {
            Shader.SetGlobalVectorArray(PropLights, SharedLightArray);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.28f, 0.35f, 0.85f, 0.85f);
        Gizmos.DrawWireCube(transform.position, new Vector3(maskSize.x, maskSize.y, 0f));

        // Wewnętrzna ramka pokazująca obszar pełnej ciemności (po odjęciu miękkich krawędzi)
        float innerW = Mathf.Max(0.2f, maskSize.x - edgeSoftness.x - edgeSoftness.y);
        float innerH = Mathf.Max(0.2f, maskSize.y - edgeSoftness.z - edgeSoftness.w);
        float centerShiftX = (edgeSoftness.x - edgeSoftness.y) * 0.5f;
        float centerShiftY = (edgeSoftness.z - edgeSoftness.w) * 0.5f;
        Gizmos.color = new Color(0.10f, 0.12f, 0.30f, 0.75f);
        Gizmos.DrawWireCube(transform.position + new Vector3(centerShiftX, centerShiftY, 0f), new Vector3(innerW, innerH, 0f));
    }
}
