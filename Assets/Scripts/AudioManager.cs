using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Typy efektów dźwiękowych (SFX) obsługiwanych przez AudioManager.
/// JAK EDYTOWAĆ: Aby dodać nowy dźwięk, dopisz wartość tutaj, dodaj pole AudioClip w AudioManager
/// oraz wpis w GetCustomClip() i GenerateFallbackClip().
/// </summary>
public enum SfxType
{
    Jump,
    DoubleJump,
    WallJump,
    Dash,
    Land,
    BowRelease,
    ArrowStick,
    ArrowDeflect,
    ArrowReflect,
    PlayerDamage,
    PlayerDowned,
    PlayerRevive,
    CheckpointActivate,
    EnemyHit,
    EnemyDie,
    ShieldBlock,
    BreakableWallSmash,
    JumpPadBounce,
    LeverToggle,
    MirrorRotate,
    TriggerActivate,
    CoinPickup,
    CoinDrop,
    AbilityUnlock,
    WindGust,
    UiClick,
    ShopBuy,
    ShopDenied,
    SaveComplete,
    HealPickup
}

/// <summary>
/// Centralny system Audio gry (Singleton): zarządza efektami dźwiękowymi (SFX), muzyką (eksploracja vs boss z płynnym crossfade)
/// oraz głośnością Master / SFX / Music (zapisywaną w PlayerPrefs).
///
/// JAK DZIAŁA:
/// - Każde wywołanie AudioManager.Play(SfxType.Jump) odtwarza przypisany w Inspektorze plik AudioClip.
/// - Jeśli w danym slocie nie podpięto jeszcze pliku .wav/.ogg, a 'useProceduralFallbackSfx' jest włączone,
///   system automatycznie generuje i cache'uje lekki, retro-pixelowy dźwięk syntetyczny, więc cała gra brzmi od razu!
/// - Używa puli 12 kanałów AudioSource (z delikatną losową zmianą wysokości pitch), dzięki czemu wiele jednoczesnych
///   dźwięków (np. 2 strzały i zbieranie monet w co-opie) nie ucina się nawzajem.
/// - Muzyka korzysta z 2 źródeł z płynnym przejściem (crossfade) między utworem eksploracyjnym a walką z bossem.
///
/// JAK EDYTOWAĆ:
/// - Zaznacz obiekt 'GameUI' (lub 'AudioManager') na scenie i przeciągnij własne pliki .wav/.ogg do odpowiednich pól!
/// - Aby wyłączyć syntetyczne dźwięki zastępcze, odznacz 'Use Procedural Fallback Sfx'.
/// - Wywołaj AudioManager.PlayBossMusic() przy wejściu na arenę bossa i AudioManager.PlayExplorationMusic() po walce.
/// </summary>
public class AudioManager : MonoBehaviour
{
    private const string PrefMaster = "Audio_MasterVol";
    private const string PrefSfx = "Audio_SfxVol";
    private const string PrefMusic = "Audio_MusicVol";

    private static AudioManager _instance;

    [Header("Głośność (0.0 - 1.0)")]
    [Range(0f, 1f)]
    [SerializeField] private float masterVolume = 0.85f;

    [Range(0f, 1f)]
    [SerializeField] private float sfxVolume = 0.85f;

    [Range(0f, 1f)]
    [SerializeField] private float musicVolume = 0.55f;

    [Header("Ustawienia ogólne")]
    [Tooltip("Jeśli true, dla pustych slotów AudioClip odtwarza lekkie proceduralne dźwięki retro (zastępcze).")]
    [SerializeField] private bool useProceduralFallbackSfx = true;

    [Tooltip("Maksymalna liczba jednoczesnych kanałów SFX.")]
    [Range(4, 24)]
    [SerializeField] private int sfxChannelCount = 12;

    [Tooltip("Czas płynnego przejścia (crossfade) między muzyką eksploracji a muzyką bossa.")]
    [Min(0.1f)]
    [SerializeField] private float musicCrossfadeDuration = 1.2f;

    [Header("Muzyka (opcjonalne pliki AudioClip)")]
    [SerializeField] private AudioClip explorationMusic;
    [SerializeField] private AudioClip bossMusic;
    [SerializeField] private bool playExplorationMusicOnStart = true;

