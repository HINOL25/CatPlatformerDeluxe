using UnityEngine;

/// <summary>
/// Narzędzie pomocnicze generujące i cache'ujące proste proceduralne sprite'y 2D w czasie działania gry,
/// gdy w Inspektorze nie przypisano własnej grafiki (kropki celowania, strzała, moneta, tarcza, wykrzyknik '!', kwadrat paska HP).
///
/// JAK DZIAŁA:
/// - Każda metoda Get...Sprite() tworzy teksturę Texture2D tylko raz i zapisuje ją w polu statycznym,
///   dzięki czemu nie obciąża pamięci ani procesora przy kolejnych wywołaniach.
///
/// JAK EDYTOWAĆ:
/// - Możesz podmienić dowolny proceduralny kształt lub kolory bezpośrednio tutaj,
///   albo przypisać własne pliki graficzne PNG bezpośrednio w polach Sprite w Inspektorze (np. w PlayerArrowShooter lub CoinPickup).
/// </summary>
public static class ProceduralSpriteUtility
{
    private static Sprite _circleSprite;
    private static Sprite _arrowSprite;
    private static Sprite _coinSprite;
    private static Sprite _shieldSprite;
    private static Sprite _warningSprite;
    private static Sprite _squareSprite;

    public static Sprite GetCircleSprite()
    {
        if (_circleSprite != null) return _circleSprite;

        const int size = 32;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "ProceduralCircleTex",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        float center = (size - 1) * 0.5f;
        float radius = size * 0.45f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                float alpha = Mathf.Clamp01(radius - dist + 0.75f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        tex.Apply();
        _circleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        _circleSprite.name = "ProceduralCircleSprite";
        return _circleSprite;
    }

    /// <summary>
    /// Tworzy wyraźny sprite strzały skierowanej w prawo (+X) z grotem i lotkami.
    /// </summary>
    public static Sprite GetArrowSprite()
    {
        if (_arrowSprite != null) return _arrowSprite;

        const int width = 64;
        const int height = 32;
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = "ProceduralArrowTex",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        float midY = (height - 1) * 0.5f;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float dy = Mathf.Abs(y - midY);
                bool inside = false;

                if (x >= 6 && x <= 44 && dy <= 2.5f) inside = true;

                if (x >= 40 && x <= 61)
                {
                    float t = (x - 40f) / 21f;
                    float maxHalf = Mathf.Lerp(10.5f, 0f, t);
                    if (dy <= maxHalf) inside = true;
                }

                if (x >= 2 && x <= 11)
                {
                    float finMax = 7.5f - (x - 2f) * 0.55f;
                    if (dy >= 2f && dy <= finMax) inside = true;
                }

                tex.SetPixel(x, y, inside ? Color.white : Color.clear);
            }
        }

