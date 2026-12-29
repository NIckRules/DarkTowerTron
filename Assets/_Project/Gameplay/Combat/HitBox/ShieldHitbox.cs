using UnityEngine;
using DG.Tweening;
using DarkTowerTron.Core.AudioSystem;
using DarkTowerTron.Core.Events;
using DarkTowerTron.Core.Services;

namespace DarkTowerTron.Gameplay.Combat
{
    public class ShieldHitbox : BaseHitbox
    {
        [Header("Heat Mechanics")]
        public float maxHeat = 100f;
        public float coolDownRate = 2f;
        public float staggerToHeatMultiplier = 10f;

        public bool isBroken = false;

        [Header("Advanced Mechanics")]
        public bool reflectProjectiles = true;

        [Header("Visuals")]
        public Renderer shieldRenderer;
        public Color coldColor = new Color(0.5f, 0.5f, 0.5f, 1f);
        [ColorUsage(true, true)] public Color hotColor = new Color(1f, 0.2f, 0f, 1f);

        [Header("Feedback")]
        [SerializeField] private PopupTextEventChannelSO _popupEvent;
        public AudioClip breakClip;

        public float CurrentHeat => _currentHeat;
        public float HeatRatio => maxHeat > 0f ? Mathf.Clamp01(_currentHeat / maxHeat) : 1f;
        public bool IsOverheated => _currentHeat >= maxHeat;

        private float _currentHeat;
        private float _lastHitTime;
        private Collider _shieldCollider;
        private Vector3 _baseLocalScale = Vector3.one;

        private MaterialPropertyBlock _propBlock;
        private static readonly int BaseColorID = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorID = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorID = Shader.PropertyToID("_EmissionColor");

        protected override void Awake()
        {
            base.Awake();
            _shieldCollider = GetComponent<Collider>();
            _propBlock = new MaterialPropertyBlock();

            if (shieldRenderer != null)
                _baseLocalScale = shieldRenderer.transform.localScale;
        }

        private void OnEnable()
        {
            _currentHeat = 0f;
            isBroken = false;

            if (shieldRenderer != null)
            {
                shieldRenderer.enabled = true;
                shieldRenderer.transform.DOKill();
                shieldRenderer.transform.localScale = _baseLocalScale;
            }

            if (_shieldCollider != null)
                _shieldCollider.enabled = true;

            UpdateVisuals();
        }

        private void OnDisable()
        {
            if (shieldRenderer != null)
                shieldRenderer.transform.DOKill();
        }

        private void Update()
        {
            if (isBroken) return;

            if (_currentHeat > 0f && Time.time > _lastHitTime + 1.0f)
            {
                _currentHeat = Mathf.Max(0f, _currentHeat - coolDownRate * Time.deltaTime);
                UpdateVisuals();
            }
        }

        public override void TakeDamage(DamageInfo info)
        {
            if (_mainReceiver == null) return;

            if (isBroken)
            {
                base.TakeDamage(info);
                return;
            }

            _lastHitTime = Time.time;

            if (info.isRedirected)
            {
                BreakShield();
                return;
            }

            if (info.damageType == DamageType.Projectile || info.damageType == DamageType.Generic)
            {
                float heatAdded = info.damageAmount + (info.staggerAmount * staggerToHeatMultiplier);
                _currentHeat = Mathf.Min(maxHeat, _currentHeat + Mathf.Max(1f, heatAdded));

                if (shieldRenderer != null)
                {
                    shieldRenderer.transform.DOKill();
                    shieldRenderer.transform.localScale = _baseLocalScale;
                    shieldRenderer.transform.DOPunchScale(Vector3.one * 0.08f, 0.1f);
                }

                UpdateVisuals();

                if (reflectProjectiles && info.source != null && info.source.TryGetComponent<Projectile>(out var proj))
                {
                    proj.DeflectByEnemy(transform.forward);
                    // Claim ownership on the Guardian root so the deflected shot won't immediately hit the shield/body again.
                    proj.SetSource(_mainReceiver != null ? _mainReceiver.gameObject : gameObject);

                    _popupEvent?.RaiseEvent(transform.position, IsOverheated ? "OVERHEATED!" : "REFLECT");
                    return;
                }

                _popupEvent?.RaiseEvent(transform.position, IsOverheated ? "OVERHEATED!" : "DEFLECT");
                return;
            }

            if (info.damageType == DamageType.Melee)
            {
                if (IsOverheated)
                {
                    BreakShield();
                }
                else
                {
                    _popupEvent?.RaiseEvent(transform.position, "ARMORED");
                }
                return;
            }

            base.TakeDamage(info);
        }

        private void BreakShield()
        {
            isBroken = true;

            if (shieldRenderer != null)
            {
                shieldRenderer.transform.DOKill();
                shieldRenderer.enabled = false;
            }

            if (_shieldCollider != null)
                _shieldCollider.enabled = false;

            _popupEvent?.RaiseEvent(transform.position, "SHATTERED");

            if (breakClip != null && ServiceLocator.TryGet<IAudioService>(out var audio))
                audio.PlaySound(breakClip, transform.position, 1f);
        }

        private void UpdateVisuals()
        {
            if (shieldRenderer == null) return;
            if (_propBlock == null) _propBlock = new MaterialPropertyBlock();

            float t = HeatRatio;
            Color c = Color.Lerp(coldColor, hotColor, t);
            Color e = Color.Lerp(Color.black, hotColor, t) * (t * 2.5f);

            shieldRenderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(BaseColorID, c);
            _propBlock.SetColor(ColorID, c);
            _propBlock.SetColor(EmissionColorID, e);
            shieldRenderer.SetPropertyBlock(_propBlock);
        }
    }
}
