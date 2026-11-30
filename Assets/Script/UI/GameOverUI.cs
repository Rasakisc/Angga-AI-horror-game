using Game.Events;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Game.UI
{
    public class GameOverUI : MonoBehaviour
    {
        [SerializeField] private GameEventSO _playerCaughtEvent;
        [SerializeField] private GameObject _panel;
        [SerializeField] private Behaviour[] _disableOnGameOver;
        [SerializeField] private AudioSource _audioSource;
        [SerializeField] private AudioClip _gameOverClip;

        private InputAction _restartAction;
        private bool _isGameOver;

        private void Awake()
        {
            _restartAction = new InputAction("Restart", InputActionType.Button, "<Keyboard>/r");
            _restartAction.AddBinding("<Gamepad>/start");
            if (_panel != null) _panel.SetActive(false);
        }

        private void OnEnable()
        {
            if (_playerCaughtEvent != null) _playerCaughtEvent.Raised += HandlePlayerCaught;
        }

        private void OnDisable()
        {
            if (_playerCaughtEvent != null) _playerCaughtEvent.Raised -= HandlePlayerCaught;
            _restartAction.Disable();
        }

        private void OnDestroy()
        {
            _restartAction.Dispose();
            Time.timeScale = 1f;
        }

        private void Update()
        {
            if (_isGameOver && _restartAction.WasPressedThisFrame()) Restart();
        }

        private void HandlePlayerCaught()
        {
            if (_isGameOver) return;
            _isGameOver = true;

            foreach (var behaviour in _disableOnGameOver)
                if (behaviour != null) behaviour.enabled = false;

            if (_panel != null) _panel.SetActive(true);
            if (_audioSource != null && _gameOverClip != null) _audioSource.PlayOneShot(_gameOverClip);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Time.timeScale = 0f;
            _restartAction.Enable();
        }

        private void Restart()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }
}
