using UnityEngine;
using System.Collections;
using DarkTowerTron.Core.Services;

namespace DarkTowerTron.Systems.TimeManagement
{
    public class TimeService : MonoBehaviour, ITimeService
    {
        private Coroutine _hitStopCoroutine;
        private float _preHitStopScale = 1f;

        private void Awake()
        {
            ServiceLocator.Register<ITimeService>(this);
        }

        private void OnDestroy()
        {
            ServiceLocator.Unregister<ITimeService>(this);
        }

        public void SetTimeScale(float scale)
        {
            if (_hitStopCoroutine != null)
            {
                StopCoroutine(_hitStopCoroutine);
                _hitStopCoroutine = null;
            }
            Time.timeScale = scale;
        }

        public void HitStop(float duration)
        {
            // Prevent HitStop if game is totally paused via Menu
            if (Time.timeScale == 0f || duration <= 0f) return;

            if (_hitStopCoroutine == null)
            {
                _preHitStopScale = Time.timeScale;
            }
            else
            {
                StopCoroutine(_hitStopCoroutine);
            }

            _hitStopCoroutine = StartCoroutine(HitStopRoutine(duration));
        }

        private IEnumerator HitStopRoutine(float duration)
        {
            Time.timeScale = 0.001f; // Almost zero (better than 0 for some physics calculations)

            yield return new WaitForSecondsRealtime(duration);

            Time.timeScale = _preHitStopScale;
            _hitStopCoroutine = null;
        }
    }
}