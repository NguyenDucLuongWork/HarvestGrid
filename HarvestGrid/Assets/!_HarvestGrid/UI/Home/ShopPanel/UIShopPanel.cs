using LgTyLib.Modules.AutoBindedPanel;
using UnityEngine;

public class UIShopPanel : BindedPanel
{
    [SerializeField, Tooltip("CLI unlock command: cli debug_mode <this value>")]
    private string developerAccessCode = "150200";

    protected override object DataSource => null;

    protected override void OnBound()
    {
        base.OnBound();

        AIChatBox chatBox = GetComponent<AIChatBox>();
        if (chatBox == null)
            chatBox = gameObject.AddComponent<AIChatBox>();

        chatBox.SetDeveloperAccessCode(developerAccessCode);
        chatBox.BindChatUI(root);
    }
}
