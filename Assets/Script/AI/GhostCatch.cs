using Game.Events;
using Game.Gameplay;
using UnityEngine;

namespace Game.AI
{
    [RequireComponent(typeof(Collider))]
    public class GhostCatch : MonoBehaviour
    {
        [SerializeField] private GameEventSO _playerCaughtEvent;

        private void OnTriggerEnter(Collider other)
        {
            if (other.GetComponentInParent<PlayerMovement>() == null) return;
            if (_playerCaughtEvent != null) _playerCaughtEvent.Raise();
        }
    }
}
