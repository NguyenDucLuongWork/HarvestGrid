using GameJson;
using UnityEngine;

public class LLMUser : MonoBehaviour
{
    [TextArea(5, 20)]
    public string data;

    public PlantPrototype so;

    [ContextMenu("DebugJson (For AI)")]
    public void DebugJsonForAI()
    {
        if (so != null && so.plant != null)
        {
            data = CleanJson.SimplifyObject(so.plant, CleanJson.Options.ForAI());
            Debug.Log(data);
        }
    }
}
