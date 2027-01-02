using System;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// What EVERY evening minigame has in common: a camera, a spot for the cat, and a way to say "finished".
///
/// "abstract" means you can't put this script on an object by itself. It is a template:
/// CatchGame (grumpy) fills in the blanks, and the other three games will do the same.
/// That way PlaytimeManager can start any of them without knowing which one it is.
/// </summary>
public abstract class MiniGame : MonoBehaviour
{
    [Header("Every minigame has these")]
    [SerializeField] private CatBehavior personality;        // which cats play this game
    [SerializeField] private Transform catSpot;              // where the cat stands
    [SerializeField] protected CinemachineCamera gameCamera; // "protected" = the games themselves may use it too

    public CatBehavior Personality => personality;
    public Transform CatSpot => catSpot;

    /// <summary>True between Begin and Finished.</summary>
    public bool IsRunning { get; private set; }

    /// <summary>Called once when the game is over. true = won, false = lost or stopped early.</summary>
    public event Action<bool> Finished;

    protected virtual void Awake()
    {
        if (gameCamera != null) gameCamera.gameObject.SetActive(false);   // only on while playing
    }

    /// <summary>Put everything ready. The screen is covered, and the cat already stands on her spot.</summary>
    public virtual void SetUp(BaseCat cat)
    {
        if (gameCamera != null) gameCamera.gameObject.SetActive(true);
    }

    /// <summary>The screen is clear: start playing.</summary>
    public void Begin()
    {
        IsRunning = true;
        OnBegin();
    }

    /// <summary>The player doesn't want to play any more.</summary>
    public void GiveUp() => Finish(false);

    /// <summary>Put everything back. The screen is covered again.</summary>
    public virtual void CleanUp()
    {
        if (gameCamera != null) gameCamera.gameObject.SetActive(false);
    }

    // The part that is different for each game
    protected abstract void OnBegin();

    // The games call this when they are over
    protected void Finish(bool won)
    {
        if (!IsRunning) return;   // never finish twice
        IsRunning = false;
        StopAllCoroutines();
        Finished?.Invoke(won);
    }
}
