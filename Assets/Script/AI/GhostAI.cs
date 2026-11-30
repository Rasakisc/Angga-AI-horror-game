using System;
using UnityEngine;
using UnityEngine.AI;

namespace Game.AI
{
    public enum GhostState
    {
        Patrol,
        Chase,
        Search
    }

    [RequireComponent(typeof(NavMeshAgent))]
    [RequireComponent(typeof(GhostSight))]
    public class GhostAI : MonoBehaviour
    {
        private static readonly int VelocityHash = Animator.StringToHash("Velocity");

        [SerializeField] private Animator _animator;
        [SerializeField] private Transform[] _waypoints;
        [SerializeField] private float _patrolSpeed = 1.5f;
        [SerializeField] private float _chaseSpeed = 3.5f;
        [SerializeField] private float _waypointWaitTime = 1.5f;
        [SerializeField] private float _searchDuration = 4f;

        [Header("Pantau saat Play")]
        [SerializeField] private GhostState _state;

        private NavMeshAgent _agent;
        private GhostSight _sight;
        private int _waypointIndex;
        private bool _hasDestination;
        private float _timer;

        public GhostState State => _state;
        public event Action<GhostState> StateChanged;
        public event Action<GhostAI> GaveUp;

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _sight = GetComponent<GhostSight>();
            if (_animator == null) _animator = GetComponentInChildren<Animator>();
        }

        private void OnEnable()
        {
            EnterState(GhostState.Patrol);
        }

        private void Update()
        {
            if (!_agent.isOnNavMesh) return;

            switch (_state)
            {
                case GhostState.Patrol:
                    UpdatePatrol();
                    break;
                case GhostState.Chase:
                    UpdateChase();
                    break;
                case GhostState.Search:
                    UpdateSearch();
                    break;
            }

            UpdateAnimator();
        }

        private void UpdatePatrol()
        {
            if (_sight.CanSeeTarget)
            {
                EnterState(GhostState.Chase);
                return;
            }

            if (_waypoints == null || _waypoints.Length == 0) return;

            if (!_hasDestination)
            {
                _agent.SetDestination(_waypoints[_waypointIndex].position);
                _hasDestination = true;
                return;
            }

            if (!HasArrived()) return;

            _timer += Time.deltaTime;
            if (_timer < _waypointWaitTime) return;

            _timer = 0f;
            _waypointIndex = (_waypointIndex + 1) % _waypoints.Length;
            _hasDestination = false;
        }

        private void UpdateChase()
        {
            if (_sight.CanSeeTarget)
            {
                _agent.SetDestination(_sight.LastSeenPosition);
                return;
            }

            EnterState(GhostState.Search);
        }

        private void UpdateSearch()
        {
            if (_sight.CanSeeTarget)
            {
                EnterState(GhostState.Chase);
                return;
            }

            if (!_hasDestination)
            {
                _agent.SetDestination(_sight.LastSeenPosition);
                _hasDestination = true;
                return;
            }

            if (!HasArrived()) return;

            _timer += Time.deltaTime;
            if (_timer < _searchDuration) return;

            EnterState(GhostState.Patrol);
            GaveUp?.Invoke(this);
        }

        private bool HasArrived()
        {
            return !_agent.pathPending && _agent.remainingDistance <= _agent.stoppingDistance;
        }

        private void EnterState(GhostState next)
        {
            _state = next;
            _timer = 0f;
            _hasDestination = false;
            _agent.speed = next == GhostState.Patrol ? _patrolSpeed : _chaseSpeed;
            if (next == GhostState.Patrol) _waypointIndex = ClosestWaypointIndex();
            StateChanged?.Invoke(next);
        }

        private int ClosestWaypointIndex()
        {
            if (_waypoints == null || _waypoints.Length == 0) return 0;

            var best = 0;
            var bestDistance = float.MaxValue;
            for (int i = 0; i < _waypoints.Length; i++)
            {
                var distance = (_waypoints[i].position - transform.position).sqrMagnitude;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                best = i;
            }
            return best;
        }

        private void UpdateAnimator()
        {
            if (_animator == null) return;

            var speed = _agent.velocity.magnitude;
            var blend = speed <= _patrolSpeed
                ? speed / _patrolSpeed
                : 1f + (speed - _patrolSpeed) / Mathf.Max(0.01f, _chaseSpeed - _patrolSpeed);
            _animator.SetFloat(VelocityHash, blend, 0.1f, Time.deltaTime);
        }
    }
}
