using UnityEngine;

namespace Drifty
{
    /// <summary>
    /// Lightweight mobile audio manager with pooled one-shot SFX sources, background music,
    /// and procedural per-car engine + tire drift screech synthesis with speed-boost pitch scaling.
    /// </summary>
    [DisallowMultipleComponent]
    public class AudioManager : MonoBehaviour
    {
        private const string MusicMutedKey = "Drifty_MusicMuted";
        private const string SfxMutedKey = "Drifty_SfxMuted";
        private const string MusicVolumeKey = "Drifty_MusicVolume";
        private const string SfxVolumeKey = "Drifty_SfxVolume";

        public static AudioManager Instance { get; private set; }

        [Header("Optional Custom Clips (Auto-Generated if Empty)")]
        [SerializeField] private AudioClip musicClip;
        [SerializeField] private AudioClip engineLoopClip;
        [SerializeField] private AudioClip driftScreechClip;
        [SerializeField] private AudioClip uiClickClip;
        [SerializeField] private AudioClip driftComboClip;
        [SerializeField] private AudioClip crashClip;

        [Header("Procedural Car Sound")]
        [SerializeField] private bool useProceduralVehicleAudio = true;
        [SerializeField] private CarSoundPreset defaultCarPreset = CarSoundPreset.Sports;

        [Header("Volumes")]
        [Range(0f, 1f)] [SerializeField] private float musicVolume = 0.45f;
        [Range(0f, 1f)] [SerializeField] private float sfxVolume = 0.85f;
        [Range(0f, 1f)] [SerializeField] private float engineMaxVolume = 0.42f;
        [Range(0f, 1f)] [SerializeField] private float driftMaxVolume = 0.52f;

        [Header("Vehicle Audio Tuning")]
        [SerializeField] private float loopFadeSpeed = 9f;

        [Header("Mobile Pool")]
        [SerializeField] private int sfxPoolSize = 6;

        public bool IsMusicMuted { get; private set; }
        public bool IsSfxMuted { get; private set; }
        public float MusicVolume => musicVolume;
        public float SfxVolume => sfxVolume;
        public CarSoundProfile ActiveProfile { get; private set; }

        private AudioSource _musicSource;
        private AudioSource _engineSource;
        private AudioSource _driftSource;
        private AudioSource[] _sfxPool;
        private int _sfxCursor;

        private AudioClip _generatedEngineClip;
        private AudioClip _generatedDriftClip;

        private float _targetEngineVolume;
        private float _targetEnginePitch = 1f;
        private float _targetDriftVolume;
        private float _targetDriftPitch = 1f;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(transform.root.gameObject);
            IsMusicMuted = PlayerPrefs.GetInt(MusicMutedKey, 0) == 1;
            IsSfxMuted = PlayerPrefs.GetInt(SfxMutedKey, 0) == 1;
            musicVolume = PlayerPrefs.GetFloat(MusicVolumeKey, musicVolume);
            sfxVolume = PlayerPrefs.GetFloat(SfxVolumeKey, sfxVolume);

            CreateAudioSources();
            ApplyCarSoundProfile(CarSoundProfile.FromPreset(defaultCarPreset));
            ApplyMuteStates();
        }

