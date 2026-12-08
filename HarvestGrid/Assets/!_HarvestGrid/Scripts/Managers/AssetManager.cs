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
        if (transform.parent == null)
        {
            DontDestroyOnLoad(gameObject);
        }
    }
}