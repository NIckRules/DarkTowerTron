using System;
using System.Collections.Generic;
using UnityEngine;
using DarkTowerTron.Core;
using DarkTowerTron.Core.Input;
using DarkTowerTron.Core.Services;
using DarkTowerTron.Gameplay.Combat;
using DarkTowerTron.Gameplay.Environment;
using DarkTowerTron.Systems.Waves;

namespace DarkTowerTron.Gameplay.Player.Bot
{
    public class BotInputSource : MonoBehaviour, IPlayerInput
    {
        public BotPersonaConfig config = new BotPersonaConfig();
        public List<Vector3> waypoints = new List<Vector3>();

        public string ControllerId => $"Bot_{config.persona}";
        public Vector2 MoveInput { get; private set; }
        public Vector3 LookDirection { get; private set; } = Vector3.forward;
        public bool FirePrimary { get; private set; }
        public bool FireSecondary { get; private set; }

        public event Action OnDash;
        public event Action OnGloryKill;

        public bool HasCompletedWaypoints { get; private set; }
        public int CurrentWaypointIndex { get; private set; }

        private System.Random _rng;
        private bool _inputEnabled = true;

        private float _reactionTimer;
        private float _dashCooldownTimer;
        private float _gloryKillCooldownTimer;
        private bool _pendingPostAnchorDash;
        private float _postAnchorDashTimer;
        private float _postAnchorDashTimeout;
        private Vector3 _postAnchorDashDir;
        private float _chaosChangeTimer;
        private Vector3 _chaosDir = Vector3.forward;
        private ICombatTarget _cachedTarget;
        private bool _cachedProjectileThreat;
        private float _strafeSign = 1f;

        private readonly Collider[] _enemyBuffer = new Collider[32];
        private readonly Collider[] _projectileBuffer = new Collider[32];

        private void Awake()
        {
            EnsureRng();
        }

        public void Configure(BotPersonaConfig newConfig, List<Vector3> route = null)
        {
            config = newConfig ?? new BotPersonaConfig();
            _rng = new System.Random(config.seed);

            if (route != null)
            {
                waypoints = new List<Vector3>(route);
            }

            CurrentWaypointIndex = 0;
            HasCompletedWaypoints = false;
            _reactionTimer = 0f;
            _dashCooldownTimer = 0f;
            _gloryKillCooldownTimer = 0f;
            _pendingPostAnchorDash = false;
            _postAnchorDashTimer = 0f;
            _postAnchorDashTimeout = 0f;
            _postAnchorDashDir = Vector3.forward;
            _chaosChangeTimer = 0f;
            _cachedTarget = null;
            _cachedProjectileThreat = false;
            _strafeSign = (_rng.NextDouble() < 0.5) ? 1f : -1f;
        }

        public void ToggleInput(bool state)
        {
            _inputEnabled = state;
            if (!state)
            {
                ClearOutputs();
            }
        }

        private void ClearOutputs()
        {
            MoveInput = Vector2.zero;
            FirePrimary = false;
            FireSecondary = false;
        }

        private void EnsureRng()
        {
            if (_rng == null)
            {
                _rng = new System.Random(config != null ? config.seed : 1337);
            }
        }

        private void Update()
        {
            if (!_inputEnabled)
            {
                ClearOutputs();
                return;
            }

            EnsureRng();

            float dt = Time.deltaTime;
            if (_dashCooldownTimer > 0f) _dashCooldownTimer -= dt;
            if (_gloryKillCooldownTimer > 0f) _gloryKillCooldownTimer -= dt;

            // Human-like reaction cadence for perception updates
            _reactionTimer -= dt;
            if (_reactionTimer <= 0f)
            {
                _reactionTimer = Mathf.Max(0.02f, config.reactionDelaySeconds);
                RefreshPerception();
            }

            switch (config.persona)
            {
                case BotPersona.Traversal:
                    RunTraversal();
                    break;
                case BotPersona.Kiter:
                    RunKiter();
                    break;
                case BotPersona.StaggerHunter:
                    RunStaggerHunter();
                    break;
                case BotPersona.ChaosFuzzer:
                    RunChaosFuzzer(dt);
                    break;
                case BotPersona.LevelRunner:
                    RunLevelRunner();
                    break;
            }
        }

