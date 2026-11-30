using UnityEngine;

namespace Game.Events
{
    public class ItemDropper : MonoBehaviour
    {
        [SerializeField] private GameEventSO _dropEvent;
        [SerializeField] private GameObject _itemPrefab;
        [SerializeField] private Transform _dropPoint;
        [SerializeField] private bool _dropOnce = true;

        private bool _hasDropped;

        private void OnEnable()
        {
            if (_dropEvent != null) _dropEvent.Raised += Drop;
        }

        private void OnDisable()
        {
            if (_dropEvent != null) _dropEvent.Raised -= Drop;
        }

        public void Drop()
        {
            if (_itemPrefab == null) return;
            if (_dropOnce && _hasDropped) return;

            _hasDropped = true;
            var point = _dropPoint != null ? _dropPoint : transform;
            Instantiate(_itemPrefab, point.position, point.rotation);
        }
    }
}
