using System;
using UnityEngine;

namespace DarkTowerTron.Core.Input
{
    public interface IPlayerInput
    {
        string ControllerId { get; }
        Vector2 MoveInput { get; }
        Vector3 LookDirection { get; }
        bool FirePrimary { get; }
        bool FireSecondary { get; }

        event Action OnDash;
        event Action OnGloryKill;

        void ToggleInput(bool state);
    }
}