        private void RefreshPerception()
        {
            Vector3 origin = transform.position;
            int enemyMask = GameConstants.LAYER_ENEMY >= 0 ? (1 << GameConstants.LAYER_ENEMY) : 0;
            ICombatTarget bestTarget = null;
            float bestScore = float.MaxValue;

            if (enemyMask != 0)
            {
                int count = UnityEngine.Physics.OverlapSphereNonAlloc(origin, config.scanRadius, _enemyBuffer, enemyMask);
                for (int i = 0; i < count; i++)
                {
                    var col = _enemyBuffer[i];
                    if (col == null) continue;
                    if (col.GetComponentInParent<Prop_Anchor>() != null) continue;

                    var target = col.GetComponentInParent<ICombatTarget>();
                    if (IsTargetDead(target)) continue;

                    float dist = Vector3.Distance(origin, target.transform.position);
                    // StaggerHunter strongly prefers staggered targets
                    float score = (config.persona == BotPersona.StaggerHunter && target.IsStaggered)
                        ? dist * 0.1f
                        : dist;
                    if (!HasLineOfSight(target))
                        score += 30f;

                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestTarget = target;
                    }
                }
            }
            _cachedTarget = bestTarget;

            _cachedProjectileThreat = false;
            int projMask = GameConstants.LAYER_PROJECTILE >= 0 ? (1 << GameConstants.LAYER_PROJECTILE) : 0;
            if (projMask != 0 && config.enableDash)
            {
                int pCount = UnityEngine.Physics.OverlapSphereNonAlloc(origin, config.dodgeThreatRadius, _projectileBuffer, projMask);
                for (int i = 0; i < pCount; i++)
                {
                    var col = _projectileBuffer[i];
                    if (col == null) continue;

                    var proj = col.GetComponent<Projectile>();
                    if (proj != null && proj.isHostile)
                    {
                        _cachedProjectileThreat = true;
                        break;
                    }
                }
            }
        }

        private void RunTraversal()
        {
            FirePrimary = false;
            FireSecondary = false;

            if (waypoints == null || waypoints.Count == 0)
            {
                HasCompletedWaypoints = true;
                MoveInput = Vector2.zero;
                return;
            }

            if (HasCompletedWaypoints)
            {
                MoveInput = Vector2.zero;
                return;
            }

            Vector3 target = waypoints[CurrentWaypointIndex];
            Vector3 toTarget = target - transform.position;
            toTarget.y = 0f;

            if (toTarget.magnitude <= config.waypointArrivalRadius)
            {
                CurrentWaypointIndex++;
                if (CurrentWaypointIndex >= waypoints.Count)
                {
                    HasCompletedWaypoints = true;
                    MoveInput = Vector2.zero;
                    return;
                }

                target = waypoints[CurrentWaypointIndex];
                toTarget = target - transform.position;
                toTarget.y = 0f;
            }

            Vector3 desiredDir = toTarget.sqrMagnitude > 0.001f ? toTarget.normalized : transform.forward;
            Vector3 steeredDir = ApplyObstacleAvoidance(desiredDir, 3.0f);

            LookDirection = steeredDir;
            MoveInput = new Vector2(steeredDir.x, steeredDir.z);
        }

        private void RunKiter()
        {
            if (IsTargetDead(_cachedTarget))
            {
                FirePrimary = false;
                FireSecondary = false;
                MoveInput = Vector2.zero;
                TryDefensiveDash();
                return;
            }

            Vector3 toTarget = _cachedTarget.transform.position - transform.position;
            toTarget.y = 0f;
            float dist = toTarget.magnitude;
            Vector3 dir = dist > 0.001f ? toTarget / dist : transform.forward;

            LookDirection = ApplyAimNoise(dir);

            Vector3 strafe = new Vector3(-dir.z, 0f, dir.x) * _strafeSign;
            Vector3 desiredMove;
            if (dist < config.preferredCombatRange * 0.75f)
            {
                desiredMove = (-dir + strafe * 0.6f).normalized;
            }
            else if (dist > config.preferredCombatRange * 1.25f)
            {
                desiredMove = (dir + strafe * 0.4f).normalized;
            }
            else
            {
                desiredMove = strafe;
            }

            Vector3 steered = ApplyObstacleAvoidance(desiredMove, 2.5f, avoidVoidEdges: true);
            MoveInput = new Vector2(steered.x, steered.z);

            FireSecondary = true;
            FirePrimary = dist <= 4.5f;

            TryDefensiveDash();
        }

