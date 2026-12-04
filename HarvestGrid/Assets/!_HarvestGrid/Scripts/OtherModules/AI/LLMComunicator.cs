using LLMUnity;
using System;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>LLM access is intentionally limited to rewriting one short help hint.</summary>
public class LLMComunicator : MonoBehaviour
{
    [SerializeField] private LLMAgent llmAgent;
    private bool isRequesting;

    public async Task<string> HumanizeHintAsync(string hint)
    {
        if (llmAgent == null || string.IsNullOrWhiteSpace(hint) || isRequesting)
            return hint;

        const string instruction = "Rewrite this game hint naturally and warmly. Keep its meaning. Reply with one short sentence only:\n";
        isRequesting = true;
        try
        {
            string reply = await llmAgent.Chat(instruction + hint);
            return string.IsNullOrWhiteSpace(reply) ? hint : reply.Trim().Trim('"', '\'', '“', '”');
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[LLM] Hint rewrite failed: {e.Message}", this);
            return hint;
        }
        finally
        {
            isRequesting = false;
        }
    }
}
