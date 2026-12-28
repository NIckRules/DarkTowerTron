using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using DarkTowerTron.Gameplay.Player;

namespace DarkTowerTron.Systems.Telemetry
{
    public class SimulationMonitor : MonoBehaviour
    {
        [Header("Watchdog Thresholds")]
        public float stuckDistanceThreshold = 0.4f;
        public float stuckTimeThreshold = 2.0f;
        public float minValidY = -15f;
        public bool useBoundsCheck = false;
        public Bounds allowedBounds = new Bounds(Vector3.zero, new Vector3(100f, 40f, 100f));
        public bool failOnLogErrors = true;
        public int maxLoggedViolations = 50;

        [Header("Visual Snapshots")]
        public bool captureSnapshotsOnViolation = false;
        public Camera snapshotCamera;

        public IReadOnlyList<WatchdogViolation> Violations => _violations;
        public bool HasViolations => _violations.Count > 0;
        public int ErrorLogCount { get; private set; }
        public float TotalStuckSeconds { get; private set; }

        private readonly List<WatchdogViolation> _violations = new List<WatchdogViolation>();
        private PlayerController _player;
        private PlayerHealth _health;
        private PlayerDodge _dodge;
        private RunTelemetryLogger _telemetry;

        private bool _attached;
        private float _elapsed;
        private Vector3 _stuckAnchorPos;
        private float _stuckTimer;
        private bool _reportedCurrentStuck;
        private bool _reportedNaN;
        private bool _reportedVoid;
        private bool _reportedOOB;

        public void Attach(PlayerController player, RunTelemetryLogger telemetry = null)
        {
            Detach();

            _player = player;
            _health = player != null ? player.GetComponent<PlayerHealth>() : null;
            _dodge = player != null ? player.GetComponent<PlayerDodge>() : null;
            _telemetry = telemetry;

            _violations.Clear();
            ErrorLogCount = 0;
            TotalStuckSeconds = 0f;
            _elapsed = 0f;
            _stuckTimer = 0f;
            _reportedCurrentStuck = false;
            _reportedNaN = false;
            _reportedVoid = false;
            _reportedOOB = false;
            _stuckAnchorPos = player != null ? player.transform.position : Vector3.zero;

            Application.logMessageReceived += HandleLogMessage;
            _attached = true;
        }

        public void Detach()
        {
            if (!_attached) return;
            Application.logMessageReceived -= HandleLogMessage;
            _attached = false;
        }

        private void OnDestroy()
        {
            Detach();
        }

        private void Update()
        {
            if (!_attached || _player == null) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            _elapsed += dt;

            Vector3 pos = _player.transform.position;

            // 1. NaN check
            if (float.IsNaN(pos.x) || float.IsNaN(pos.y) || float.IsNaN(pos.z) ||
                float.IsInfinity(pos.x) || float.IsInfinity(pos.y) || float.IsInfinity(pos.z))
            {
                if (!_reportedNaN)
                {
                    _reportedNaN = true;
                    AddViolation("NaN", "Player position became NaN or Infinity.", Vector3.zero);
                }
                return;
            }
            _reportedNaN = false;

            // 2. Void fall check
            if (pos.y < minValidY)
            {
                if (!_reportedVoid)
                {
                    _reportedVoid = true;
                    AddViolation("VoidFall", $"Player fell below minValidY ({pos.y:F2} < {minValidY:F2}).", pos);
                }
            }
            else
            {
                _reportedVoid = false;
            }

            // 3. Bounds check
            if (useBoundsCheck && !allowedBounds.Contains(pos))
            {
                if (!_reportedOOB)
                {
                    _reportedOOB = true;
                    AddViolation("OutOfBounds", $"Player exited allowedBounds at {pos}.", pos);
                }
            }
            else
            {
                _reportedOOB = false;
            }

            // 4. Stuck detection
            bool isAlive = _health == null || !_health.IsDead;
            bool isDashing = _dodge != null && _dodge.IsDashing;
            bool wantsToMove = _player.ActiveInput != null && _player.ActiveInput.MoveInput.sqrMagnitude > 0.25f;

            if (isAlive && !isDashing && wantsToMove)
            {
                float dx = pos.x - _stuckAnchorPos.x;
                float dz = pos.z - _stuckAnchorPos.z;
                float horizDist = Mathf.Sqrt(dx * dx + dz * dz);

                if (horizDist < stuckDistanceThreshold)
                {
                    _stuckTimer += dt;
                    if (_stuckTimer >= stuckTimeThreshold)
                    {
                        TotalStuckSeconds += dt;
                        _telemetry?.AddStuckTime(dt);

                        if (!_reportedCurrentStuck)
                        {
                            _reportedCurrentStuck = true;
                            AddViolation("Stuck", $"Player moved < {stuckDistanceThreshold:F2}m for >= {stuckTimeThreshold:F2}s while pressing move.", pos);
                        }
                    }
                }
                else
                {
                    _stuckAnchorPos = pos;
                    _stuckTimer = 0f;
                    _reportedCurrentStuck = false;
                }
            }
            else
            {
                _stuckAnchorPos = pos;
                _stuckTimer = 0f;
                _reportedCurrentStuck = false;
            }
        }

        private void HandleLogMessage(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;

            ErrorLogCount++;
            if (failOnLogErrors)
            {
                Vector3 pos = _player != null ? _player.transform.position : Vector3.zero;
                AddViolation("LogError", condition, pos);
            }
        }

        private void AddViolation(string category, string message, Vector3 pos)
        {
            if (_violations.Count >= maxLoggedViolations) return;

            var violation = new WatchdogViolation
            {
                t = _elapsed,
                category = category,
                message = message,
                posX = pos.x,
                posY = pos.y,
                posZ = pos.z
            };

            _violations.Add(violation);
            _telemetry?.RecordWatchdogViolation(violation);

            if (captureSnapshotsOnViolation)
            {
                CaptureSnapshot($"{category}_{_violations.Count}");
            }
        }

        public string CaptureSnapshot(string label, string outputDir = null)
        {
            // Headless -nographics runs have no GPU device; skip cleanly without crashing.
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return null;

            Camera cam = snapshotCamera != null ? snapshotCamera : Camera.main;
            if (cam == null) return null;

            string dir = string.IsNullOrWhiteSpace(outputDir)
                ? Path.Combine(Directory.GetCurrentDirectory(), "Logs", "Telemetry", "Snapshots")
                : outputDir;
            Directory.CreateDirectory(dir);

            string safeLabel = string.IsNullOrWhiteSpace(label) ? "snapshot" : label.Replace(' ', '_');
            string path = Path.Combine(dir, $"{safeLabel}_{DateTime.UtcNow:yyyyMMdd_HHmmssfff}.png");

            const int width = 640;
            const int height = 360;
            var rt = new RenderTexture(width, height, 24);
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture previousTarget = cam.targetTexture;

            try
            {
                cam.targetTexture = rt;
                RenderTexture.active = rt;
                cam.Render();
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();

                File.WriteAllBytes(path, tex.EncodeToPNG());
                return path;
            }
            finally
            {
                cam.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                rt.Release();
                Destroy(rt);
                Destroy(tex);
            }
        }
    }
}
