using Game.Events;
using UnityEngine;

namespace Game.AI
{
    public class GhostSpawner : MonoBehaviour
    {
        [SerializeField] private GhostAI _ghost;
        [SerializeField] private Transform[] _spawnPoints;
        [SerializeField] private float _firstSpawnDelay = 4f;
        [SerializeField] private float _respawnDelay = 6f;
        [SerializeField] private AudioClip _spawnClip;
        [SerializeField] private GameEventSO _spawnedEvent;
        [SerializeField] private GameEventSO _despawnedEvent;

        private float _spawnTimer = -1f;

        private void Awake()
        {
            if (_ghost != null) _ghost.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (_ghost != null) _ghost.GaveUp += HandleGaveUp;
        }

        private void OnDisable()
        {
            if (_ghost != null) _ghost.GaveUp -= HandleGaveUp;
        }

        private void Start()
        {
            _spawnTimer = _firstSpawnDelay;
        }

        private void Update()
        {
            if (_spawnTimer < 0f) return;

            _spawnTimer -= Time.deltaTime;
            if (_spawnTimer <= 0f)
            {
                _spawnTimer = -1f;
                Spawn();
            }
        }

        public void Spawn()
        {
            if (_ghost == null || _ghost.gameObject.activeSelf) return;

            var point = _spawnPoints != null && _spawnPoints.Length > 0
                ? _spawnPoints[Random.Range(0, _spawnPoints.Length)]
                : transform;
            _ghost.transform.SetPositionAndRotation(point.position, point.rotation);
            _ghost.gameObject.SetActive(true);

            if (_spawnClip != null) AudioSource.PlayClipAtPoint(_spawnClip, point.position);
            if (_spawnedEvent != null) _spawnedEvent.Raise();
        }

        public void Despawn()
        {
            if (_ghost == null || !_ghost.gameObject.activeSelf) return;

            _ghost.gameObject.SetActive(false);
            if (_despawnedEvent != null) _despawnedEvent.Raise();
        }

        private void HandleGaveUp(GhostAI ghost)
        {
            Despawn();
            _spawnTimer = _respawnDelay;
        }
    }
}
