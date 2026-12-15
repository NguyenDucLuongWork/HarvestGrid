using LgTyLib.Core;
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public class AssetManager : BaseSingleton<AssetManager>
{
    public Sprite[] slotSpriteByLevels;

    protected override void Awake()
    {
        base.Awake();
        //if (transform.parent == null)
        //{
        //    DontDestroyOnLoad(gameObject);
        //}
    }

    [Header("AI knowledge catalog")]
    public List<PlantPrototype> plantPrototypes = new();
    public List<CropSO> cropAssets = new();

#if UNITY_EDITOR
    [ContextMenu("Refresh AI Catalogs From Project Assets")]
    private void RefreshAICatalogs()
    {
        UnityEditor.Undo.RecordObject(this, "Refresh AI Catalogs");
        plantPrototypes ??= new List<PlantPrototype>();
        cropAssets ??= new List<CropSO>();
        plantPrototypes.Clear();
        foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:PlantPrototype"))
        {
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            PlantPrototype asset = UnityEditor.AssetDatabase.LoadAssetAtPath<PlantPrototype>(path);
            if (asset != null) plantPrototypes.Add(asset);
        }

        cropAssets.Clear();
        foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:CropSO"))
        {
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            CropSO asset = UnityEditor.AssetDatabase.LoadAssetAtPath<CropSO>(path);
            if (asset != null) cropAssets.Add(asset);
        }

        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"[AssetManager] AI catalogs: {plantPrototypes.Count} plants, {cropAssets.Count} crops.", this);
    }
#endif
}