        private void Start()
        {
            if (musicClip != null)
            {
                PlayMusic(musicClip);
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float fade = 1f - Mathf.Exp(-loopFadeSpeed * dt);

            if (_engineSource != null)
            {
                _engineSource.volume = Mathf.Lerp(_engineSource.volume, IsSfxMuted ? 0f : _targetEngineVolume, fade);
                _engineSource.pitch = Mathf.Lerp(_engineSource.pitch, _targetEnginePitch, fade);
            }

            if (_driftSource != null)
            {
                _driftSource.volume = Mathf.Lerp(_driftSource.volume, IsSfxMuted ? 0f : _targetDriftVolume, fade);
                _driftSource.pitch = Mathf.Lerp(_driftSource.pitch, _targetDriftPitch, fade);
            }
        }

        private void OnDestroy()
        {
            DestroyGeneratedClips();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>
        /// Configures the active car's sound profile so different vehicles sound distinct.
        /// Regenerates the procedural engine & drift clips if custom clips are not overriding them.
        /// </summary>
        public void ApplyCarSoundProfile(CarSoundProfile profile)
        {
            ActiveProfile = profile;

            if (!useProceduralVehicleAudio)
            {
                return;
            }

            DestroyGeneratedClips();
            _generatedEngineClip = ProceduralCarAudio.CreateEngineLoopClip(profile);
            _generatedDriftClip = ProceduralCarAudio.CreateDriftScreechClip(profile);

            if (_engineSource != null && engineLoopClip == null)
            {
                bool wasPlaying = _engineSource.isPlaying;
                _engineSource.clip = _generatedEngineClip;
                if (wasPlaying) _engineSource.Play();
            }

            if (_driftSource != null && driftScreechClip == null)
            {
                bool wasPlaying = _driftSource.isPlaying;
                _driftSource.clip = _generatedDriftClip;
                if (wasPlaying) _driftSource.Play();
            }
        }

        public void PlayMusic(AudioClip clip, bool loop = true)
        {
            if (clip == null || _musicSource == null)
            {
                return;
            }

            if (_musicSource.clip == clip && _musicSource.isPlaying)
            {
                return;
            }

            _musicSource.clip = clip;
            _musicSource.loop = loop;
            _musicSource.volume = IsMusicMuted ? 0f : musicVolume;
            _musicSource.Play();
        }

        public void StopMusic()
        {
            if (_musicSource != null)
            {
                _musicSource.Stop();
            }
        }

        public void PlaySfx(AudioClip clip, float volumeScale = 1f, float pitchMin = 0.95f, float pitchMax = 1.05f)
        {
            if (IsSfxMuted || clip == null || _sfxPool == null || _sfxPool.Length == 0)
            {
                return;
            }

            AudioSource source = _sfxPool[_sfxCursor];
            _sfxCursor = (_sfxCursor + 1) % _sfxPool.Length;

            source.pitch = Random.Range(pitchMin, pitchMax);
            source.volume = sfxVolume * Mathf.Clamp01(volumeScale);
            source.PlayOneShot(clip);
        }

        public void PlayUiClick() => PlaySfx(uiClickClip, 0.8f, 0.98f, 1.02f);
        public void PlayDriftCombo() => PlaySfx(driftComboClip, 0.9f, 0.96f, 1.1f);
        public void PlayCrash() => PlaySfx(crashClip, 1f, 0.9f, 1.05f);

        /// <summary>
        /// Smoothly updates the looping engine audio from normalized speed (0..1) and optional boost (0..1).
        /// Higher boost raises both engine pitch and punch.
        /// </summary>
        public void UpdateEngineSound(float normalizedSpeed, float boostAmount = 0f, bool active = true)
        {
            AudioClip activeClip = engineLoopClip != null ? engineLoopClip : _generatedEngineClip;
            if (_engineSource == null || activeClip == null)
            {
                return;
            }

            float speedT = Mathf.Clamp01(normalizedSpeed);
            float boostT = Mathf.Clamp01(boostAmount);

            float baseVol = Mathf.Lerp(engineMaxVolume * 0.30f, engineMaxVolume, speedT);
            float boostedVol = baseVol * (1f + boostT * ActiveProfile.boostVolumeBonus);

            _targetEngineVolume = active ? Mathf.Clamp01(boostedVol * sfxVolume) : 0f;
            _targetEnginePitch = Mathf.Lerp(ActiveProfile.minEnginePitch, ActiveProfile.maxEnginePitch, speedT)
                               + boostT * ActiveProfile.boostPitchBonus;

            if (active && (!_engineSource.isPlaying || _engineSource.clip != activeClip))
            {
                _engineSource.clip = activeClip;
                _engineSource.Play();
            }
        }

        /// <summary>
        /// Smoothly updates the looping tire screech audio from normalized drift intensity (0..1).
        /// </summary>
        public void UpdateDriftSound(float driftIntensity, bool isZeroDrift = false)
        {
            AudioClip activeClip = driftScreechClip != null ? driftScreechClip : _generatedDriftClip;
            if (_driftSource == null || activeClip == null)
            {
                return;
            }

            float t = Mathf.Clamp01(driftIntensity);
            float intensityBoost = isZeroDrift ? 1.2f : 1f;
            _targetDriftVolume = t > 0.03f ? Mathf.Clamp01(t * driftMaxVolume * intensityBoost * sfxVolume) : 0f;
            _targetDriftPitch = Mathf.Lerp(ActiveProfile.minDriftPitch, ActiveProfile.maxDriftPitch, t)
                              + (isZeroDrift ? 0.12f : 0f);

            if (t > 0.03f && (!_driftSource.isPlaying || _driftSource.clip != activeClip))
            {
                _driftSource.clip = activeClip;
                _driftSource.Play();
            }
        }

        public void StopVehicleLoops()
        {
            _targetEngineVolume = 0f;
            _targetDriftVolume = 0f;
        }

        public void SetMusicVolume(float volume)
        {
            musicVolume = Mathf.Clamp01(volume);
            PlayerPrefs.SetFloat(MusicVolumeKey, musicVolume);
            PlayerPrefs.Save();
            ApplyMuteStates();
        }

        public void SetSfxVolume(float volume)
        {
            sfxVolume = Mathf.Clamp01(volume);
            PlayerPrefs.SetFloat(SfxVolumeKey, sfxVolume);
            PlayerPrefs.Save();
        }

        public void SetMusicMuted(bool muted)
        {
            IsMusicMuted = muted;
            PlayerPrefs.SetInt(MusicMutedKey, muted ? 1 : 0);
            PlayerPrefs.Save();
            ApplyMuteStates();
        }

        public void SetSfxMuted(bool muted)
        {
            IsSfxMuted = muted;
            PlayerPrefs.SetInt(SfxMutedKey, muted ? 1 : 0);
            PlayerPrefs.Save();
            ApplyMuteStates();
        }

        public void ToggleMusic() => SetMusicMuted(!IsMusicMuted);
        public void ToggleSfx() => SetSfxMuted(!IsSfxMuted);

        private void CreateAudioSources()
        {
            _musicSource = CreateChildSource("MusicSource", true);
            _engineSource = CreateChildSource("EngineSource", true);
            _driftSource = CreateChildSource("DriftSource", true);

            int count = Mathf.Clamp(sfxPoolSize, 2, 16);
            _sfxPool = new AudioSource[count];
            for (int i = 0; i < count; i++)
            {
                _sfxPool[i] = CreateChildSource($"SfxSource_{i}", false);
            }
        }

        private AudioSource CreateChildSource(string sourceName, bool loop)
        {
            GameObject child = new GameObject(sourceName);
            child.transform.SetParent(transform, false);

            AudioSource source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            return source;
        }

        private void ApplyMuteStates()
        {
            if (_musicSource != null)
            {
                _musicSource.volume = IsMusicMuted ? 0f : musicVolume;
            }
        }

        private void DestroyGeneratedClips()
        {
            if (_generatedEngineClip != null)
            {
                Destroy(_generatedEngineClip);
                _generatedEngineClip = null;
            }

            if (_generatedDriftClip != null)
            {
                Destroy(_generatedDriftClip);
                _generatedDriftClip = null;
            }
        }
    }
}
