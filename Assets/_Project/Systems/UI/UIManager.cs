using UnityEngine;
using DarkTowerTron.Core.Services;
using DarkTowerTron.Systems.Persistence; // To read corruption
using DarkTowerTron.Core.Debugging; // For GameLogger

namespace DarkTowerTron.Systems.UI
{
    public class UIManager : MonoBehaviour
    {
        [Header("Views")]
        public UIView startView;
        public UIView tutorialView;
        public UIView hudView;
        public UIView pauseView;
        public UIView gameOverView;
        public UIView victoryView;

        // Internal
        private UIView _currentView;
        private IPersistenceService _persistence;

        private void Awake()
        {
            Transform searchRoot = (startView != null && startView.transform.parent != null)
                ? startView.transform.parent
                : (transform.root != null ? transform.root : transform);

            Transform[] candidates = searchRoot.GetComponentsInChildren<Transform>(true);

            startView = ResolveView(startView, candidates, "StartPanel", hideIfActive: false);
            tutorialView = ResolveView(tutorialView, candidates, "TutorialPanel", hideIfActive: true);
            hudView = ResolveView(hudView, candidates, "HUD_Group", hideIfActive: true);
            pauseView = ResolveView(pauseView, candidates, "PausePanel", hideIfActive: true);
            gameOverView = ResolveView(gameOverView, candidates, "GameOverPanel", hideIfActive: true);
            victoryView = ResolveView(victoryView, candidates, "VictoryPanel", hideIfActive: true);
        }

        private UIView ResolveView(UIView current, Transform[] candidates, string objectName, bool hideIfActive)
        {
            if (current != null) return current;

            for (int i = 0; i < candidates.Length; i++)
            {
                if (candidates[i].name != objectName) continue;

                var go = candidates[i].gameObject;
                var view = go.GetComponent<UIView>();
                if (view == null)
                {
                    if (go.GetComponent<CanvasGroup>() == null)
                        go.AddComponent<CanvasGroup>();
                    view = go.AddComponent<UIView>();
                    view.hideOnAwake = true;
                }

                if (hideIfActive && go.activeSelf)
                {
                    view.HideImmediate();
                }

                return view;
            }

            return null;
        }

        private void Start()
        {
            ServiceLocator.TryGet(out _persistence);

            // Optional: Force corruption update on all views at start
            float corruption = (_persistence?.CurrentData != null) ? GetCorruptionLevel() : 0f;
            UpdateAllViewsCorruption(corruption);
        }

        // --- Public Control ---

        public void ShowStartMenu() => SwitchView(startView);
        public void ShowTutorial() => SwitchView(tutorialView);
        public void ShowHUD() => SwitchView(hudView);
        public void ShowPause() => SwitchView(pauseView);

        public void ShowGameOver()
        {
            if (gameOverView != null)
            {
                SwitchView(gameOverView);
            }
            else
            {
                GameLogger.LogWarning(LogChannel.System, "[UIManager] gameOverView is missing; falling back to Start Menu.", gameObject);
                ShowStartMenu();
            }
        }

        public void ShowVictory()
        {
            if (victoryView != null)
            {
                SwitchView(victoryView);
            }
            else
            {
                GameLogger.LogWarning(LogChannel.System, "[UIManager] victoryView is missing; falling back to Start Menu.", gameObject);
                ShowStartMenu();
            }
        }

        // --- Logic ---

        private void SwitchView(UIView newView)
        {
            if (_currentView == newView) return;

            // 1. Close current
            if (_currentView != null)
            {
                _currentView.Hide();
            }

            _currentView = newView;

            // 2. Open new
            if (newView != null)
            {
                newView.Show();

                // 3. Apply Corruption Context (Narrative consistency)
                float corruption = GetCorruptionLevel();
                newView.ApplyCorruption(corruption);
            }
        }

        private void UpdateAllViewsCorruption(float amount)
        {
            if (startView) startView.ApplyCorruption(amount);
            if (hudView) hudView.ApplyCorruption(amount);
            // ... apply to others if needed ...
        }

        // Simple helper logic (moved from NarrativeDirector logic ideally)
        private float GetCorruptionLevel()
        {
            if (_persistence?.CurrentData == null) return 0f;
            var d = _persistence.CurrentData;
            // Your formula: 5% per death + 1% per run
            float val = (d.totalDeaths * 0.05f) + (d.totalRuns * 0.01f);
            return Mathf.Clamp01(val);
        }
    }
}