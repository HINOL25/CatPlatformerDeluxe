using UnityEngine;

/// <summary>
/// Warstwa paralaksy tła 2D (ParallaxBackground2D): przesuwa odległe warstwy nieba, chmur, gór i zamku
/// z mniejszą prędkością niż kamera, natychmiast nadając światu głębię 2.5D.
///
/// JAK DZIAŁA:
/// - W Start() zapamiętuje swoją pozycję początkową (_startPos) oraz początkową pozycję kamery (_camStartPos).
/// - W LateUpdate() (po ruchu CoopSplitScreenCamera) oblicza przesunięcie kamery i przesuwa warstwę o
///   delta * parallaxFactor (im większy czynnik bliski 1.0, tym dalej „w tle" znajduje się warstwa, podążając za kamerą).
///
/// JAK EDYTOWAĆ:
/// - Ustaw 'Parallax Factor X' między 0.0 (statyczne jak ściana) a 0.92 (bardzo dalekie niebo/chmury):
///   * Layer 5 (niebo): ~0.85
///   * Layer 4 (dalekie góry/zamek): ~0.68
///   * Layer 3 (średnie wzgórza): ~0.50
///   * Layer 2 (las w tle): ~0.32
///   * Layer 1 (bliskie sylwetki): ~0.16
/// - 'Parallax Factor Y' zostaw mniejszy (np. 0.25–0.65), aby tło łagodnie podążało przy wspinaczce w górę.
/// </summary>
public class ParallaxBackground2D : MonoBehaviour
{
    [Header("Głębia paralaksy (0 = jak kafelki, 0.9 = bardzo daleko w tle)")]
    [Range(0f, 0.98f)]
    [SerializeField] private float parallaxFactorX = 0.5f;

    [Range(0f, 0.98f)]
    [SerializeField] private float parallaxFactorY = 0.35f;

    private Transform _camTransform;
    private Vector3 _startPosition;
    private Vector3 _camStartPosition;
    private bool _initialized;

    private void Start()
    {
        TryInitialize();
    }

    private void TryInitialize()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        _camTransform = cam.transform;
        _startPosition = transform.position;
        _camStartPosition = _camTransform.position;
        _initialized = true;
    }

    private void LateUpdate()
    {
        if (!_initialized)
        {
            TryInitialize();
            if (!_initialized) return;
        }

        if (_camTransform == null) return;

        Vector3 camDelta = _camTransform.position - _camStartPosition;
        transform.position = new Vector3(
            _startPosition.x + camDelta.x * parallaxFactorX,
            _startPosition.y + camDelta.y * parallaxFactorY,
            _startPosition.z);
    }
}
