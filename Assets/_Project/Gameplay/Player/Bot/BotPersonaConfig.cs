using System;

namespace DarkTowerTron.Gameplay.Player.Bot
{
    public enum BotPersona
    {
        Traversal,
        Kiter,
        StaggerHunter,
        ChaosFuzzer,
        LevelRunner
    }

    [Serializable]
    public class BotPersonaConfig
    {
        public BotPersona persona = BotPersona.Kiter;
        public int seed = 1337;
        public float reactionDelaySeconds = 0.15f;
        public float aimNoiseDegrees = 3f;
        public float preferredCombatRange = 8f;
        public float dodgeThreatRadius = 3.5f;
        public float scanRadius = 30f;
        public float waypointArrivalRadius = 1.2f;
        public float engageRadius = 18f;
        public bool enableDash = true;
        public bool autoDashAcrossGaps = true;

        public static BotPersonaConfig CreateTraversal(int seed = 101) => new BotPersonaConfig
        {
            persona = BotPersona.Traversal,
            seed = seed,
            reactionDelaySeconds = 0.05f,
            aimNoiseDegrees = 0f,
            waypointArrivalRadius = 1.2f,
            enableDash = false
        };

        public static BotPersonaConfig CreateKiter(int seed = 202) => new BotPersonaConfig
        {
            persona = BotPersona.Kiter,
            seed = seed,
            reactionDelaySeconds = 0.15f,
            aimNoiseDegrees = 3f,
            preferredCombatRange = 8f,
            dodgeThreatRadius = 3.5f,
            enableDash = true
        };

        public static BotPersonaConfig CreateStaggerHunter(int seed = 303) => new BotPersonaConfig
        {
            persona = BotPersona.StaggerHunter,
            seed = seed,
            reactionDelaySeconds = 0.12f,
            aimNoiseDegrees = 2f,
            preferredCombatRange = 5f,
            dodgeThreatRadius = 3.0f,
            enableDash = true
        };

        public static BotPersonaConfig CreateChaosFuzzer(int seed = 404) => new BotPersonaConfig
        {
            persona = BotPersona.ChaosFuzzer,
            seed = seed,
            reactionDelaySeconds = 0.1f,
            aimNoiseDegrees = 15f,
            dodgeThreatRadius = 2.5f,
            enableDash = true
        };

        public static BotPersonaConfig CreateLevelRunner(int seed = 505) => new BotPersonaConfig
        {
            persona = BotPersona.LevelRunner,
            seed = seed,
            reactionDelaySeconds = 0.12f,
            aimNoiseDegrees = 2.5f,
            preferredCombatRange = 6f,
            dodgeThreatRadius = 3.5f,
            scanRadius = 45f,
            engageRadius = 18f,
            waypointArrivalRadius = 1.8f,
            enableDash = true,
            autoDashAcrossGaps = true
        };
    }
}
