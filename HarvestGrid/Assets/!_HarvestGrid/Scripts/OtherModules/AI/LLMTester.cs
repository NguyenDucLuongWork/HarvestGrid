
using LgTyLib.Modules.DataPersistence;
using LLMUnity;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

public class LLMTester : MonoBehaviour, IDataPersistence
{
    [Header("LLM")]
    [SerializeField] private LLMAgent llmAgent;

    [Header("Prompt")]
    [TextArea(3, 6)]
    [SerializeField] private string question = "Hello! Tell me about yourself.";

    private bool isRequesting;

    [ContextMenu("Ask LLM")]
    public async void Ask()
    {
        if (llmAgent == null)
        {
            Debug.LogError("LLMAgent is not assigned!", this);
            return;
        }

        if (string.IsNullOrWhiteSpace(question))
        {
            Debug.LogWarning("Question is empty.", this);
            return;
        }

        await AskAsync(question);
    }

    public async Task<string> AskAsync(string prompt)
    {
        if (llmAgent == null)
        {
            Debug.LogError("LLMAgent is not assigned!", this);
            return null;
        }

        try
        {
            Debug.Log($"[LLM] Asking:\n{prompt}", this);

            string reply = await llmAgent.Chat(prompt);

            Debug.Log($"[LLM] Reply:\n{reply}", this);

            return reply;
        }
        catch (Exception e)
        {
            Debug.LogError($"[LLM] Request failed: {e}", this);
            return null;
        }
    }

    private async Task AskForRecommendationAsync(GameData gameData)
    {
        if (isRequesting)
        {
            Debug.LogWarning("[LLM] Already requesting a recommendation.", this);
            return;
        }

        if (llmAgent == null)
        {
            Debug.LogError("LLMAgent is not assigned!", this);
            return;
        }

        isRequesting = true;

        try
        {
            string prompt = BuildRecommendationPrompt(gameData);

            string reply = await llmAgent.Chat(prompt);

            Debug.Log($"[LLM] Player Recommendation:\n{reply}", this);
        }
        catch (Exception e)
        {
            Debug.LogError($"[LLM] Recommendation failed: {e}", this);
        }
        finally
        {
            isRequesting = false;
        }
    }

    private const int MaxScenariosInPrompt = 3;

    private string BuildRecommendationPrompt(GameData gameData)
    {
        StringBuilder prompt = new StringBuilder();
        AIHelper helper = AIHelper.Instance;

        if (helper != null && helper.Snapshot != null)
        {
            AIWorldSnapshot snap = helper.Snapshot;

            prompt.Append("State: ")
                .Append($"Money={snap.money}, ")
                .Append($"EmptySlots={snap.emptySlots}/{snap.totalSlots}, ")
                .Append($"Harvestable={snap.harvestablePlants}, ")
                .Append($"Growing={snap.growingPlants}, ")
                .Append($"FreeCells={snap.freeCells}, ")
                .Append($"ResourceCov={snap.resourceCoverage:P0}.")
                .AppendLine();

            if (snap.cropProgress != null && snap.cropProgress.Count > 0)
            {
                prompt.Append("Goals: ");
                for (int i = 0; i < snap.cropProgress.Count; i++)
                {
                    CropProgress goal = snap.cropProgress[i];
                    if (i > 0) prompt.Append(", ");
                    prompt.Append($"{goal.cropID} {goal.owned}/{goal.required} (+{goal.pending} growing)");
                }
                prompt.AppendLine();
            }

            AppendTopScenarios(prompt, helper.Scenarios);
        }
        else
        {
            prompt.AppendLine("State: Snapshot unavailable.");
        }

        prompt.AppendLine("Give the single best next action in 1 short sentence (max 20 words).");
        return prompt.ToString();
    }

    private static void AppendTopScenarios(StringBuilder prompt, IReadOnlyList<AIScenario> scenarios)
    {
        if (scenarios == null || scenarios.Count == 0)
        {
            prompt.AppendLine("Options: Wait.");
            return;
        }

        int added = 0;
        for (int i = 0; i < scenarios.Count && added < MaxScenariosInPrompt; i++)
        {
            AIScenario s = scenarios[i];
            if (s == null || float.IsNegativeInfinity(s.score))
                continue;

            if (added == 0)
                prompt.AppendLine("Top options:");

            added++;
            prompt.AppendLine($"{added}. {s.description}");
        }

        if (added == 0)
            prompt.AppendLine("Options: Wait.");
    }

    public void LoadGame(GameData gameData)
    {
    }

    public void SaveGame(ref GameData gameData)
    {
        // Start the request without blocking the save operation.
        _ = AskForRecommendationAsync(gameData);
    }
}
