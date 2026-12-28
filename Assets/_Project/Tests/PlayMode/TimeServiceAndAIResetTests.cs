using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using DarkTowerTron.Core.Data;
using DarkTowerTron.Core.Physics;
using DarkTowerTron.Core.Services;
using DarkTowerTron.Gameplay.AI;
using DarkTowerTron.Gameplay.Combat;
using DarkTowerTron.Gameplay.Enemies;
using DarkTowerTron.Systems.TimeManagement;

namespace DarkTowerTron.Tests.PlayMode
{
    public class TimeServiceAndAIResetTests
    {
        private readonly List<Object> _cleanup = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            if (ServiceLocator.TryGet<ITimeService>(out var timeService))
            {
                timeService.SetTimeScale(1f);
            }
            else
            {
                Time.timeScale = 1f;
            }

            for (int i = 0; i < _cleanup.Count; i++)
            {
                if (_cleanup[i] != null) Object.Destroy(_cleanup[i]);
            }
            _cleanup.Clear();
        }

        [UnityTest]
        public IEnumerator TimeService_IsRegisteredByBootstrapper_AndHitStopRestoresScale()
        {
            Assert.IsTrue(ServiceLocator.TryGet<ITimeService>(out var timeService),
                "ITimeService must be registered by Bootstrapper.");

            timeService.SetTimeScale(0.75f);
            timeService.HitStop(0.1f);

            yield return null;
            Assert.AreEqual(0.001f, Time.timeScale, 0.0001f, "HitStop should lower timeScale to ~0.001.");

            yield return new WaitForSecondsRealtime(0.2f);
            Assert.AreEqual(0.75f, Time.timeScale, 0.01f, "HitStop should restore the pre-hitstop timeScale.");
        }

        [UnityTest]
        public IEnumerator TimeService_SetTimeScaleDuringHitStop_CancelsHitStop()
        {
            Assert.IsTrue(ServiceLocator.TryGet<ITimeService>(out var timeService),
                "ITimeService must be registered by Bootstrapper.");

            timeService.SetTimeScale(1f);
            timeService.HitStop(0.2f);
            yield return null;

            timeService.SetTimeScale(0.5f);
            yield return new WaitForSecondsRealtime(0.3f);

            Assert.AreEqual(0.5f, Time.timeScale, 0.01f, "SetTimeScale should cancel active hitstop and persist.");
        }

        [UnityTest]
        public IEnumerator PluggableAIController_OnSpawn_ResetsStateToInitial()
        {
            var initialState = ScriptableObject.CreateInstance<AIState>();
            initialState.onEnterActions = new List<AIAction>();
            initialState.actions = new List<AIAction>();
            initialState.transitions = new List<Transition>();

            var secondState = ScriptableObject.CreateInstance<AIState>();
            secondState.onEnterActions = new List<AIAction>();
            secondState.actions = new List<AIAction>();
            secondState.transitions = new List<Transition>();

            var remainState = ScriptableObject.CreateInstance<AIState>();
            var visualProfile = ScriptableObject.CreateInstance<EnemyVisualProfileSO>();
            var enemyStats = ScriptableObject.CreateInstance<EnemyStatsSO>();

            _cleanup.Add(initialState);
            _cleanup.Add(secondState);
            _cleanup.Add(remainState);
            _cleanup.Add(visualProfile);
            _cleanup.Add(enemyStats);

            var go = new GameObject("TestPluggableAI");
            go.SetActive(false);
            _cleanup.Add(go);

            go.AddComponent<CapsuleCollider>();
            go.AddComponent<KinematicMover>();
            go.AddComponent<AIData>();

            var solver = go.AddComponent<ContextSolver>();
            solver.behaviors = new List<SteeringBehavior>();
            solver.detectors = new List<Detector>();

            go.AddComponent<DamageReceiver>();

            var visuals = go.AddComponent<EnemyVisuals>();
            visuals.profile = visualProfile;

            var motor = go.AddComponent<EnemyMotor>();
            motor.stats = enemyStats;

            go.AddComponent<EnemyController>();

            var controller = go.AddComponent<PluggableAIController>();
            controller.currentState = initialState;
            controller.remainState = remainState;

            go.SetActive(true);
            yield return null;

            controller.TransitionToState(secondState);
            controller.blackboard.StateTimeElapsed = 5f;
            controller.blackboard.MoveDirection = Vector3.forward;

            Assert.AreSame(secondState, controller.currentState);

            controller.OnDespawn();
            Assert.IsFalse(controller.aiActive);

            controller.OnSpawn();
            Assert.AreSame(initialState, controller.currentState, "OnSpawn should reset currentState to _initialState.");
            Assert.IsTrue(controller.aiActive, "OnSpawn should re-enable aiActive.");
            Assert.AreEqual(0f, controller.blackboard.StateTimeElapsed, 1e-4f);
            Assert.AreEqual(Vector3.zero, controller.blackboard.MoveDirection);
        }
    }
}