        private void RunStaggerHunter()
        {
            if (IsTargetDead(_cachedTarget))
            {
                FirePrimary = false;
                FireSecondary = false;
                MoveInput = Vector2.zero;
                return;
            }

            Vector3 toTarget = _cachedTarget.transform.position - transform.position;
            toTarget.y = 0f;
            float dist = toTarget.magnitude;
            Vector3 dir = dist > 0.001f ? toTarget / dist : transform.forward;

            LookDirection = ApplyAimNoise(dir);

            if (_cachedTarget.IsStaggered)
            {
                // Aim cleanly at staggered targets so TargetScanner locks reliably
                LookDirection = dir;
                Vector3 steered = ApplyObstacleAvoidance(dir, 2.0f);
                MoveInput = new Vector2(steered.x, steered.z);
                FireSecondary = false;
                FirePrimary = dist <= 6.5f;

                if (dist <= 12f && _gloryKillCooldownTimer <= 0f)
                {
                    _gloryKillCooldownTimer = 0.35f;
                    OnGloryKill?.Invoke();
                }
            }
            else
            {
                bool hasLoS = HasLineOfSight(_cachedTarget);
                if (!hasLoS)
                {
                    Vector3 steered = ApplyObstacleAvoidance(dir, 2.5f, avoidVoidEdges: true);
                    MoveInput = new Vector2(steered.x, steered.z);
                    FireSecondary = false;
                    FirePrimary = false;
                }
                else
                {
                    Vector3 strafe = new Vector3(-dir.z, 0f, dir.x) * _strafeSign;
                    Vector3 desired = dist > config.preferredCombatRange ? (dir + strafe * 0.3f).normalized : (dir * 0.5f + strafe * 0.85f).normalized;
                    Vector3 steered = ApplyObstacleAvoidance(desired, 2.5f, avoidVoidEdges: true);
                    MoveInput = new Vector2(steered.x, steered.z);
                    FireSecondary = true;
                    FirePrimary = dist <= 3.0f;
                }
            }

            TryDefensiveDash();
        }

        private void RunChaosFuzzer(float dt)
        {
            _chaosChangeTimer -= dt;
            if (_chaosChangeTimer <= 0f)
            {
                _chaosChangeTimer = 0.25f + (float)_rng.NextDouble() * 0.35f;
                float angle = (float)_rng.NextDouble() * 360f;
                _chaosDir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;

                if (config.enableDash && _rng.NextDouble() < 0.35 && _dashCooldownTimer <= 0f)
                {
                    _dashCooldownTimer = 0.6f;
                    OnDash?.Invoke();
                }
            }

            Vector3 steered = ApplyObstacleAvoidance(_chaosDir, 2.0f);
            MoveInput = new Vector2(steered.x, steered.z);
            LookDirection = ApplyAimNoise(steered);
            FireSecondary = (_rng.NextDouble() < 0.7);
            FirePrimary = (_rng.NextDouble() < 0.4);
        }

        private void RunLevelRunner()
        {
            if (_pendingPostAnchorDash)
            {
                _postAnchorDashTimer -= Time.deltaTime;
                _postAnchorDashTimeout -= Time.deltaTime;
                LookDirection = _postAnchorDashDir;
                MoveInput = new Vector2(_postAnchorDashDir.x, _postAnchorDashDir.z);
                FirePrimary = false;
                FireSecondary = false;

                if (_postAnchorDashTimer <= 0f)
                {
                    _pendingPostAnchorDash = false;
                    _dashCooldownTimer = 0.6f;
                    OnDash?.Invoke();
                }
                else if (_postAnchorDashTimeout <= 0f)
                {
                    _pendingPostAnchorDash = false;
                }
                return;
            }

            if (!IsTargetDead(_cachedTarget))
            {
                bool waveActive = ServiceLocator.TryGet<IWaveService>(out var ws) && ws.IsWaveActive;
                float distToTarget = Vector3.Distance(transform.position, _cachedTarget.transform.position);
                bool hasLoS = HasLineOfSight(_cachedTarget);
                if ((hasLoS && (waveActive || distToTarget <= config.engageRadius)) || (HasCompletedWaypoints && waveActive))
                {
                    RunStaggerHunter();
                    return;
                }
            }

            RunTraversal();

            if (!HasCompletedWaypoints && config.enableDash && config.autoDashAcrossGaps)
            {
                if (TryAnchorGapZip()) return;
                if (_dashCooldownTimer <= 0f)
                    TryGapDash();
            }
        }