    [Header("Własne SFX — Ruch i Łuk (opcjonalne)")]
    [SerializeField] private AudioClip sfxJump;
    [SerializeField] private AudioClip sfxDoubleJump;
    [SerializeField] private AudioClip sfxWallJump;
    [SerializeField] private AudioClip sfxDash;
    [SerializeField] private AudioClip sfxLand;
    [SerializeField] private AudioClip sfxBowRelease;
    [SerializeField] private AudioClip sfxArrowStick;
    [SerializeField] private AudioClip sfxArrowDeflect;
    [SerializeField] private AudioClip sfxArrowReflect;

    [Header("Własne SFX — Walka i Przeżycie (opcjonalne)")]
    [SerializeField] private AudioClip sfxPlayerDamage;
    [SerializeField] private AudioClip sfxPlayerDowned;
    [SerializeField] private AudioClip sfxPlayerRevive;
    [SerializeField] private AudioClip sfxCheckpointActivate;
    [SerializeField] private AudioClip sfxEnemyHit;
    [SerializeField] private AudioClip sfxEnemyDie;
    [SerializeField] private AudioClip sfxShieldBlock;

    [Header("Własne SFX — Środowisko i UI (opcjonalne)")]
    [SerializeField] private AudioClip sfxBreakableWallSmash;
    [SerializeField] private AudioClip sfxJumpPadBounce;
    [SerializeField] private AudioClip sfxLeverToggle;
    [SerializeField] private AudioClip sfxMirrorRotate;
    [SerializeField] private AudioClip sfxTriggerActivate;
    [SerializeField] private AudioClip sfxCoinPickup;
    [SerializeField] private AudioClip sfxCoinDrop;
    [SerializeField] private AudioClip sfxAbilityUnlock;
    [SerializeField] private AudioClip sfxWindGust;
    [SerializeField] private AudioClip sfxUiClick;
    [SerializeField] private AudioClip sfxShopBuy;
    [SerializeField] private AudioClip sfxShopDenied;
    [SerializeField] private AudioClip sfxSaveComplete;
    [SerializeField] private AudioClip sfxHealPickup;

    private AudioSource[] _sfxPool;
    private int _nextChannel;

    private AudioSource _musicSourceA;
    private AudioSource _musicSourceB;
    private bool _usingSourceA = true;
    private float _crossfadeT = 1f;

    private readonly Dictionary<SfxType, AudioClip> _proceduralCache = new Dictionary<SfxType, AudioClip>();

    public static AudioManager Instance => EnsureInstance();

    public float MasterVolume
    {
        get => masterVolume;
        set
        {
            masterVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(PrefMaster, masterVolume);
            ApplyMusicVolumes();
        }
    }

    public float SfxVolume
    {
        get => sfxVolume;
        set
        {
            sfxVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(PrefSfx, sfxVolume);
        }
    }

    public float MusicVolume
    {
        get => musicVolume;
        set
        {
            musicVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(PrefMusic, musicVolume);
            ApplyMusicVolumes();
        }
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(this);
            return;
        }

