using LgTyLib.Modules.ConsoleCommand;
using UnityEngine;

public class Player : MonoBehaviour
{
    public static Player instace;
    public string cmdToRun = "";
    void OnEnable() => Cmd.Register(this);   // only needed for instance methods
    void OnDisable() => Cmd.Unregister(this);

    private void Start()
    {
        instace = GetComponent<Player>();
    }

    [Command("Heal the player")]
    void Heal(int amount = 10) {
        Debug.Log("Healed " +  amount);
    }

    [Command("Teleport")]
    static string Tp(Vector3 pos, Quaternion quaternion) {
        instace.transform.position = pos;
        instace.transform.rotation = quaternion;
        return "done";
    }

    [Command("SayHi")]
    public static void SayHi(string name ){

    }

    [Command("Spawn enemy")]
    static void Spawn(EnemyType type, int count = 1, Vector3 pos = default)
    { }

    [ContextMenu("Run Command")]
    public void RunCmd()
    {
        Cmd.Run(cmdToRun);
    }
}

public enum EnemyType
{
    One,
    Two,
}