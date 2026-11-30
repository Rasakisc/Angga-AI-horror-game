using System;
using UnityEngine;

namespace Game.Events
{
    [CreateAssetMenu(fileName = "GameEvent", menuName = "Game/Game Event")]
    public class GameEventSO : ScriptableObject
    {
        public event Action Raised;

        public void Raise()
        {
            Raised?.Invoke();
        }
    }
}
