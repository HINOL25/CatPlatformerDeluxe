using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Osobista aura świetlna kota (Player 1 Kuro = chłodny księżycowy błękit, Player 2 Shiro = ciepłe złoto).
/// Automatycznie tworzy i animuje komponent Point Light 2D (URP 2D) pod graczem oraz reaguje na strefy LightingZone2D.
///
/// JAK DZIAŁA:
/// - Domyślnie światło może być wyłączone ('lightEnabled = false') w słonecznych lokacjach, żeby nie przepalać kolorów.
/// - Gdy gracz wejdzie do strefy LightingZone2D z ustawionym 'PlayerLightBehavior.ForceOn' (np. ciemna jaskinia),
///   aura płynnie się rozjaśnia; po wyjściu płynnie przygasa z powrotem do ustawienia 'lightEnabled'.
/// - Działa indywidualnie dla każdego kota: w trybie Split-Screen kot w ciemnej jaskini świeci, a kot na słońcu nie.
/// - Rzuca realne cienie 2D za ścianami z ShadowCaster2D ('castShadows = true').
///
/// JAK EDYTOWAĆ:
/// - Zaznacz 'Light Enabled', jeśli kot ma świecić również poza ciemnymi strefami (w Inspektorze jako ON/OFF).
/// - Dopasuj 'Light Color', 'Max Intensity', 'Inner Radius' i 'Outer Radius' pod klimat gry.
/// - W kodzie/eventach możesz w każdej chwili wywołać SetLightEnabled(true/false).
/// </summary>
public class PlayerLightAura : MonoBehaviour
{
    [Header("Stan światła (ON/OFF w Inspektorze)")]
    [Tooltip("Domyślny stan światła kota poza strefami LightingZone2D (może być nadpisany przez strefę).")]
    [SerializeField] private bool lightEnabled = false;

    [Header("Wygląd i zasięg światła 2D")]
    [Tooltip("Jeśli true, automatycznie dobiera kolor pod numer gracza (P1 Kuro = błękit, P2 Shiro = złoto).")]
    [SerializeField] private bool autoColorByPlayerNumber = true;

    [SerializeField] private Color kuroLightColor = new Color(0.55f, 0.80f, 1.0f, 1f);
    [SerializeField] private Color shiroLightColor = new Color(1.0f, 0.90f, 0.62f, 1f);
    [SerializeField] private Color customLightColor = new Color(0.95f, 0.95f, 1f, 1f);

    [Min(0.1f)]
    [SerializeField] private float maxIntensity = 1.25f;

    [Min(0.2f)]
    [SerializeField] private float innerRadius = 1.5f;

    [Min(0.5f)]
    [SerializeField] private float outerRadius = 6.5f;

    [Range(0f, 1f)]
    [SerializeField] private float falloffIntensity = 0.55f;

    [Header("Cienie 2D i Animacja")]
    [SerializeField] private bool castShadows = true;

    [Range(0f, 1f)]
    [SerializeField] private float shadowStrength = 0.84f;

    [Tooltip("Szybkość płynnego zapalania i wygaszania światła przy przechodzeniu między strefami.")]
    [Min(0.5f)]
    [SerializeField] private float fadeSpeed = 4.5f;

    [Tooltip("Delikatne pulsowanie światła (oddech aury).")]
    [Min(0f)]
    [SerializeField] private float pulseAmplitude = 0.06f;

    [Min(0f)]
    [SerializeField] private float pulseSpeed = 2.4f;

    [Header("Stan w trakcie gry (tylko do odczytu)")]
    [SerializeField] private bool isEffectivelyOn;

    private Light2D _light2D;
    private PlayerController _player;
    private readonly List<LightingZone2D> _activeZones = new List<LightingZone2D>();
    private float _currentBlend;
    private float _currentRadiusMult = 1f;

    public bool LightEnabled
    {
        get => lightEnabled;
        set => lightEnabled = value;
    }

    public bool IsEffectivelyOn => isEffectivelyOn;

    public void SetLightEnabled(bool enabled)
    {
        lightEnabled = enabled;
    }

    public void RegisterZone(LightingZone2D zone)
    {
        if (zone != null && !_activeZones.Contains(zone))
        {
            _activeZones.Add(zone);
        }
    }