        _instance = this;
        LoadSavedVolumes();
        InitAudioSources();
    }

    private void Start()
    {
        if (playExplorationMusicOnStart && explorationMusic != null)
        {
            CrossfadeToMusic(explorationMusic);
        }
    }

    private void Update()
    {
        if (_crossfadeT < 1f)
        {
            _crossfadeT = Mathf.MoveTowards(_crossfadeT, 1f, Time.unscaledDeltaTime / Mathf.Max(0.1f, musicCrossfadeDuration));
            ApplyMusicVolumes();
        }
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            _instance = null;
        }

        foreach (var kv in _proceduralCache)
        {
            if (kv.Value != null) Destroy(kv.Value);
        }
        _proceduralCache.Clear();
    }

    /// <summary>
    /// Odtwarza wybrany efekt dźwiękowy (SFX) z opcjonalnym mnożnikiem głośności i losowaniem tonu (pitch).
    /// </summary>
    public static void Play(SfxType type, float volumeScale = 1f, float pitchJitter = 0.06f)
    {
        AudioManager mgr = EnsureInstance();
        if (mgr != null)
        {
            mgr.PlayInternal(type, volumeScale, pitchJitter);
        }
    }

    public static void PlayExplorationMusic()
    {
        AudioManager mgr = EnsureInstance();
        if (mgr != null && mgr.explorationMusic != null)
        {
            mgr.CrossfadeToMusic(mgr.explorationMusic);
        }
    }

    public static void PlayBossMusic()
    {
        AudioManager mgr = EnsureInstance();
        if (mgr != null && mgr.bossMusic != null)
        {
            mgr.CrossfadeToMusic(mgr.bossMusic);
        }
    }

    public static void StopMusic()
    {
        if (_instance == null) return;
        if (_instance._musicSourceA != null) _instance._musicSourceA.Stop();
        if (_instance._musicSourceB != null) _instance._musicSourceB.Stop();
    }

    private static AudioManager EnsureInstance()
    {
        if (_instance != null) return _instance;
        _instance = FindFirstObjectByType<AudioManager>();
        if (_instance != null) return _instance;

        GameObject go = new GameObject("AudioManager");
        _instance = go.AddComponent<AudioManager>();
        return _instance;
    }

    private void LoadSavedVolumes()
    {
        if (PlayerPrefs.HasKey(PrefMaster)) masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMaster, masterVolume));
        if (PlayerPrefs.HasKey(PrefSfx)) sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefSfx, sfxVolume));
        if (PlayerPrefs.HasKey(PrefMusic)) musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMusic, musicVolume));
    }

    private void InitAudioSources()
    {
        _sfxPool = new AudioSource[sfxChannelCount];
        for (int i = 0; i < sfxChannelCount; i++)
        {
            AudioSource src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            _sfxPool[i] = src;
        }

        _musicSourceA = gameObject.AddComponent<AudioSource>();
        _musicSourceA.playOnAwake = false;
        _musicSourceA.loop = true;
        _musicSourceA.spatialBlend = 0f;

        _musicSourceB = gameObject.AddComponent<AudioSource>();
        _musicSourceB.playOnAwake = false;
        _musicSourceB.loop = true;
        _musicSourceB.spatialBlend = 0f;
    }

    private void PlayInternal(SfxType type, float volumeScale, float pitchJitter)
    {
        float vol = masterVolume * sfxVolume * Mathf.Clamp01(volumeScale);
        if (vol <= 0.001f || _sfxPool == null || _sfxPool.Length == 0) return;

        AudioClip clip = GetCustomClip(type);
        if (clip == null && useProceduralFallbackSfx)
        {
            clip = GetOrCreateProceduralClip(type);
        }

        if (clip == null) return;

        AudioSource src = _sfxPool[_nextChannel];
        _nextChannel = (_nextChannel + 1) % _sfxPool.Length;

        src.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
        src.PlayOneShot(clip, vol);
    }

    public void CrossfadeToMusic(AudioClip targetClip)
    {
        if (targetClip == null) return;

        AudioSource active = _usingSourceA ? _musicSourceA : _musicSourceB;
        if (active.isPlaying && active.clip == targetClip) return;

        _usingSourceA = !_usingSourceA;
        AudioSource incoming = _usingSourceA ? _musicSourceA : _musicSourceB;
        incoming.clip = targetClip;
        incoming.volume = 0f;
        incoming.Play();
        _crossfadeT = 0f;
    }

    private void ApplyMusicVolumes()
    {
        float targetVol = masterVolume * musicVolume;
        AudioSource incoming = _usingSourceA ? _musicSourceA : _musicSourceB;
        AudioSource outgoing = _usingSourceA ? _musicSourceB : _musicSourceA;

        if (incoming != null) incoming.volume = targetVol * _crossfadeT;
        if (outgoing != null)
        {
            outgoing.volume = targetVol * (1f - _crossfadeT);
            if (_crossfadeT >= 1f && outgoing.isPlaying) outgoing.Stop();
        }
    }

    private AudioClip GetCustomClip(SfxType type)
    {
        switch (type)
        {
            case SfxType.Jump: return sfxJump;
            case SfxType.DoubleJump: return sfxDoubleJump;
            case SfxType.WallJump: return sfxWallJump;
            case SfxType.Dash: return sfxDash;
            case SfxType.Land: return sfxLand;
            case SfxType.BowRelease: return sfxBowRelease;
            case SfxType.ArrowStick: return sfxArrowStick;
            case SfxType.ArrowDeflect: return sfxArrowDeflect;
            case SfxType.ArrowReflect: return sfxArrowReflect;
            case SfxType.PlayerDamage: return sfxPlayerDamage;
            case SfxType.PlayerDowned: return sfxPlayerDowned;
            case SfxType.PlayerRevive: return sfxPlayerRevive;
            case SfxType.CheckpointActivate: return sfxCheckpointActivate;
            case SfxType.EnemyHit: return sfxEnemyHit;
            case SfxType.EnemyDie: return sfxEnemyDie;
            case SfxType.ShieldBlock: return sfxShieldBlock;
            case SfxType.BreakableWallSmash: return sfxBreakableWallSmash;
            case SfxType.JumpPadBounce: return sfxJumpPadBounce;
            case SfxType.LeverToggle: return sfxLeverToggle;
            case SfxType.MirrorRotate: return sfxMirrorRotate;
            case SfxType.TriggerActivate: return sfxTriggerActivate;
            case SfxType.CoinPickup: return sfxCoinPickup;
            case SfxType.CoinDrop: return sfxCoinDrop;
            case SfxType.AbilityUnlock: return sfxAbilityUnlock;
            case SfxType.WindGust: return sfxWindGust;
            case SfxType.UiClick: return sfxUiClick;
            case SfxType.ShopBuy: return sfxShopBuy;
            case SfxType.ShopDenied: return sfxShopDenied;
            case SfxType.SaveComplete: return sfxSaveComplete;
            case SfxType.HealPickup: return sfxHealPickup;
            default: return null;
        }
    }

    // -------------------------------------------------------------------------
    // Syntezator zastępczych dźwięków retro (używany tylko, gdy slot AudioClip jest pusty)
    // -------------------------------------------------------------------------

    private AudioClip GetOrCreateProceduralClip(SfxType type)
    {
        if (_proceduralCache.TryGetValue(type, out AudioClip cached) && cached != null)
        {
            return cached;
        }

        AudioClip generated = GenerateFallbackClip(type);
        _proceduralCache[type] = generated;
        return generated;
    }

    private AudioClip GenerateFallbackClip(SfxType type)
    {
        switch (type)
        {
            case SfxType.Jump: return SynthSweep("SFX_Jump", 0.11f, 240f, 520f, 0.35f, WaveKind.Triangle);
            case SfxType.DoubleJump: return SynthSweep("SFX_DoubleJump", 0.13f, 360f, 760f, 0.35f, WaveKind.Triangle);
            case SfxType.WallJump: return SynthSweep("SFX_WallJump", 0.11f, 300f, 640f, 0.35f, WaveKind.Square);
            case SfxType.Dash: return SynthNoiseSweep("SFX_Dash", 0.14f, 450f, 160f, 0.35f);
            case SfxType.Land: return SynthNoiseSweep("SFX_Land", 0.07f, 140f, 70f, 0.22f);
            case SfxType.BowRelease: return SynthSweep("SFX_Bow", 0.10f, 520f, 220f, 0.32f, WaveKind.Triangle);
            case SfxType.ArrowStick: return SynthSweep("SFX_Stick", 0.08f, 190f, 95f, 0.42f, WaveKind.Square);
            case SfxType.ArrowDeflect: return SynthSweep("SFX_Deflect", 0.09f, 920f, 640f, 0.25f, WaveKind.Square);
            case SfxType.ArrowReflect: return SynthSweep("SFX_Reflect", 0.14f, 880f, 1320f, 0.32f, WaveKind.Sine);
            case SfxType.PlayerDamage: return SynthNoiseSweep("SFX_Hurt", 0.20f, 220f, 75f, 0.48f);
            case SfxType.PlayerDowned: return SynthSweep("SFX_Downed", 0.35f, 340f, 110f, 0.40f, WaveKind.Saw);
            case SfxType.PlayerRevive: return SynthArpeggio("SFX_Revive", new[] { 440f, 554f, 659f, 880f }, 0.08f, 0.35f);
            case SfxType.CheckpointActivate: return SynthArpeggio("SFX_Checkpoint", new[] { 523f, 659f, 784f }, 0.09f, 0.32f);
            case SfxType.EnemyHit: return SynthNoiseSweep("SFX_EnemyHit", 0.11f, 320f, 130f, 0.38f);
            case SfxType.EnemyDie: return SynthNoiseSweep("SFX_EnemyDie", 0.28f, 260f, 60f, 0.42f);
            case SfxType.ShieldBlock: return SynthSweep("SFX_Shield", 0.12f, 1180f, 720f, 0.34f, WaveKind.Square);
            case SfxType.BreakableWallSmash: return SynthNoiseSweep("SFX_WallSmash", 0.24f, 180f, 55f, 0.50f);
            case SfxType.JumpPadBounce: return SynthSweep("SFX_JumpPad", 0.22f, 210f, 820f, 0.40f, WaveKind.Sine);
            case SfxType.LeverToggle: return SynthSweep("SFX_Lever", 0.08f, 380f, 540f, 0.32f, WaveKind.Square);
            case SfxType.MirrorRotate: return SynthSweep("SFX_Mirror", 0.10f, 600f, 820f, 0.26f, WaveKind.Sine);
            case SfxType.TriggerActivate: return SynthArpeggio("SFX_Trigger", new[] { 587f, 880f }, 0.07f, 0.30f);
            case SfxType.CoinPickup: return SynthArpeggio("SFX_Coin", new[] { 987f, 1318f }, 0.06f, 0.28f);
            case SfxType.CoinDrop: return SynthSweep("SFX_CoinDrop", 0.07f, 1100f, 760f, 0.20f, WaveKind.Sine);
            case SfxType.AbilityUnlock: return SynthArpeggio("SFX_Unlock", new[] { 392f, 494f, 587f, 784f, 987f }, 0.08f, 0.36f);
            case SfxType.WindGust: return SynthNoiseSweep("SFX_Wind", 0.32f, 300f, 500f, 0.22f);
            case SfxType.UiClick: return SynthSweep("SFX_UiClick", 0.05f, 680f, 840f, 0.25f, WaveKind.Triangle);
            case SfxType.ShopBuy: return SynthArpeggio("SFX_ShopBuy", new[] { 587f, 784f, 1046f, 1318f }, 0.065f, 0.36f);
            case SfxType.ShopDenied: return SynthSweep("SFX_ShopDenied", 0.18f, 210f, 115f, 0.38f, WaveKind.Saw);
            case SfxType.SaveComplete: return SynthArpeggio("SFX_Save", new[] { 659f, 987f }, 0.07f, 0.22f);
            case SfxType.HealPickup: return SynthArpeggio("SFX_Heal", new[] { 523f, 659f, 784f, 1046f }, 0.06f, 0.32f);
            default: return null;
        }
    }

    private enum WaveKind { Sine, Square, Triangle, Saw }

    private AudioClip SynthSweep(string clipName, float duration, float startHz, float endHz, float gain, WaveKind wave)
    {
        const int sampleRate = 22050;
        int samples = Mathf.Max(256, Mathf.RoundToInt(sampleRate * duration));
        float[] data = new float[samples];
        float phase = 0f;

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / samples;
            float hz = Mathf.Lerp(startHz, endHz, t);
            phase += (2f * Mathf.PI * hz) / sampleRate;
            float env = (1f - t) * (1f - t);
            float sample = EvaluateWave(phase, wave);
            data[i] = sample * env * gain;
        }

        AudioClip clip = AudioClip.Create(clipName, samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private AudioClip SynthNoiseSweep(string clipName, float duration, float startHz, float endHz, float gain)
    {
        const int sampleRate = 22050;
        int samples = Mathf.Max(256, Mathf.RoundToInt(sampleRate * duration));
        float[] data = new float[samples];
        float phase = 0f;
        System.Random rng = new System.Random(clipName.GetHashCode());

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / samples;
            float hz = Mathf.Lerp(startHz, endHz, t);
            phase += (2f * Mathf.PI * hz) / sampleRate;
            float env = 1f - t;
            float tone = Mathf.Sin(phase) * 0.45f;
            float noise = ((float)rng.NextDouble() * 2f - 1f) * 0.55f;
            data[i] = (tone + noise) * env * gain;
        }

        AudioClip clip = AudioClip.Create(clipName, samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private AudioClip SynthArpeggio(string clipName, float[] notesHz, float noteDuration, float gain)
    {
        const int sampleRate = 22050;
        int noteSamples = Mathf.Max(256, Mathf.RoundToInt(sampleRate * noteDuration));
        int totalSamples = noteSamples * notesHz.Length;
        float[] data = new float[totalSamples];

        for (int n = 0; n < notesHz.Length; n++)
        {
            float phase = 0f;
            float hz = notesHz[n];
            for (int i = 0; i < noteSamples; i++)
            {
                float t = (float)i / noteSamples;
                phase += (2f * Mathf.PI * hz) / sampleRate;
                float env = Mathf.Sin(Mathf.Min(1f, t * 8f) * Mathf.PI * 0.5f) * (1f - t * 0.7f);
                data[n * noteSamples + i] = EvaluateWave(phase, WaveKind.Triangle) * env * gain;
            }
        }

        AudioClip clip = AudioClip.Create(clipName, totalSamples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private float EvaluateWave(float phase, WaveKind wave)
    {
        switch (wave)
        {
            case WaveKind.Square: return Mathf.Sin(phase) >= 0f ? 1f : -1f;
            case WaveKind.Triangle: return Mathf.Asin(Mathf.Sin(phase)) * (2f / Mathf.PI);
            case WaveKind.Saw: return 2f * ((phase / (2f * Mathf.PI)) % 1f) - 1f;
            default: return Mathf.Sin(phase);
        }
    }
}
