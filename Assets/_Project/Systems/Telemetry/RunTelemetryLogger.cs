using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using DarkTowerTron.Core.Data;
using DarkTowerTron.Core.Events;
using DarkTowerTron.Core.Input;
using DarkTowerTron.Gameplay.Combat;
using DarkTowerTron.Gameplay.Enemies;
using DarkTowerTron.Gameplay.Player;

namespace DarkTowerTron.Systems.Telemetry
{
    public class RunTelemetryLogger : MonoBehaviour
    {
        [Header("Optional Event Channels")]
        [SerializeField] private EnemyKilledEventChannelSO _enemyKilledEvent;
        [SerializeField] private VoidEventChannelSO _playerHitEvent;
        [SerializeField] private VoidEventChannelSO _playerDiedEvent;

        [Header("Sampling Settings")]
        public float sampleIntervalSeconds = 0.2f;
        public bool writeToDisk = true;
        public bool autoBindLoadedEventChannels = true;

        public bool IsRecording { get; private set; }
        public string LastOutputPath { get; private set; }
        public RunTelemetrySummary LastSummary { get; private set; }

        private PlayerController _player;
        private PlayerHealth _health;
        private PlayerEnergy _energy;
        private PlayerStats _stats;
        private IPlayerInput _subscribedInput;

        private StreamWriter _writer;
        private string _controllerId = "Unknown";
        private string _sceneName = "";
        private int _seed;

        private float _elapsed;
        private float _sampleTimer;
        private float _focusIntegral;
        private float _overdriveTime;
        private float _distanceTraveled;
        private float _stuckSeconds;
        private float _timeToFirstDeath = -1f;
        private Vector3 _lastPosition;

        private int _totalKills;
        private int _staggeredKills;
        private int _hitsTaken;
        private int _dashesUsed;
        private int _gloryKillsUsed;
        private int _watchdogViolations;
        private bool _channelsSubscribed;

        private void OnEnable()
        {
            SubscribeEventChannels();
        }

        private void OnDisable()
        {
            UnsubscribeEventChannels();
        }

        private void OnDestroy()
        {
            UnsubscribeEventChannels();
            UnsubscribeInput();
            CloseWriter();
        }

        public void BindEventChannels(
            EnemyKilledEventChannelSO enemyKilled,
            VoidEventChannelSO playerHit,
            VoidEventChannelSO playerDied)
        {
            UnsubscribeEventChannels();
            _enemyKilledEvent = enemyKilled;
            _playerHitEvent = playerHit;
            _playerDiedEvent = playerDied;
            SubscribeEventChannels();
        }

        private void EnsureEventChannelsBound()
        {
            UnsubscribeEventChannels();

            if (autoBindLoadedEventChannels)
            {
                if (_enemyKilledEvent == null)
                {
                    var killChannels = Resources.FindObjectsOfTypeAll<EnemyKilledEventChannelSO>();
                    if (killChannels != null && killChannels.Length > 0)
                        _enemyKilledEvent = killChannels[0];
                }

                if (_playerHitEvent == null || _playerDiedEvent == null)
                {
                    var voidChannels = Resources.FindObjectsOfTypeAll<VoidEventChannelSO>();
                    for (int i = 0; i < voidChannels.Length; i++)
                    {
                        var ch = voidChannels[i];
                        if (ch == null) continue;
                        if (_playerHitEvent == null && ch.name == "Event_PlayerHit") _playerHitEvent = ch;
                        if (_playerDiedEvent == null && ch.name == "Event_Player_Died") _playerDiedEvent = ch;
                    }
                }
            }

            SubscribeEventChannels();
        }

        private void SubscribeEventChannels()
        {
            if (_channelsSubscribed) return;
            if (_enemyKilledEvent != null) _enemyKilledEvent.OnEventRaised += OnEnemyKilledChannel;
            if (_playerHitEvent != null) _playerHitEvent.OnEventRaised += RecordPlayerHit;
            if (_playerDiedEvent != null) _playerDiedEvent.OnEventRaised += RecordPlayerDied;
            _channelsSubscribed = true;
        }

