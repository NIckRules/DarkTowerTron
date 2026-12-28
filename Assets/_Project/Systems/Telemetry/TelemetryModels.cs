using System;

namespace DarkTowerTron.Systems.Telemetry
{
    [Serializable]
    public struct TelemetryHeader
    {
        public string type;
        public string controllerId;
        public string sceneName;
        public int seed;
        public string startedUtc;
    }

    [Serializable]
    public struct TelemetrySample
    {
        public string type;
        public float t;
        public float posX;
        public float posY;
        public float posZ;
        public int grit;
        public int maxGrit;
        public bool hasHull;
        public float focus;
        public bool isOverdrive;
        public int activeEnemies;
        public int activeProjectiles;
    }

    [Serializable]
    public struct TelemetryActionEvent
    {
        public string type;
        public float t;
        public string eventName;
        public string detail;
        public float posX;
        public float posZ;
    }

    [Serializable]
    public struct WatchdogViolation
    {
        public float t;
        public string category;
        public string message;
        public float posX;
        public float posY;
        public float posZ;
    }

    [Serializable]
    public struct RunTelemetrySummary
    {
        public string type;
        public string controllerId;
        public string sceneName;
        public int seed;
        public float durationSeconds;
        public bool survived;
        public float timeToFirstDeath;
        public int totalKills;
        public int staggeredKills;
        public float staggerKillRatio;
        public int hitsTaken;
        public int dashesUsed;
        public int gloryKillsUsed;
        public float avgFocus;
        public float overdriveUptimeRatio;
        public float distanceTraveled;
        public float stuckSeconds;
        public int watchdogViolations;
    }
}