    public void UnregisterZone(LightingZone2D zone)
    {
        if (zone != null)
        {
            _activeZones.Remove(zone);
        }
    }

    private void Awake()
    {
        _player = GetComponent<PlayerController>();
        EnsureLight2D();
        EvaluateTargetState(out bool wantOn, out float radMult);
        isEffectivelyOn = wantOn;
        _currentBlend = wantOn ? 1f : 0f;
        _currentRadiusMult = radMult;
        ApplyLightValues(0f);
    }

    private void Update()
    {
        if (_light2D == null) return;

        // Czyścimy ewentualne usunięte strefy
        for (int i = _activeZones.Count - 1; i >= 0; i--)
        {
            if (_activeZones[i] == null || !_activeZones[i].isActiveAndEnabled)
            {
                _activeZones.RemoveAt(i);
            }
        }

        EvaluateTargetState(out bool wantOn, out float targetRadMult);
        isEffectivelyOn = wantOn;

        float dt = Time.deltaTime;
        float t = 1f - Mathf.Exp(-fadeSpeed * dt);
        _currentBlend = Mathf.Lerp(_currentBlend, wantOn ? 1f : 0f, t);
        if (!wantOn && _currentBlend < 0.005f) _currentBlend = 0f;
        if (wantOn && _currentBlend > 0.995f) _currentBlend = 1f;

        _currentRadiusMult = Mathf.Lerp(_currentRadiusMult, targetRadMult, t);
        ApplyLightValues(Time.time);
    }

    private void EvaluateTargetState(out bool wantOn, out float radiusMult)
    {
        wantOn = lightEnabled;
        radiusMult = 1f;

        LightingZone2D bestZone = null;
        int bestPriority = int.MinValue;

        for (int i = 0; i < _activeZones.Count; i++)
        {
            LightingZone2D z = _activeZones[i];
            if (z == null) continue;
            if (z.PlayerLightMode == LightingZone2D.PlayerLightBehavior.KeepDefault) continue;

            if (bestZone == null || z.Priority > bestPriority ||
                (z.Priority == bestPriority && z.AmbientIntensity < bestZone.AmbientIntensity))
            {
                bestZone = z;
                bestPriority = z.Priority;
            }
        }

        if (bestZone != null)
        {
            wantOn = bestZone.PlayerLightMode == LightingZone2D.PlayerLightBehavior.ForceOn;
            radiusMult = bestZone.PlayerLightRadiusMultiplier;
        }
    }

    private void ApplyLightValues(float time)
    {
        bool active = _currentBlend > 0.002f;
        if (_light2D.enabled != active)
        {
            _light2D.enabled = active;
        }

        if (!active) return;

        float pulse = pulseAmplitude > 0f ? 1f + Mathf.Sin(time * pulseSpeed) * pulseAmplitude : 1f;
        _light2D.intensity = maxIntensity * _currentBlend * pulse;
        _light2D.pointLightInnerRadius = innerRadius * _currentRadiusMult;
        _light2D.pointLightOuterRadius = outerRadius * _currentRadiusMult;
        _light2D.falloffIntensity = falloffIntensity;
        _light2D.shadowsEnabled = castShadows;
        _light2D.shadowIntensity = shadowStrength;
    }

    private void EnsureLight2D()
    {
        Transform existing = transform.Find("PlayerAuraLight2D");
        if (existing != null)
        {
            _light2D = existing.GetComponent<Light2D>();
        }

        if (_light2D == null)
        {
            GameObject go = new GameObject("PlayerAuraLight2D");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.1f, 0f);
            _light2D = go.AddComponent<Light2D>();
        }

        _light2D.lightType = Light2D.LightType.Point;
        _light2D.color = ResolveColor();
        _light2D.pointLightInnerRadius = innerRadius;
        _light2D.pointLightOuterRadius = outerRadius;
        _light2D.falloffIntensity = falloffIntensity;
        _light2D.shadowsEnabled = castShadows;
        _light2D.shadowIntensity = shadowStrength;
        _light2D.intensity = 0f;
    }

    private Color ResolveColor()
    {
        if (!autoColorByPlayerNumber || _player == null)
        {
            return customLightColor;
        }

        return _player.PlayerNumber == 1 ? kuroLightColor : shiroLightColor;
    }
}
