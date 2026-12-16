using UnityEngine;

/// <summary>
/// Narzędzie pomocnicze tworzące lekkie, proceduralne efekty cząsteczkowe 2D (w stylu pixel-artowych kwadracików)
/// bez konieczności ręcznego podpinania prefabów ParticleSystem do każdego obiektu.
///
/// JAK DZIAŁA:
/// - Udostępnia gotowe metody (SpawnDustPuff, SpawnJumpBurst, SpawnDashBurst, SpawnDamageSparks,
///   SpawnWallDebris, SpawnReviveBurst, SpawnJumpPadBurst), które tworzą tymczasowy ParticleSystem
///   z automatycznym usunięciem po zakończeniu emisji (StopAction.Destroy).
/// - Współdzieli jeden cached materiał 'Sprites/Default', dzięki czemu nie powstają wycieki pamięci.
///
/// JAK EDYTOWAĆ:
/// - Możesz zmieniać liczbę cząsteczek, kolory, prędkość i wielkość bezpośrednio w poszczególnych metodach poniżej.
/// - Aby dodać własny efekt (np. ogień lub lód), skopiuj metodę SpawnBurst(...) z własnymi parametrami.
/// </summary>
public static class GameParticlesUtility
{
    private static Material _sharedParticleMaterial;

    public static Material GetSharedParticleMaterial()
    {
        if (_sharedParticleMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                _sharedParticleMaterial = new Material(shader) { name = "SharedPixelParticleMat" };
            }
        }
        return _sharedParticleMaterial;
    }

    public static void SpawnJumpBurst(Vector3 position, Color color, int count = 8)
    {
        SpawnBurst(
            position,
            color,
            count: count,
            minSpeed: 1.4f,
            maxSpeed: 3.4f,
            minSize: 0.08f,
            maxSize: 0.16f,
            lifetime: 0.28f,
            gravity: 0.4f,
            directionAngle: 90f,
            arcSpread: 140f,
            sortingOrder: 8);
    }

    public static void SpawnLandingDust(Vector3 position, float impactIntensity = 1f)
    {
        int count = Mathf.Clamp(Mathf.RoundToInt(6 + impactIntensity * 6), 5, 16);
        SpawnBurst(
            position,
            new Color(0.92f, 0.90f, 0.85f, 0.85f),
            count: count,
            minSpeed: 1.2f,
            maxSpeed: 3.0f + impactIntensity * 1.4f,
            minSize: 0.09f,
            maxSize: 0.18f,
            lifetime: 0.30f,
            gravity: 0.15f,
            directionAngle: 90f,
            arcSpread: 170f,
            sortingOrder: 8);
    }

    public static void SpawnWallSlideDust(Vector3 position, int wallDir)
    {
        float angle = wallDir > 0 ? 135f : 45f;
        SpawnBurst(
            position,
            new Color(0.88f, 0.88f, 0.92f, 0.75f),
            count: 3,
            minSpeed: 0.6f,
            maxSpeed: 1.6f,
            minSize: 0.07f,
            maxSize: 0.12f,
            lifetime: 0.24f,
            gravity: 0.35f,
            directionAngle: angle,
            arcSpread: 50f,
            sortingOrder: 8);
    }

    public static void SpawnDashBurst(Vector3 position, Vector2 dashDir, Color color)
    {
        float oppositeAngle = Mathf.Atan2(-dashDir.y, -dashDir.x) * Mathf.Rad2Deg;
        SpawnBurst(
            position,
            color,
            count: 14,
            minSpeed: 2.0f,
            maxSpeed: 5.5f,
            minSize: 0.10f,
            maxSize: 0.20f,
            lifetime: 0.25f,
            gravity: 0f,
            directionAngle: oppositeAngle,
            arcSpread: 70f,
            sortingOrder: 9);
    }

    public static void SpawnDamageSparks(Vector3 position, Color color, int count = 14)
    {
        SpawnBurst(
            position,
            color,
            count: count,
            minSpeed: 2.5f,
            maxSpeed: 6.5f,
            minSize: 0.09f,
            maxSize: 0.19f,
            lifetime: 0.32f,
            gravity: 1.2f,
            directionAngle: 0f,
            arcSpread: 360f,
            sortingOrder: 12);
    }

    public static void SpawnWallDebris(Vector3 position, Color wallColor, int count = 20)
    {
        SpawnBurst(
            position,
            wallColor,
            count: count,
            minSpeed: 3.0f,
            maxSpeed: 8.0f,
            minSize: 0.14f,
            maxSize: 0.28f,
            lifetime: 0.55f,
            gravity: 2.4f,
            directionAngle: 90f,
            arcSpread: 360f,
            sortingOrder: 11);
    }

    public static void SpawnReviveBurst(Vector3 position)
    {
        SpawnBurst(
            position,
            new Color(0.35f, 1f, 0.58f, 1f),
            count: 22,
            minSpeed: 1.8f,
            maxSpeed: 5.2f,
            minSize: 0.10f,
            maxSize: 0.22f,
            lifetime: 0.55f,
            gravity: -0.35f,
            directionAngle: 90f,
            arcSpread: 360f,
            sortingOrder: 14);
    }

    public static void SpawnJumpPadBurst(Vector3 position, Vector2 launchDir)
    {
        float angle = Mathf.Atan2(launchDir.y, launchDir.x) * Mathf.Rad2Deg;
        SpawnBurst(
            position,
            new Color(0.55f, 1f, 0.35f, 1f),
            count: 14,
            minSpeed: 2.8f,
            maxSpeed: 6.5f,
            minSize: 0.10f,
            maxSize: 0.20f,
            lifetime: 0.34f,
            gravity: 0.3f,
            directionAngle: angle,
            arcSpread: 75f,
            sortingOrder: 11);
    }

    public static void SpawnBurst(
        Vector3 position,
        Color color,
        int count,
        float minSpeed,
        float maxSpeed,
        float minSize,
        float maxSize,
        float lifetime,
        float gravity,
        float directionAngle,
        float arcSpread,
        int sortingOrder)
    {
        GameObject obj = new GameObject("FX_ParticleBurst");
        obj.transform.position = position;

        ParticleSystem ps = obj.AddComponent<ParticleSystem>();
        // Świeżo dodany ParticleSystem w Unity startuje automatycznie (playOnAwake = true),
        // więc przed ustawieniem 'main.duration' musimy go najpierw całkowicie zatrzymać i wyczyścić!
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = lifetime + 0.1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.65f, lifetime);
        main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
        main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
        main.startColor = color;
        main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Max(1, count)) });

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.08f;
        shape.arc = Mathf.Clamp(arcSpread, 5f, 360f);
        shape.rotation = new Vector3(0f, 0f, directionAngle - arcSpread * 0.5f);

        var colorOverLifetime = ps.colorOverLifetime;
        colorOverLifetime.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        colorOverLifetime.color = new ParticleSystem.MinMaxGradient(grad);

        var sizeOverLifetime = ps.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.15f));

        ParticleSystemRenderer rend = obj.GetComponent<ParticleSystemRenderer>();
        rend.material = GetSharedParticleMaterial();
        rend.sortingOrder = sortingOrder;

        ps.Play();
    }
}
