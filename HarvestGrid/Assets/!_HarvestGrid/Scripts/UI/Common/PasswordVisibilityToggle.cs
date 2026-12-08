using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HarvestGrid.UI.Common
{
    /// <summary>
    /// Nút Show/Hide Password tái sử dụng cho mọi TMP_InputField (Register, Login, Settings).
    /// Tự động ẩn lại mật khẩu khi panel được mở lại.
    /// </summary>
    [RequireComponent(typeof(Button))]
    public class PasswordVisibilityToggle : MonoBehaviour
    {
        [SerializeField] private TMP_InputField targetInputField;
        [SerializeField] private TextMeshProUGUI labelText;
        [SerializeField] private string showLabel = "SHOW";
        [SerializeField] private string hideLabel = "HIDE";

        private Button toggleButton;
        private bool isVisible;

        private void Awake()
        {
            toggleButton = GetComponent<Button>();
            if (toggleButton != null)
            {
                toggleButton.onClick.RemoveListener(ToggleVisibility);
                toggleButton.onClick.AddListener(ToggleVisibility);
            }

            SetVisibility(false);
        }

        private void OnEnable()
        {
            SetVisibility(false);
        }

        private void OnDestroy()
        {
            if (toggleButton != null)
            {
                toggleButton.onClick.RemoveListener(ToggleVisibility);
            }
        }

        public void ToggleVisibility()
        {
            SetVisibility(!isVisible);
        }

        public void SetVisibility(bool visible)
        {
            isVisible = visible;

            if (targetInputField != null)
            {
                int caretPos = targetInputField.caretPosition;
                targetInputField.contentType = isVisible
                    ? TMP_InputField.ContentType.Standard
                    : TMP_InputField.ContentType.Password;
                targetInputField.ForceLabelUpdate();
                targetInputField.caretPosition = caretPos;
            }

            if (labelText != null)
            {
                labelText.text = isVisible ? hideLabel : showLabel;
            }
        }
    }
}

