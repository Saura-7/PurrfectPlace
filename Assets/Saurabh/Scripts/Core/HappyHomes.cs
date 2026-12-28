using System;

/// <summary>
/// The shelter's score: how many cats have been placed well. It replaces reputation.
/// "static" means there is only one, and nothing has to be added to the scene.
/// </summary>
public static class HappyHomes
{
    public static int Score { get; private set; }   // goes up and down
    public static int Best { get; private set; }    // the highest it has been: unlocks use this, so they never lock again

    // Other scripts can ask to be told when the score changes (the HUD does)
    public static event Action Changed;

    public static void Add(int amount)
    {
        Score = Math.Max(0, Score + amount);   // never below 0
        Best = Math.Max(Best, Score);
        Changed?.Invoke();                     // "?." means: only if somebody is listening
    }

    // A new run starts from nothing
    public static void Reset()
    {
        Score = 0;
        Best = 0;
        Changed?.Invoke();
    }
}
