using UnityEngine;
using System.Collections.Generic;
using DarkTowerTron.Core.Data;
using DarkTowerTron.Core.Services;

namespace DarkTowerTron.Core.AudioSystem
{
    public class AudioService : MonoBehaviour, IAudioService
    {
        [Header("Modules")]
        [SerializeField] private MusicManager _musicManager;
        [SerializeField] private AudioSource _sfxSourcePrefab;

        [Header("Settings")]
        [SerializeField] private int _initialPoolSize = 10;

        [Header("Mixing")]
        [SerializeField] private UnityEngine.Audio.AudioMixerGroup _sfxMixerGroup;

        [Header("Dynamic State")]
        [Range(0f, 1f)] public float combatIntensity = 0f;
        [SerializeField] private float _intensityDecaySpeed = 0.2f;

        [Header("Debug / Testing")]
        [SerializeField] private bool _debugOverride = false;
        [Range(0f, 1f)] [SerializeField] private float _debugIntensity = 0f;

        private List<AudioSource> _sfxPool;
        private MusicProfileSO _activeProfile;

        // Default to 1.0 (Full Volume) for all 4 stems
        private float[] _debugStemOverrides = new float[] { 1f, 1f, 1f, 1f };
        private readonly float[] _layerVolumeBuffer = new float[4];

        private void Awake()
        {
            ServiceLocator.Register<IAudioService>(this);
            InitializePool();

            if (_musicManager == null)
                _musicManager = GetComponentInChildren<MusicManager>();
        }

        private void Update()
        {
            if (_musicManager != null && _activeProfile != null)
            {
                // 1. Calculate Intensity
                float targetIntensity = _debugOverride ? _debugIntensity : combatIntensity;
                if (!_debugOverride)
                    combatIntensity = Mathf.MoveTowards(combatIntensity, 0f, _intensityDecaySpeed * Time.deltaTime);

                // 2. Get Base Volumes from Profile (non-allocating)
                _activeProfile.FillLayerVolumes(targetIntensity, _layerVolumeBuffer);

                // 3. Apply Overrides (The Mixing Desk Logic)
                for (int i = 0; i < 4; i++)
                {
                    _layerVolumeBuffer[i] *= _debugStemOverrides[i];
                }

                // 4. Send to Manager
                _musicManager.SyncVolumes(_layerVolumeBuffer);
            }
        }

        private void OnDestroy()
        {
            ServiceLocator.Unregister<IAudioService>(this);
        }

        // --- IAudioService Music Implementation ---

        public void PlayMusicProfile(MusicProfileSO profile)
        {
            _activeProfile = profile;
            _musicManager?.PlayProfile(profile);
        }

        public void SetCombatIntensity(float value)
        {
            combatIntensity = Mathf.Max(combatIntensity, value);
        }

        public void StopMusic(float fadeDuration = 1f)
        {
            _musicManager?.StopMusic(fadeDuration);
        }

        // --- Debug Mode ---

        public void SetDebugMode(bool active)
        {
            _debugOverride = active;
            // When turning OFF debug, snap game intensity to 0 so we don't blast the player
            if (!active) combatIntensity = 0f;
        }

        public void SetDebugIntensity(float value)
        {
            _debugIntensity = value;
        }

        public void SetStemVolumeOverride(int stemIndex, float value)
        {
            if (stemIndex >= 0 && stemIndex < _debugStemOverrides.Length)
            {
                _debugStemOverrides[stemIndex] = value;
            }
        }

        // --- SFX Logic ---

        private void InitializePool()
        {
            _sfxPool = new List<AudioSource>();
            for (int i = 0; i < _initialPoolSize; i++) CreateNewSource();
        }

        private AudioSource CreateNewSource()
        {
            AudioSource source;
            if (_sfxSourcePrefab != null)
            {
                source = Instantiate(_sfxSourcePrefab, transform);
                if (source.outputAudioMixerGroup == null)
                    source.outputAudioMixerGroup = _sfxMixerGroup;
            }
            else
            {
                GameObject obj = new GameObject("SFX_Source");
                obj.transform.SetParent(transform);
                source = obj.AddComponent<AudioSource>();

                // Route to Mixer
                source.outputAudioMixerGroup = _sfxMixerGroup;

                // Isometric settings
                source.minDistance = 20f;
                source.maxDistance = 500f;
                source.rolloffMode = AudioRolloffMode.Linear;
            }

            source.gameObject.SetActive(false);
            _sfxPool.Add(source);
            return source;
        }

        private AudioSource GetFreeSource()
        {
            foreach (var s in _sfxPool) if (!s.gameObject.activeInHierarchy) return s;
            return CreateNewSource();
        }

        public void PlaySound(Object soundDef, Vector3 position = default, float volume = 1f)
        {
            if (soundDef == null) return;
            if (soundDef is SoundDef def) PlaySFX(def, position);
            else if (soundDef is AudioClip clip) PlaySFX(clip, position, volume);
        }

        public void PlaySFX(SoundDef sound, Vector3 position)
        {
            if (sound == null) return;
            AudioClip clip = sound.GetClip();
            if (clip == null) return;

            var source = GetFreeSource();
            source.transform.position = position;
            source.clip = clip;
            source.volume = sound.volume;
            source.pitch = sound.GetPitch();

            // Smart 2D/3D Blend
            Camera mainCam = Camera.main;
            float dist = mainCam != null ? Vector3.Distance(position, mainCam.transform.position) : 0f;
            source.spatialBlend = (mainCam == null || dist < 5f) ? 0f : 1f;

            float safePitch = Mathf.Max(0.01f, Mathf.Abs(source.pitch));

            source.gameObject.SetActive(true);
            source.Play();
            StartCoroutine(DisableSourceDelayed(source, clip.length / safePitch));
        }

        public void PlaySFX(AudioClip clip, Vector3 position, float volume = 1f)
        {
            if (clip == null) return;
            var source = GetFreeSource();
            source.transform.position = position;
            source.clip = clip;
            source.volume = volume;
            source.pitch = 1f;
            source.spatialBlend = 1f;
            source.gameObject.SetActive(true);
            source.Play();
            StartCoroutine(DisableSourceDelayed(source, clip.length));
        }

        private System.Collections.IEnumerator DisableSourceDelayed(AudioSource source, float delay)
        {
            yield return new WaitForSecondsRealtime(delay + 0.1f);
            if (source != null) source.gameObject.SetActive(false);
        }
    }
}