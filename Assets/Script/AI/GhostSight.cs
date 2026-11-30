using UnityEngine;

namespace Game.AI
{
    public class GhostSight : MonoBehaviour
    {
        [SerializeField] private Transform _target;
        [SerializeField] private float _viewDistance = 12f;
        [SerializeField, Range(1f, 360f)] private float _viewAngle = 110f;
        [SerializeField] private float _eyeHeight = 1.8f;
        [SerializeField] private float _checkInterval = 0.1f;
        [SerializeField] private LayerMask _obstacleMask = Physics.DefaultRaycastLayers;

        [Header("Pantau saat Play")]
        [SerializeField] private bool _canSeeTarget;

        private float _nextCheckTime;

        public bool CanSeeTarget => _canSeeTarget;
        public Vector3 LastSeenPosition { get; private set; }
        public Transform Target => _target;

        public void SetTarget(Transform target)
        {
            _target = target;
        }

        private void OnDisable()
        {
            _canSeeTarget = false;
        }

        private void Update()
        {
            if (Time.time < _nextCheckTime) return;
            _nextCheckTime = Time.time + _checkInterval;
            _canSeeTarget = Evaluate();
            if (_canSeeTarget) LastSeenPosition = _target.position;
        }

        private Vector3 EyePosition => transform.position + Vector3.up * _eyeHeight;

        private bool Evaluate()
        {
            if (_target == null) return false;

            var eye = EyePosition;
            var toTarget = _target.position - eye;
            var distance = toTarget.magnitude;
            if (distance > _viewDistance) return false;

            var flatDirection = Vector3.ProjectOnPlane(toTarget, Vector3.up);
            if (Vector3.Angle(transform.forward, flatDirection) > _viewAngle * 0.5f) return false;

            if (!Physics.Raycast(eye, toTarget / distance, out var hit, distance, _obstacleMask, QueryTriggerInteraction.Ignore)) return false;
            return hit.transform == _target || hit.transform.IsChildOf(_target);
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            var origin = transform.position + Vector3.up * 0.05f;
            var color = _canSeeTarget ? new Color(1f, 0.15f, 0.15f) : new Color(1f, 0.85f, 0.1f);
            var start = Quaternion.AngleAxis(-_viewAngle * 0.5f, Vector3.up) * transform.forward;

            UnityEditor.Handles.color = new Color(color.r, color.g, color.b, 0.12f);
            UnityEditor.Handles.DrawSolidArc(origin, Vector3.up, start, _viewAngle, _viewDistance);
            UnityEditor.Handles.color = color;
            UnityEditor.Handles.DrawWireArc(origin, Vector3.up, start, _viewAngle, _viewDistance);
            UnityEditor.Handles.DrawLine(origin, origin + start * _viewDistance);
            UnityEditor.Handles.DrawLine(origin, origin + Quaternion.AngleAxis(_viewAngle, Vector3.up) * start * _viewDistance);

            Gizmos.color = color;
            Gizmos.DrawWireSphere(EyePosition, 0.12f);
            if (_target != null && _canSeeTarget) Gizmos.DrawLine(EyePosition, _target.position);
        }
#endif
    }
}
