
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

namespace LgTyLib.Modules
{
    public class CheatToggle : MonoBehaviour
    {
        [Header("Target")]
        [SerializeField] private GameObject targetPanel;

        [Header("Swipe Settings")]
        [SerializeField] private float minSwipeDistance = 100f;
        [SerializeField] private float maxSwipeDuration = 1f;
        [SerializeField] private float maxSequenceGap = 1.5f;

        [Header("Events")]
        public UnityEvent onCheatActivated;

        // -1 = Left, 1 = Right
        private readonly int[] sequence = { -1, 1, 1, -1, 1 };

        private int sequenceIndex;
        private Vector2 startPosition;
        private float startTime;
        private float lastSwipeTime;
        private bool isTracking;

        private void Update()
        {
            Vector2 position;
            bool down;
            bool up;

            if (!ReadInput(out position, out down, out up))
                return;

            if (sequenceIndex > 0 &&
                Time.unscaledTime - lastSwipeTime > maxSequenceGap)
            {
                ResetSequence();
            }

            if (down)
            {
                startPosition = position;
                startTime = Time.unscaledTime;
                isTracking = true;
            }

            if (up && isTracking)
            {
                isTracking = false;

                float duration = Time.unscaledTime - startTime;
                float deltaX = position.x - startPosition.x;

                if (duration > maxSwipeDuration ||
                    Mathf.Abs(deltaX) < minSwipeDistance)
                    return;

                int direction = deltaX < 0 ? -1 : 1;
                RegisterSwipe(direction);
            }
        }

        private bool ReadInput(
            out Vector2 position,
            out bool down,
            out bool up)
        {
            position = Vector2.zero;
            down = false;
            up = false;

            if (Touchscreen.current != null &&
                Touchscreen.current.primaryTouch.press.isPressed)
            {
                var touch = Touchscreen.current.primaryTouch;

                position = touch.position.ReadValue();
                down = touch.press.wasPressedThisFrame;
                up = touch.press.wasReleasedThisFrame;

                return true;
            }

            if (Mouse.current != null)
            {
                position = Mouse.current.position.ReadValue();
                down = Mouse.current.leftButton.wasPressedThisFrame;
                up = Mouse.current.leftButton.wasReleasedThisFrame;

                return true;
            }

            return false;
        }

        private void RegisterSwipe(int direction)
        {
            if (sequenceIndex == 0)
            {
                if (direction != sequence[0])
                    return;
            }
            else if (direction != sequence[sequenceIndex])
            {
                ResetSequence();

                if (direction != sequence[0])
                    return;
            }

            sequenceIndex++;
            lastSwipeTime = Time.unscaledTime;

            Debug.Log(
                $"[CheatToggle] Swipe {sequenceIndex}/{sequence.Length}");

            if (sequenceIndex >= sequence.Length)
            {
                TogglePanel();
                ResetSequence();
            }
        }

        private void TogglePanel()
        {
            if (targetPanel == null)
                return;

            targetPanel.SetActive(!targetPanel.activeSelf);

            Debug.Log(
                $"[CheatToggle] Cheat panel: {targetPanel.activeSelf}");

            onCheatActivated?.Invoke();
        }

        private void ResetSequence()
        {
            sequenceIndex = 0;
        }
    }
}
