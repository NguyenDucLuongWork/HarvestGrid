using LgTyLib.Modules.AutoBindedPanel;
using System;
using UnityEngine;

[CreateAssetMenu(fileName = "LevelInfoViewSO", menuName = "Scriptable Objects/View/LevelInfoViewSO")]
public class LevelInfoViewSO : ViewSO<LevelInfoData>
{
    [UIField.Sync(nameof(LevelTextLink))]
    public string LevelText;
    string LevelTextLink => Data != null ? Data.LevelNumber.ToString() : "1";

    [UIField.Sync(nameof(TimeProgressLink))]
    public float TimeProgress;
    float TimeProgressLink => Data != null ? Mathf.Clamp01(Data.TimeProgress) : 1f;

    public void EnsureInitialized()
    {
        if (Data == null)
            SetData(new LevelInfoData());
    }
}

[Serializable]
public class LevelInfoData
{
    public int LevelNumber = 1;
    [Range(0f, 1f)]
    public float TimeProgress = 1f;
}
