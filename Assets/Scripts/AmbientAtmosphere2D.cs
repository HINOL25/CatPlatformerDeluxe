using UnityEngine;

/// <summary>
/// Generator klimatycznych cząsteczek tła 2D (pyłki słoneczne, świetliki, zarodniki zmierzchu, żar na arenie bossa).
/// Tworzy lekki, proceduralny ParticleSystem dopasowany do rozmiaru pokoju — bez potrzeby ręcznego konfigurowania w Inspektorze!
///
/// JAK DZIAŁA:
/// - W Awake() generuje ParticleSystem w kształcie prostokąta 'areaSize' z delikatnym dryfem i płynnym pojawianiem/zanikaniem.
/// - Wykorzystuje jasny kolor HDR (>1.0 dla świetlików/żaru), dzięki czemu współpracuje z URP Bloom!
///
/// JAK EDYTOWAĆ:
/// - Wybierz gotowy profil w 'Preset':
///   * SunlitDustMotes -> ciepłe pyłki tańczące w promieniach słońca (Hub, Galeria)
///   * MysticFireflies -> turkusowo-złote świetliki (Kapliczka, Ciemna Jaskinia)
///   * TwilightSpores  -> fioletowo-błękitne zarodniki (Komnata Podziału, Przedsionek)
///   * BossEmbers      -> wolno unoszący się żar i iskry (Arena Bossa)
/// - Dopasuj 'Area Size' oraz 'Emission Rate' do wielkości lokacji.
/// </summary>
public class AmbientAtmosphere2D : MonoBehaviour
{
    public enum AtmospherePreset
    {
        SunlitDustMotes,
        MysticFireflies,
        TwilightSpores,
        BossEmbers
    }

    [Header("Profil atmosfery")]
    [SerializeField] private AtmospherePreset preset = AtmospherePreset.SunlitDustMotes;
    [SerializeField] private Vector2 areaSize = new Vector2(22f, 10f);

    [Min(0.5f)]
    [SerializeField] private float emissionRate = 6f;

    [SerializeField] private int sortingOrder = 16;

    private ParticleSystem _ps;

    private void Awake()
    {
        BuildParticleSystem();
    }

    private void BuildParticleSystem()
    {
        if (_ps != null) return;

        GameObject go = new GameObject($"AtmospherePS_{preset}");
        go.transform.SetParent(transform, false);
        _ps = go.AddComponent<ParticleSystem>();
        // Zatrzymujemy system przed konfiguracją 'prewarm' i parametrów 'main', a uruchamiamy na końcu.
        _ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        Color primary;
        Color secondary;
        float minSize, maxSize, minSpeed, maxSpeed, gravity, lifetime;

        switch (preset)
        {
            case AtmospherePreset.MysticFireflies:
                primary = new Color(0.45f, 1.35f, 1.45f, 0.95f);   // HDR > 1 -> delikatny URP Bloom!
                secondary = new Color(1.40f, 1.15f, 0.45f, 0.95f);
                minSize = 0.08f; maxSize = 0.16f;
                minSpeed = 0.25f; maxSpeed = 0.65f;
                gravity = -0.02f; lifetime = 4.5f;
                break;

            case AtmospherePreset.TwilightSpores:
                primary = new Color(0.82f, 0.62f, 1.30f, 0.75f);
                secondary = new Color(0.48f, 0.80f, 1.25f, 0.70f);
                minSize = 0.07f; maxSize = 0.15f;
                minSpeed = 0.15f; maxSpeed = 0.45f;
                gravity = -0.03f; lifetime = 5.5f;
                break;

            case AtmospherePreset.BossEmbers:
                primary = new Color(1.55f, 0.55f, 0.22f, 0.95f);   // Żar HDR pod Bloom
                secondary = new Color(1.45f, 0.92f, 0.28f, 0.90f);
                minSize = 0.06f; maxSize = 0.14f;
                minSpeed = 0.55f; maxSpeed = 1.45f;
                gravity = -0.14f; lifetime = 3.2f;
                break;

            default: // SunlitDustMotes
                primary = new Color(1.10f, 1.04f, 0.80f, 0.62f);
                secondary = new Color(0.95f, 1.05f, 0.85f, 0.50f);
                minSize = 0.06f; maxSize = 0.13f;
                minSpeed = 0.12f; maxSpeed = 0.35f;
                gravity = -0.015f; lifetime = 6.0f;
                break;
        }

        var main = _ps.main;
        main.loop = true;
        main.prewarm = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.7f, lifetime * 1.25f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
        main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
        main.startColor = new ParticleSystem.MinMaxGradient(primary, secondary);
        main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 96;

        var emission = _ps.emission;
        emission.rateOverTime = emissionRate;

        var shape = _ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(areaSize.x, areaSize.y, 0.1f);

        var colLifetime = _ps.colorOverLifetime;
        colLifetime.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(1f, 0.25f),
                new GradientAlphaKey(1f, 0.75f),
                new GradientAlphaKey(0f, 1f)
            });
        colLifetime.color = grad;

        var noise = _ps.noise;
        noise.enabled = true;
        noise.strength = 0.35f;
        noise.frequency = 0.45f;
        noise.scrollSpeed = 0.25f;

        var renderer = _ps.GetComponent<ParticleSystemRenderer>();
        renderer.sortingOrder = sortingOrder;
        renderer.material = GameParticlesUtility.GetSharedParticleMaterial();

        _ps.Play();
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.95f, 0.88f, 0.42f, 0.55f);
        Gizmos.DrawWireCube(transform.position, new Vector3(areaSize.x, areaSize.y, 0f));
    }
}