        private bool TryAnchorGapZip()
        {
            Vector3 forward = LookDirection;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) return false;
            forward.Normalize();

            int groundMask = GameConstants.MASK_GROUND_ONLY;
            Vector3 edgeOrigin = transform.position + forward * 2.2f + Vector3.up * 1.0f;
            bool groundAhead = UnityEngine.Physics.Raycast(edgeOrigin, Vector3.down, 3.5f, groundMask, QueryTriggerInteraction.Ignore);
            if (groundAhead) return false;

            bool hasShortLanding = UnityEngine.Physics.Raycast(transform.position + forward * 6.0f + Vector3.up * 1.5f, Vector3.down, 4.5f, groundMask, QueryTriggerInteraction.Ignore)
                                || UnityEngine.Physics.Raycast(transform.position + forward * 7.5f + Vector3.up * 1.5f, Vector3.down, 4.5f, groundMask, QueryTriggerInteraction.Ignore)
                                || UnityEngine.Physics.Raycast(transform.position + forward * 8.5f + Vector3.up * 1.5f, Vector3.down, 4.5f, groundMask, QueryTriggerInteraction.Ignore);
            if (hasShortLanding) return false;

            ICombatTarget anchor = FindAnchorAhead(forward, 18f);
            if (anchor == null) return false;

            // Brake cleanly at the chasm ledge while lining up and staggering the anchor
            MoveInput = Vector2.zero;
            Vector3 toAnchor = anchor.transform.position - transform.position;
            toAnchor.y = 0f;
            Vector3 dir = toAnchor.sqrMagnitude > 0.001f ? toAnchor.normalized : forward;
            LookDirection = dir;

            if (anchor.IsStaggered)
            {
                FireSecondary = false;
                FirePrimary = false;
                if (_gloryKillCooldownTimer <= 0f)
                {
                    _gloryKillCooldownTimer = 0.45f;
                    _pendingPostAnchorDash = true;
                    _postAnchorDashTimer = 0.14f;
                    _postAnchorDashTimeout = 1.2f;
                    _postAnchorDashDir = dir;
                    MoveInput = new Vector2(dir.x, dir.z);
                    OnGloryKill?.Invoke();
                }
            }
            else
            {
                FireSecondary = true;
                FirePrimary = false;
            }

