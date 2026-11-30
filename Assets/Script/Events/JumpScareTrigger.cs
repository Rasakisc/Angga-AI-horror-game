using System.Collections;
using Game.Gameplay;
using UnityEngine;

namespace Game.Events
{
    [RequireComponent(typeof(Collider))]
    public class JumpScareTrigger : MonoBehaviour
    {
        [SerializeField] private GameObject _scareGhost;
        [SerializeField] private Transform _cameraTransform;
        [SerializeField] private float _distance = 1.2f;
        [SerializeField] private float _duration = 1.3f;
        [SerializeField] private string _animationState = "Choke Lift";
        [SerializeField] private AudioSource _audioSource;
        [SerializeField] private AudioClip _scareClip;
        [SerializeField] private GameEventSO _jumpScareEvent;

        private Collider _trigger;
        private bool _hasTriggered;

        private void Awake()
        {
            _trigger = GetComponent<Collider>();
            _trigger.isTrigger = true;
            if (_scareGhost != null) _scareGhost.SetActive(false);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_hasTriggered) return;

            var player = other.GetComponentInParent<PlayerMovement>();
            if (player == null) return;

            _hasTriggered = true;
            _trigger.enabled = false;
            StartCoroutine(PlayScare(player.transform));
        }

        private IEnumerator PlayScare(Transform player)
        {
            var view = _cameraTransform != null ? _cameraTransform : player;
            var forward = Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.01f) forward = player.forward;

            var position = player.position + forward * _distance;
            if (Physics.Raycast(position + Vector3.up, Vector3.down, out var hit, 5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                position = hit.point;

            if (_scareGhost != null)
            {
                _scareGhost.transform.SetPositionAndRotation(position, Quaternion.LookRotation(-forward));
                _scareGhost.SetActive(true);
                var animator = _scareGhost.GetComponentInChildren<Animator>();
                if (animator != null && !string.IsNullOrEmpty(_animationState)) animator.Play(_animationState, 0, 0f);
            }

            if (_audioSource != null && _scareClip != null) _audioSource.PlayOneShot(_scareClip);

            yield return new WaitForSeconds(_duration);

            if (_scareGhost != null) _scareGhost.SetActive(false);
            if (_jumpScareEvent != null) _jumpScareEvent.Raise();
        }
    }
}