        tex.Apply();
        _arrowSprite = Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), width);
        _arrowSprite.name = "ProceduralArrowSprite";
        return _arrowSprite;
    }

    /// <summary>
    /// Tworzy złoty sprite monety.
    /// </summary>
    public static Sprite GetCoinSprite()
    {
        if (_coinSprite != null) return _coinSprite;

        const int size = 32;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "ProceduralCoinTex",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        float center = (size - 1) * 0.5f;
        float outerRadius = size * 0.44f;
        float innerRadius = size * 0.30f;

        Color rimColor = new Color(0.92f, 0.65f, 0.12f, 1f);
        Color faceColor = new Color(1f, 0.88f, 0.28f, 1f);
        Color slotColor = new Color(0.85f, 0.55f, 0.08f, 1f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - center;
                float dy = y - center;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Clamp01(outerRadius - dist + 0.75f);

                if (alpha <= 0.001f)
                {
                    tex.SetPixel(x, y, Color.clear);
                    continue;
                }

                Color c = dist > innerRadius ? rimColor : faceColor;
                if (Mathf.Abs(dx) <= 1.6f && Mathf.Abs(dy) <= size * 0.18f) c = slotColor;

                c.a = alpha;
                tex.SetPixel(x, y, c);
            }
        }

        tex.Apply();
        _coinSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        _coinSprite.name = "ProceduralCoinSprite";
        return _coinSprite;
    }

    /// <summary>
    /// Tworzy pionowy sprite tarczy skierowanej w prawo (+X) dla ShieldedEnemy.
    /// </summary>
    public static Sprite GetShieldSprite()
    {
        if (_shieldSprite != null) return _shieldSprite;

        const int width = 24;
        const int height = 36;
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = "ProceduralShieldTex",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        Color rimColor = new Color(0.86f, 0.90f, 0.96f, 1f);
        Color bodyColor = new Color(0.28f, 0.45f, 0.72f, 1f);
        Color highlightColor = new Color(0.52f, 0.72f, 0.96f, 1f);
        Color bossColor = new Color(0.95f, 0.78f, 0.25f, 1f);

        float midY = (height - 1) * 0.5f;

        for (int y = 0; y < height; y++)
        {
            float ny = (y - midY) / (height * 0.5f);
            float curve = 1f - ny * ny;
            float leftEdge = 5f + (1f - curve) * 2.5f;
            float rightEdge = 15f + curve * 6f;

            for (int x = 0; x < width; x++)
            {
                if (x < leftEdge || x > rightEdge || y < 2 || y > height - 3)
                {
                    tex.SetPixel(x, y, Color.clear);
                    continue;
                }

                bool isBorder = (x - leftEdge) < 2.2f || (rightEdge - x) < 2.2f || y < 4 || y > height - 5;
                float distToBoss = Vector2.Distance(new Vector2(x, y), new Vector2(14f, midY));

                Color c = bodyColor;
                if (isBorder) c = rimColor;
                else if (distToBoss <= 3.2f) c = bossColor;
                else if (x > (leftEdge + rightEdge) * 0.52f) c = highlightColor;

                tex.SetPixel(x, y, c);
            }
        }

        tex.Apply();
        _shieldSprite = Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 32f);
        _shieldSprite.name = "ProceduralShieldSprite";
        return _shieldSprite;
    }

    /// <summary>
    /// Tworzy wykrzyknik (!) wyświetlany nad przeciwnikiem w stanie Prepare przed szarżą.
    /// </summary>
    public static Sprite GetWarningSprite()
    {
        if (_warningSprite != null) return _warningSprite;

        const int width = 16;
        const int height = 32;
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = "ProceduralWarningTex",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        Color outline = new Color(0.15f, 0.05f, 0.02f, 1f);
        Color fill = new Color(1f, 0.85f, 0.15f, 1f);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                bool inBar = x >= 6 && x <= 9 && y >= 11 && y <= 28;
                bool inDot = x >= 6 && x <= 9 && y >= 3 && y <= 6;
                bool inBarOutline = x >= 5 && x <= 10 && y >= 10 && y <= 29;
                bool inDotOutline = x >= 5 && x <= 10 && y >= 2 && y <= 7;

                if (inBar || inDot) tex.SetPixel(x, y, fill);
                else if (inBarOutline || inDotOutline) tex.SetPixel(x, y, outline);
                else tex.SetPixel(x, y, Color.clear);
            }
        }

        tex.Apply();
        _warningSprite = Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 32f);
        _warningSprite.name = "ProceduralWarningSprite";
        return _warningSprite;
    }

    /// <summary>
    /// Tworzy biały kwadrat 2x2 px (używany do pasków HP w przestrzeni świata).
    /// </summary>
    public static Sprite GetSquareSprite()
    {
        if (_squareSprite != null) return _squareSprite;

        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
        {
            name = "ProceduralSquareTex",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int y = 0; y < 2; y++)
        {
            for (int x = 0; x < 2; x++)
            {
                tex.SetPixel(x, y, Color.white);
            }
        }

        tex.Apply();
        _squareSprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
        _squareSprite.name = "ProceduralSquareSprite";
        return _squareSprite;
    }
}
