using UnityEngine;
using UnityEngine.Audio;
using DG.Tweening;

namespace DarkTowerTron.Core.AudioSystem
{
    public class MusicManager : MonoBehaviour
    {
        private const int LayerCount = 4;

        [Header("Configuration")]
        [SerializeField] private AudioMixerGroup _musicMixerGroup;
        [SerializeField] private float _crossfadeDuration = 0.8f;

        private AudioSource[][] _decks;
        private int _activeDeck = 0;
        private float _crossfadeProgress = 1f;
        private bool _isCrossfading = false;
        private MusicProfileSO _currentProfile;

        private void Awake() => InitializeDecks();

        private void InitializeDecks()
        {
            foreach (Transform child in transform) Destroy(child.gameObject);

            _decks = new AudioSource[2][];
            for (int d = 0; d < 2; d++)
            {
                _decks[d] = new AudioSource[LayerCount];
                string deckName = d == 0 ? "DeckA" : "DeckB";

                for (int i = 0; i < LayerCount; i++)
                {
                    GameObject child = new GameObject($"{deckName}_Stem_{((MusicLayer)i)}");
                    child.transform.SetParent(transform);

                    AudioSource source = child.AddComponent<AudioSource>();
                    source.outputAudioMixerGroup = _musicMixerGroup;
                    source.loop = true;
                    source.playOnAwake = false;
                    source.volume = 0f;
                    source.spatialBlend = 0f;

                    _decks[d][i] = source;
                }
            }
        }

        // 1. Load clips onto the inactive deck and schedule all stems together for seamless A/B crossfade
        public void PlayProfile(MusicProfileSO profile)
        {
            if (profile == null || profile == _currentProfile) return;
            _currentProfile = profile;

            if (_decks == null) InitializeDecks();

            int incomingDeck = 1 - _activeDeck;
            AudioSource[] incoming = _decks[incomingDeck];

            double startDspTime = AudioSettings.dspTime + 0.05;
            for (int i = 0; i < incoming.Length; i++)
            {
                AudioSource src = incoming[i];
                src.DOKill();
                src.Stop();
                src.clip = profile.GetClip(i);
                src.volume = 0f;

                if (src.clip != null)
                {
                    src.PlayScheduled(startDspTime);
                }
            }

            _activeDeck = incomingDeck;
            _crossfadeProgress = _crossfadeDuration > 0.001f ? 0f : 1f;
            _isCrossfading = _crossfadeProgress < 1f;

            if (!_isCrossfading)
            {
                StopDeck(_decks[1 - _activeDeck]);
            }
        }

        // 2. Apply Volumes (Called every frame by AudioService)
        public void SyncVolumes(float[] targetVolumes)
        {
            if (_decks == null || targetVolumes == null || targetVolumes.Length != LayerCount) return;

            if (_isCrossfading)
            {
                float step = _crossfadeDuration > 0.001f ? Time.unscaledDeltaTime / _crossfadeDuration : 1f;
                _crossfadeProgress = Mathf.Min(1f, _crossfadeProgress + step);
            }

            float activeWeight = _crossfadeProgress;
            float inactiveWeight = 1f - _crossfadeProgress;

            AudioSource[] active = _decks[_activeDeck];
            AudioSource[] outgoing = _decks[1 - _activeDeck];

            for (int i = 0; i < LayerCount; i++)
            {
                if (active[i] != null)
                {
                    float target = targetVolumes[i] * activeWeight;
                    active[i].volume = Mathf.Lerp(active[i].volume, target, Time.unscaledDeltaTime * 6f);
                }

                if (outgoing[i] != null && outgoing[i].isPlaying)
                {
                    outgoing[i].volume = Mathf.MoveTowards(outgoing[i].volume, 0f, Time.unscaledDeltaTime * (1f / Mathf.Max(0.1f, _crossfadeDuration)));
                    if (inactiveWeight <= 0.001f && outgoing[i].volume <= 0.001f)
                    {
                        outgoing[i].Stop();
                    }
                }
            }

            if (_isCrossfading && _crossfadeProgress >= 1f)
            {
                _isCrossfading = false;
                StopDeck(outgoing);
            }
        }

        public void StopMusic(float duration)
        {
            if (_decks == null) return;
            _isCrossfading = false;
            _currentProfile = null;

            for (int d = 0; d < _decks.Length; d++)
            {
                for (int i = 0; i < _decks[d].Length; i++)
                {
                    AudioSource source = _decks[d][i];
                    if (source == null) continue;
                    source.DOKill();
                    source.DOFade(0f, duration).OnComplete(() => source.Stop());
                }
            }
        }

        private static void StopDeck(AudioSource[] deck)
        {
            if (deck == null) return;
            for (int i = 0; i < deck.Length; i++)
            {
                if (deck[i] != null)
                {
                    deck[i].DOKill();
                    deck[i].volume = 0f;
                    deck[i].Stop();
                }
            }
        }
    }
}