            return true;
        }

        private ICombatTarget FindAnchorAhead(Vector3 forward, float maxRange)
        {
            int enemyMask = GameConstants.LAYER_ENEMY >= 0 ? (1 << GameConstants.LAYER_ENEMY) : 0;
            if (enemyMask == 0) return null;

            int count = UnityEngine.Physics.OverlapSphereNonAlloc(transform.position, maxRange, _enemyBuffer, enemyMask);
            ICombatTarget best = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                var col = _enemyBuffer[i];
                if (col == null) continue;
                if (col.GetComponentInParent<Prop_Anchor>() == null) continue;

                var target = col.GetComponentInParent<ICombatTarget>();
                if (IsTargetDead(target)) continue;

                Vector3 toTarget = target.transform.position - transform.position;
                toTarget.y = 0f;
                float dist = toTarget.magnitude;
                if (dist < 2.0f || dist > maxRange) continue;
                if (Vector3.Dot(toTarget / dist, forward) <= 0.55f) continue;
                if (!HasLineOfSight(target)) continue;

                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = target;
                }
            }

            return best;
        }

        private void TryGapDash()
        {
            Vector3 forward = LookDirection;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) return;
            forward.Normalize();

            int groundMask = GameConstants.MASK_GROUND_ONLY;
            Vector3 edgeOrigin = transform.position + forward * 1.6f + Vector3.up * 1.0f;
            bool groundAhead = UnityEngine.Physics.Raycast(edgeOrigin, Vector3.down, 3.5f, groundMask, QueryTriggerInteraction.Ignore);
            if (groundAhead) return;

            bool hasLanding = UnityEngine.Physics.Raycast(transform.position + forward * 5.5f + Vector3.up * 1.5f, Vector3.down, 4.5f, groundMask, QueryTriggerInteraction.Ignore)
                           || UnityEngine.Physics.Raycast(transform.position + forward * 7.0f + Vector3.up * 1.5f, Vector3.down, 4.5f, groundMask, QueryTriggerInteraction.Ignore)
                           || UnityEngine.Physics.Raycast(transform.position + forward * 8.0f + Vector3.up * 1.5f, Vector3.down, 4.5f, groundMask, QueryTriggerInteraction.Ignore);

            if (hasLanding)
            {
                _dashCooldownTimer = 0.8f;
                OnDash?.Invoke();
            }
        }

        private void TryDefensiveDash()
        {
            if (config.enableDash && _cachedProjectileThreat && _dashCooldownTimer <= 0f)
            {
                _dashCooldownTimer = 0.75f;
                _cachedProjectileThreat = false;
                OnDash?.Invoke();
            }
        }

        private Vector3 ApplyAimNoise(Vector3 dir)
        {
            if (config.aimNoiseDegrees <= 0f) return dir;
            float yaw = (float)(_rng.NextDouble() * 2.0 - 1.0) * config.aimNoiseDegrees;
            return (Quaternion.Euler(0f, yaw, 0f) * dir).normalized;
        }

        private bool HasLineOfSight(ICombatTarget target)
        {
            if (target == null || target.transform == null) return false;
            int wallMask = GameConstants.LAYER_WALL >= 0 ? (1 << GameConstants.LAYER_WALL) : 0;
            if (wallMask == 0) return true;
            Vector3 from = transform.position + Vector3.up * 1.0f;
            Vector3 to = target.transform.position + Vector3.up * 1.0f;
            return !UnityEngine.Physics.Linecast(from, to, wallMask, QueryTriggerInteraction.Ignore);
        }

        private static bool IsTargetDead(ICombatTarget target)
        {
            if (target == null || target.transform == null) return true;
            if (!target.transform.gameObject.activeInHierarchy) return true;
            if (target is IDamageable dmg) return dmg.IsDead;
            var damageable = target.transform.GetComponent<IDamageable>();
            return damageable != null && damageable.IsDead;
        }

        private bool IsDirectionSafe(Vector3 dir, float probeDistance, bool avoidVoidEdges)
        {
            Vector3 origin = transform.position + Vector3.up * 0.8f;
            bool wallBlocked = UnityEngine.Physics.Raycast(origin, dir, probeDistance, GameConstants.MASK_WALLS, QueryTriggerInteraction.Ignore);
            if (wallBlocked) return false;

            if (avoidVoidEdges)
            {
                Vector3 groundProbeOrigin = transform.position + dir * 1.8f + Vector3.up * 1.0f;
                bool hasGround = UnityEngine.Physics.Raycast(groundProbeOrigin, Vector3.down, 4.0f, GameConstants.MASK_GROUND_ONLY, QueryTriggerInteraction.Ignore);
                if (!hasGround) return false;
            }

            return true;
        }

        private Vector3 ApplyObstacleAvoidance(Vector3 desiredDir, float probeDistance, bool avoidVoidEdges = false)
        {
            if (IsDirectionSafe(desiredDir, probeDistance, avoidVoidEdges)) return desiredDir;

            Vector3 leftDir = (Quaternion.Euler(0f, -45f, 0f) * desiredDir).normalized;
            Vector3 rightDir = (Quaternion.Euler(0f, 45f, 0f) * desiredDir).normalized;
            Vector3 hardLeftDir = (Quaternion.Euler(0f, -85f, 0f) * desiredDir).normalized;
            Vector3 hardRightDir = (Quaternion.Euler(0f, 85f, 0f) * desiredDir).normalized;

            bool leftClear = IsDirectionSafe(leftDir, probeDistance, avoidVoidEdges);
            bool rightClear = IsDirectionSafe(rightDir, probeDistance, avoidVoidEdges);

            if (leftClear && !rightClear) return leftDir;
            if (rightClear && !leftClear) return rightDir;
            if (leftClear && rightClear) return _strafeSign > 0f ? rightDir : leftDir;

            bool hardLeftClear = IsDirectionSafe(hardLeftDir, probeDistance, avoidVoidEdges);
            bool hardRightClear = IsDirectionSafe(hardRightDir, probeDistance, avoidVoidEdges);

            if (hardLeftClear && !hardRightClear) return hardLeftDir;
            if (hardRightClear && !hardLeftClear) return hardRightDir;

            if (avoidVoidEdges)
            {
                Vector3 reverseDir = -desiredDir;
                if (IsDirectionSafe(reverseDir, probeDistance, avoidVoidEdges: true)) return reverseDir;
            }

            return _strafeSign > 0f ? hardRightDir : hardLeftDir;
        }
    }
}
