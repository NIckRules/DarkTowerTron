using UnityEngine;
using DG.Tweening;
using System.Collections;
using DarkTowerTron.Core.Data;
using DarkTowerTron.Core.Debugging;
using DarkTowerTron.Core.Services;
using DarkTowerTron.Gameplay.Combat;
using DarkTowerTron.Gameplay.Visuals;
using DarkTowerTron.Systems.Visuals; // Access IPaletteService

namespace DarkTowerTron.Gameplay.Enemies
{
    public class EnemyVisuals : MonoBehaviour
    {
        [Header("Configuration")]
        [Tooltip("Leave EMPTY to use the Global Palette.")]
        public PaletteDefinitionSO paletteOverride;

        [Tooltip("Defines timing and animation curves. Required.")]
        public EnemyVisualProfileSO profile;

        [Header("References")]
        [Tooltip("Assign all mesh parts here. If empty, auto-finds in children.")]
        [SerializeField] private Renderer[] _renderers;

        // Internal
        private MaterialPropertyBlock _propBlock;
        private static readonly int BaseColorID = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorID = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorID = Shader.PropertyToID("_EmissionColor");

        private PaletteReceiver _paletteReceiver;
        private ICombatTarget _combatTarget;
        private bool _colorsInitialized = false;

        private bool IsCurrentlyStaggered => _combatTarget != null && _combatTarget.IsStaggered;

        // State
        private Color[] _baseColors; // Snapshot of original colors per renderer
        private Color _staggerColor;
        private Color _hitColor;
        private Tween _flashTween;

        private void Awake()
        {
            // Auto-find if not assigned
            if (_renderers == null || _renderers.Length == 0)
                _renderers = GetComponentsInChildren<Renderer>();

            if (_renderers.Length == 0)
            {
                GameLogger.LogWarning(LogChannel.AI, $"[EnemyVisuals] No Renderers found on {name}", gameObject);
            }

            _paletteReceiver = GetComponent<PaletteReceiver>();
            _combatTarget = GetComponent<ICombatTarget>();
            _baseColors = new Color[_renderers.Length];
            _propBlock = new MaterialPropertyBlock();
        }

        private void OnEnable()
        {
            if (ServiceLocator.TryGet<IPaletteService>(out var service) && service != null)
            {
                service.OnPaletteChanged += HandlePaletteChanged;
            }
        }

        private void OnDisable()
        {
            if (ServiceLocator.TryGet<IPaletteService>(out var service) && service != null)
            {
                service.OnPaletteChanged -= HandlePaletteChanged;
            }
        }

        private void HandlePaletteChanged()
        {
            InitializeColors();
        }

        private void Start()
        {
            if (profile == null)
            {
                GameLogger.LogError(LogChannel.AI, $"[EnemyVisuals] Profile missing on {gameObject.name}.", gameObject);
                enabled = false;
                return;
            }

            if (!_colorsInitialized)
            {
                InitializeColors();
            }

            // Re-sync one frame later in case PaletteService.Start() applied the initial palette on frame 1.
            StartCoroutine(InitializeColorsNextFrame());
        }

        private IEnumerator InitializeColorsNextFrame()
        {
            yield return null; 
            InitializeColors();
        }

        public void InitializeColors()
        {
            if (_propBlock == null) _propBlock = new MaterialPropertyBlock();
            if (_baseColors == null || _baseColors.Length != _renderers.Length)
                _baseColors = new Color[_renderers.Length];

            // Ensure PaletteReceiver has populated MaterialPropertyBlocks before snapshotting (e.g. pooled OnSpawn before Start).
            if (_paletteReceiver != null)
            {
                _paletteReceiver.ManualRefresh();
            }

            // 1. Resolve Palette Settings
            PaletteDefinitionSO activePalette = paletteOverride;
            
            // Try to get Global Palette if override is missing
            if (activePalette == null && ServiceLocator.TryGet<IPaletteService>(out var service) && service != null)
            {
                activePalette = service.ActivePalette;
            }

            if (activePalette != null)
            {
                _staggerColor = activePalette.staggerColor;
                if (_staggerColor.a <= 0.01f) _staggerColor.a = 1f;
                _hitColor = activePalette.hitFlashColor;
                if (_hitColor.a <= 0.01f) _hitColor.a = 1f;
            }
            else
            {
                // Fallback Defaults
                _staggerColor = Color.yellow;
                _hitColor = Color.white;
            }

            // 2. Snapshot current state
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer r = _renderers[i];
                if (r == null) continue;

                Color resolvedColor = Color.white;
                bool found = false;

                if (_paletteReceiver != null)
                {
                    r.GetPropertyBlock(_propBlock);
                    if (!_propBlock.isEmpty)
                    {
                        Color baseProp = _propBlock.GetColor(BaseColorID);
                        Color colorProp = _propBlock.GetColor(ColorID);
                        if (baseProp != Color.clear)
                        {
                            resolvedColor = baseProp;
                            found = true;
                        }
                        else if (colorProp != Color.clear)
                        {
                            resolvedColor = colorProp;
                            found = true;
                        }
                    }
                }

                if (!found && r.sharedMaterial != null)
                {
                    if (r.sharedMaterial.HasProperty(BaseColorID))
                        resolvedColor = r.sharedMaterial.GetColor(BaseColorID);
                    else if (r.sharedMaterial.HasProperty(ColorID))
                        resolvedColor = r.sharedMaterial.GetColor(ColorID);
                }

                _baseColors[i] = resolvedColor;
            }

