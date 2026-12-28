using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;
using DarkTowerTron.Core.Services;

namespace DarkTowerTron.Core.AudioSystem
{
    public class AudioDebugUI : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private TMP_Dropdown _modeDropdown; // CHANGED: Replaces Toggle
        [SerializeField] private TMP_Dropdown _profileDropdown;
        [SerializeField] private Slider _intensitySlider;
        [SerializeField] private TextMeshProUGUI _statusText;

        [Header("Mixing Console")]
        // Order: 0=Bass, 1=Perc, 2=Melody, 3=Glitch
        [SerializeField] private Slider[] _stemSliders;

        [Header("Data")]
        [SerializeField] private List<MusicProfileSO> _allProfiles;

        private AudioService _audioService; // Cast directly to access debug methods

        private void Start()
        {
            if (ServiceLocator.TryGet<IAudioService>(out var svc))
                _audioService = svc as AudioService;

            // 1. Setup Mode Dropdown (Gameplay vs Debug)
            if (_modeDropdown != null)
            {
                _modeDropdown.ClearOptions();
                _modeDropdown.AddOptions(new List<string> { "GAMEPLAY (Logic)", "DEBUG (Manual)" });
                _modeDropdown.onValueChanged.AddListener(OnModeChanged);
            }

            // 2. Setup Profile Dropdown
            if (_profileDropdown != null)
            {
                _profileDropdown.ClearOptions();
                List<string> names = new List<string>();
                if (_allProfiles != null)
                {
                    foreach (var p in _allProfiles) names.Add(p != null ? p.name : "None");
                }
                _profileDropdown.AddOptions(names);
                _profileDropdown.onValueChanged.AddListener(OnProfileChanged);
            }

            // 3. Setup Sliders
            if (_intensitySlider != null)
            {
                _intensitySlider.onValueChanged.AddListener(OnIntensityChanged);
            }

            // 4. Setup Stem Sliders
            if (_stemSliders != null)
            {
                for (int i = 0; i < _stemSliders.Length; i++)
                {
                    if (_stemSliders[i] == null) continue;
                    int index = i; // Local copy for closure capture
                    _stemSliders[i].value = 1.0f; // Default to max
                    _stemSliders[i].onValueChanged.AddListener((val) => OnStemVolumeChanged(index, val));
                }
            }

            // 5. Initialize Defaults
            if (_modeDropdown != null) _modeDropdown.value = 0; // Default to Gameplay
            OnModeChanged(0);
        }

        private void OnModeChanged(int index)
        {
            // Index 0 = Gameplay (False), Index 1 = Debug (True)
            bool isDebug = (index == 1);

            if (_audioService != null)
            {
                _audioService.SetDebugMode(isDebug);
            }

            // Visual Feedback
            if (_intensitySlider != null) _intensitySlider.interactable = isDebug;
            if (_statusText != null)
            {
                _statusText.text = isDebug ? "MANUAL OVERRIDE ACTIVE" : "LISTENING TO GAMEPLAY...";
                _statusText.color = isDebug ? Color.red : Color.green;
            }
        }

        private void OnIntensityChanged(float value)
        {
            // Only update if we are actually in Debug mode
            if (_modeDropdown != null && _modeDropdown.value == 1 && _audioService != null)
            {
                _audioService.SetDebugIntensity(value);
            }
        }

        private void OnStemVolumeChanged(int index, float value)
        {
            if (_audioService is AudioService concreteService)
            {
                concreteService.SetStemVolumeOverride(index, value);
            }
        }

        private void OnProfileChanged(int index)
        {
            if (_audioService != null && _allProfiles != null && index >= 0 && index < _allProfiles.Count)
            {
                _audioService.PlayMusicProfile(_allProfiles[index]);
            }
        }
    }
}