        private void UnsubscribeEventChannels()
        {
            if (!_channelsSubscribed) return;
            if (_enemyKilledEvent != null) _enemyKilledEvent.OnEventRaised -= OnEnemyKilledChannel;
            if (_playerHitEvent != null) _playerHitEvent.OnEventRaised -= RecordPlayerHit;
            if (_playerDiedEvent != null) _playerDiedEvent.OnEventRaised -= RecordPlayerDied;
            _channelsSubscribed = false;
        }

        public void BeginRun(PlayerController player, string controllerIdOverride = null, int seed = 0, string customOutputPath = null)
        {
            if (IsRecording)
            {
                EndRun(survived: _health == null || !_health.IsDead);
            }

            _player = player;
            _health = player != null ? player.GetComponent<PlayerHealth>() : null;
            _energy = player != null ? player.GetComponent<PlayerEnergy>() : null;
            _stats = player != null ? player.GetComponent<PlayerStats>() : null;

            _seed = seed;
            _sceneName = SceneManager.GetActiveScene().name;
            _controllerId = !string.IsNullOrWhiteSpace(controllerIdOverride)
                ? controllerIdOverride
                : (player != null && player.ActiveInput != null ? player.ActiveInput.ControllerId : "Unknown");

            _elapsed = 0f;
            _sampleTimer = 0f;
            _focusIntegral = 0f;
            _overdriveTime = 0f;
            _distanceTraveled = 0f;
            _stuckSeconds = 0f;
            _timeToFirstDeath = -1f;
            _totalKills = 0;
            _staggeredKills = 0;
            _hitsTaken = 0;
            _dashesUsed = 0;
            _gloryKillsUsed = 0;
            _watchdogViolations = 0;
            _lastPosition = player != null ? player.transform.position : Vector3.zero;

            EnsureEventChannelsBound();
            SubscribeInput(player != null ? player.ActiveInput : null);

            if (writeToDisk)
            {
                OpenWriter(customOutputPath);
            }

            IsRecording = true;

            WriteLine(new TelemetryHeader
            {
                type = "header",
                controllerId = _controllerId,
                sceneName = _sceneName,
                seed = _seed,
                startedUtc = DateTime.UtcNow.ToString("O")
            });
            EmitSample();
        }

        private void Update()
        {
            if (!IsRecording) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            _elapsed += dt;

            if (_player != null)
            {
                Vector3 currentPos = _player.transform.position;
                Vector3 delta = currentPos - _lastPosition;
                delta.y = 0f;
                if (!float.IsNaN(delta.x) && !float.IsNaN(delta.z) && !float.IsInfinity(delta.sqrMagnitude))
                {
                    _distanceTraveled += delta.magnitude;
                }
                _lastPosition = currentPos;
            }

            if (_energy != null)
            {
                _focusIntegral += _energy.CurrentFocus * dt;
            }

            if (_stats != null && _stats.IsOverdrive)
            {
                _overdriveTime += dt;
            }

            _sampleTimer += dt;
            if (_sampleTimer >= Mathf.Max(0.05f, sampleIntervalSeconds))
            {
                _sampleTimer = 0f;
                EmitSample();
            }
        }

        public void RecordEvent(string eventName, string detail = "")
        {
            if (!IsRecording) return;

            Vector3 pos = _player != null ? _player.transform.position : Vector3.zero;
            WriteLine(new TelemetryActionEvent
            {
                type = "event",
                t = _elapsed,
                eventName = eventName,
                detail = detail,
                posX = pos.x,
                posZ = pos.z
            });
        }

        public void RecordEnemyKilled(bool wasStaggered)
        {
            if (!IsRecording) return;
            _totalKills++;
            if (wasStaggered) _staggeredKills++;
            RecordEvent("EnemyKilled", wasStaggered ? "staggered" : "normal");
        }

        public void RecordPlayerHit()
        {
            if (!IsRecording) return;
            _hitsTaken++;
            RecordEvent("PlayerHit", _health != null ? $"grit={_health.CurrentGrit}" : "");
        }

        public void RecordPlayerDied()
        {
            if (!IsRecording) return;
            if (_timeToFirstDeath < 0f) _timeToFirstDeath = _elapsed;
            RecordEvent("PlayerDied");
        }

        public void AddStuckTime(float dt)
        {
            if (!IsRecording || dt <= 0f) return;
            _stuckSeconds += dt;
        }

        public void RecordWatchdogViolation(WatchdogViolation violation)
        {
            if (!IsRecording) return;
            _watchdogViolations++;
            RecordEvent("WatchdogViolation", $"{violation.category}:{violation.message}");
        }

