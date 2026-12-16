using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Pływający nad obiektem wskaźnik interakcji (World-Space Prompt), np. "[E] Pull Lever", "[Y] Rotate Mirror", "[Enter] Revive (7.5s)".
///
/// JAK DZIAŁA:
/// - W każdej klatce pyta przypisanego PlayerController.FindNearestInteractable(), czy w zasięgu 'interactRadius'
///   znajduje się obiekt implementujący IInteractable (np. dźwignia, obrotowe lustro, kapliczka, powalony partner, checkpoint).
/// - Jeśli tak, ustawia czytelny ciemny dymek nad tym obiektem z nazwą przycisku dopasowaną do sterowania gracza:
///   automatycznie pokazuje [Y] gdy podłączony jest kontroler, albo [E] / [Enter] dla klawiatury!
/// - Ponieważ działa w przestrzeni świata (WorldSpace Canvas), działa bezbłędnie także w trybie Split-Screen.
///
/// JAK EDYTOWAĆ:
/// - Dodaj ten komponent na obiekt gracza (Player1 / Player2).
/// - Zmień 'Vertical Offset' (domyślnie 1.15f), aby podnieść lub obniżyć dymek nad obiektem interaktywnym.
/// - Zmień kolory tła i tekstu w sekcji 'Wygląd'.
/// </summary>
[RequireComponent(typeof(PlayerController))]
public class InteractionPromptUI : MonoBehaviour
{
    [Header("Pozycja i animacja")]
    [Tooltip("Wysokość (w jednostkach Unity) nad środkiem obiektu interaktywnego.")]
    [SerializeField] private float verticalOffset = 1.15f;

    [Tooltip("Lekkie falowanie dymku góra-dół.")]
    [Min(0f)]
    [SerializeField] private float bobAmplitude = 0.06f;

    [Min(0f)]
    [SerializeField] private float bobSpeed = 4.5f;

    [Header("Wygląd")]
    [SerializeField] private Color backgroundColor = new Color(0.07f, 0.09f, 0.14f, 0.88f);
    [SerializeField] private Color textColor = new Color(1f, 0.96f, 0.78f, 1f);
    [SerializeField] private int sortingOrder = 58;

    private PlayerController _player;
    private GameObject _canvasRoot;
    private RectTransform _panelRect;
    private Text _promptText;
    private Font _font;

    private void Awake()
    {
        _player = GetComponent<PlayerController>();
        _font = GameFontUtility.GetSemiBold();
        BuildWorldPrompt();
    }

    private void OnDestroy()
    {
        if (_canvasRoot != null)
        {
            Destroy(_canvasRoot);
        }
    }

    private void BuildWorldPrompt()
    {
        _canvasRoot = new GameObject($"{gameObject.name}_InteractPrompt");
        Canvas canvas = _canvasRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = sortingOrder;

        RectTransform canvasRt = _canvasRoot.GetComponent<RectTransform>();
        canvasRt.sizeDelta = new Vector2(360f, 52f);
        canvasRt.localScale = Vector3.one * 0.011f;

        GameObject panelObj = new GameObject("Panel");
        panelObj.transform.SetParent(_canvasRoot.transform, false);
        _panelRect = panelObj.AddComponent<RectTransform>();
        _panelRect.anchorMin = Vector2.zero;
        _panelRect.anchorMax = Vector2.one;
        _panelRect.offsetMin = Vector2.zero;
        _panelRect.offsetMax = Vector2.zero;

        Image bg = panelObj.AddComponent<Image>();
        bg.color = backgroundColor;
        bg.raycastTarget = false;

        GameObject textObj = new GameObject("Label");
        textObj.transform.SetParent(panelObj.transform, false);
        RectTransform textRt = textObj.AddComponent<RectTransform>();
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = new Vector2(10f, 4f);
        textRt.offsetMax = new Vector2(-10f, -4f);

        _promptText = textObj.AddComponent<Text>();
        _promptText.font = _font;
        _promptText.fontSize = 24;
        _promptText.alignment = TextAnchor.MiddleCenter;
        _promptText.color = textColor;
        _promptText.horizontalOverflow = HorizontalWrapMode.Overflow;
        _promptText.raycastTarget = false;

        _canvasRoot.SetActive(false);
    }

    private void LateUpdate()
    {
        if (_player == null || _canvasRoot == null) return;

        // Ukrywamy dymek, gdy gracz jest powalony lub w trakcie celowania z zablokowanym ruchem.
        if (_player.IsMovementLocked || _player.IsDowned)
        {
            if (_canvasRoot.activeSelf) _canvasRoot.SetActive(false);
            return;
        }

        IInteractable nearest = _player.FindNearestInteractable(out Transform targetTransform);
        if (nearest == null || targetTransform == null)
        {
            if (_canvasRoot.activeSelf) _canvasRoot.SetActive(false);
            return;
        }

        if (!_canvasRoot.activeSelf) _canvasRoot.SetActive(true);

        string keyHint = _player.HasGamepadConnected
            ? "Y"
            : _player.InteractKey.ToString();

        string actionLabel = string.IsNullOrEmpty(nearest.InteractionPrompt) ? L.Get("prompt.interact") : nearest.InteractionPrompt;
        _promptText.text = $"[{keyHint}] {actionLabel}";

        // Dopasowujemy szerokość dymku do długości tekstu, aby wyglądał schludnie (także przy opisach w Sklepie Noita).
        float preferredW = Mathf.Clamp(_promptText.preferredWidth + 36f, 150f, 600f);
        RectTransform canvasRt = _canvasRoot.GetComponent<RectTransform>();
        canvasRt.sizeDelta = new Vector2(preferredW, 48f);

        float bob = Mathf.Sin(Time.unscaledTime * bobSpeed) * bobAmplitude;
        // Jeśli obaj gracze stoją przy tym samym obiekcie, lekko rozsuwamy ich dymki w pionie.
        float playerStackOffset = _player.PlayerNumber == 2 ? 0.45f : 0f;

        Vector3 anchorPos = targetTransform.position;
        Collider2D col = targetTransform.GetComponent<Collider2D>();
        if (col != null)
        {
            anchorPos = new Vector3(col.bounds.center.x, col.bounds.max.y, 0f);
        }

        _canvasRoot.transform.position = anchorPos + new Vector3(0f, verticalOffset * 0.55f + bob + playerStackOffset, 0f);
    }
}