            _colorsInitialized = true;
            ApplyBaseColors();

            if (IsCurrentlyStaggered)
            {
                StartStaggerEffect();
            }
        }

        // --- VISUAL FX METHODS ---

        public void PlayHitFlash()
        {
            if (profile == null || IsCurrentlyStaggered) return;
            KillTween();

            // Flash all parts to pure White (or HitColor)
            SetAllColors(_hitColor);

            _flashTween = DOVirtual.DelayedCall(profile.hitFlashDuration, ResetVisuals);
        }

        public void StartStaggerEffect()
        {
            if (profile == null) return;
            if (!_colorsInitialized) InitializeColors();
            if (_staggerColor.a <= 0.01f) _staggerColor = Color.yellow;

            KillTween();
            // Apply stagger color immediately on frame 0 with HDR emission so flat Orbiters glow unmistakably
            SetAllColors(_staggerColor, emissionBoost: 1.6f);

            float lerpVal = 0f;
            _flashTween = DOTween.To(() => lerpVal, x => lerpVal = x, 1f, profile.staggerPulseDuration / 2f)
                .SetLoops(-1, LoopType.Yoyo)
                .SetEase(Ease.Linear)
                .OnUpdate(() =>
                {
                    Color c = Color.Lerp(_staggerColor, profile.dangerPulseColor, lerpVal);
                    SetAllColors(c, emissionBoost: 1.6f);
                });
        }

        public void StopStaggerEffect() => ResetVisuals();

        public void StartPrimingEffect()
        {
            if (profile == null) return;
            KillTween();

            float lerpVal = 0f;
            _flashTween = DOTween.To(() => lerpVal, x => lerpVal = x, 1f, 0.1f)
                .SetLoops(-1, LoopType.Yoyo)
                .SetEase(Ease.Linear)
                .OnUpdate(() =>
                {
                    // Pulse between Base Color[0] and Danger Color
                    Color baseC = GetBaseColorSafe(0);
                    Color c = Color.Lerp(baseC, profile.dangerPulseColor, lerpVal);
                    SetAllColors(c);
                });
        }

        public void StopPrimingEffect()
        {
            if (IsCurrentlyStaggered)
                StartStaggerEffect();
            else
                ResetVisuals();
        }

        public void ResetVisuals()
        {
            KillTween();

            if (!_colorsInitialized)
            {
                InitializeColors();
                return;
            }

            ApplyBaseColors();
        }

        private void ApplyBaseColors()
        {
            for (int i = 0; i < _renderers.Length; i++)
            {
                ApplyColorToRenderer(_renderers[i], _baseColors[i], emissionBoost: 0f);
            }
        }

        // --- HELPERS ---

        private void KillTween()
        {
            if (_flashTween != null && _flashTween.IsActive()) _flashTween.Kill();
        }

        private void SetAllColors(Color c, float emissionBoost = 0f)
        {
            for (int i = 0; i < _renderers.Length; i++)
            {
                ApplyColorToRenderer(_renderers[i], c, emissionBoost);
            }
        }

        private void ApplyColorToRenderer(Renderer r, Color c, float emissionBoost = 0f)
        {
            if (r == null) return;

            r.GetPropertyBlock(_propBlock);
            if (r.sharedMaterial != null && r.sharedMaterial.HasProperty(BaseColorID))
                _propBlock.SetColor(BaseColorID, c);
            else if (r.sharedMaterial != null && r.sharedMaterial.HasProperty(ColorID))
                _propBlock.SetColor(ColorID, c);
            else
                _propBlock.SetColor(BaseColorID, c);

            if (r.sharedMaterial != null && r.sharedMaterial.HasProperty(EmissionColorID))
            {
                _propBlock.SetColor(EmissionColorID, emissionBoost > 0f ? c * emissionBoost : Color.black);
            }

            r.SetPropertyBlock(_propBlock);
        }

        private Color GetBaseColorSafe(int index)
        {
            if (_baseColors != null && index < _baseColors.Length)
                return _baseColors[index];
            return Color.white;
        }

        private void OnDestroy()
        {
            KillTween();
        }
    }
}