        public RunTelemetrySummary EndRun(bool survived)
        {
            if (!IsRecording) return LastSummary;

            EmitSample();

            float duration = Mathf.Max(0f, _elapsed);
            if (!survived && _timeToFirstDeath < 0f) _timeToFirstDeath = duration;
            var summary = new RunTelemetrySummary
            {
                type = "summary",
                controllerId = _controllerId,
                sceneName = _sceneName,
                seed = _seed,
                durationSeconds = duration,
                survived = survived,
                timeToFirstDeath = _timeToFirstDeath,
                totalKills = _totalKills,
                staggeredKills = _staggeredKills,
                staggerKillRatio = _totalKills > 0 ? (float)_staggeredKills / _totalKills : 0f,
                hitsTaken = _hitsTaken,
                dashesUsed = _dashesUsed,
                gloryKillsUsed = _gloryKillsUsed,
                avgFocus = duration > 0f ? _focusIntegral / duration : 0f,
                overdriveUptimeRatio = duration > 0f ? _overdriveTime / duration : 0f,
                distanceTraveled = _distanceTraveled,
                stuckSeconds = _stuckSeconds,
                watchdogViolations = _watchdogViolations
            };

            WriteLine(summary);
            LastSummary = summary;
            IsRecording = false;

            UnsubscribeInput();
            CloseWriter();
            return summary;
        }

        private void EmitSample()
        {
            Vector3 pos = _player != null ? _player.transform.position : Vector3.zero;
            int activeEnemies = FindObjectsOfType<EnemyController>().Length;
            int activeProjectiles = FindObjectsOfType<Projectile>().Length;

            WriteLine(new TelemetrySample
            {
                type = "sample",
                t = _elapsed,
                posX = pos.x,
                posY = pos.y,
                posZ = pos.z,
                grit = _health != null ? _health.CurrentGrit : 0,
                maxGrit = _health != null ? _health.MaxGrit : 0,
                hasHull = _health != null && _health.HasHull,
                focus = _energy != null ? _energy.CurrentFocus : 0f,
                isOverdrive = _stats != null && _stats.IsOverdrive,
                activeEnemies = activeEnemies,
                activeProjectiles = activeProjectiles
            });
        }

        private void OnEnemyKilledChannel(Vector3 pos, EnemyStatsSO stats, bool rewardPlayer)
        {
            RecordEnemyKilled(rewardPlayer);
        }

        private void OnInputDash()
        {
            if (!IsRecording) return;
            _dashesUsed++;
            RecordEvent("Dash");
        }

        private void OnInputGloryKill()
        {
            if (!IsRecording) return;
            _gloryKillsUsed++;
            RecordEvent("GloryKill");
        }

        private void SubscribeInput(IPlayerInput input)
        {
            UnsubscribeInput();
            _subscribedInput = input;
            if (_subscribedInput != null)
            {
                _subscribedInput.OnDash += OnInputDash;
                _subscribedInput.OnGloryKill += OnInputGloryKill;
            }
        }

        private void UnsubscribeInput()
        {
            if (_subscribedInput != null)
            {
                _subscribedInput.OnDash -= OnInputDash;
                _subscribedInput.OnGloryKill -= OnInputGloryKill;
                _subscribedInput = null;
            }
        }

        private void OpenWriter(string customOutputPath)
        {
            CloseWriter();

            string path = customOutputPath;
            if (string.IsNullOrWhiteSpace(path))
            {
                string dir = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "Telemetry");
                string safeId = _controllerId.Replace(' ', '_');
                path = Path.Combine(dir, $"run_{DateTime.UtcNow:yyyyMMdd_HHmmssfff}_{safeId}.jsonl");
            }

            string parentDir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(parentDir))
            {
                Directory.CreateDirectory(parentDir);
            }

            _writer = new StreamWriter(path, append: false);
            _writer.AutoFlush = true;
            LastOutputPath = path;
        }

        private void CloseWriter()
        {
            if (_writer != null)
            {
                _writer.Flush();
                _writer.Dispose();
                _writer = null;
            }
        }

        private void WriteLine<T>(T payload)
        {
            if (_writer == null) return;
            _writer.WriteLine(JsonUtility.ToJson(payload, prettyPrint: false));
        }
    }
}
