using UnityEngine;

// The kind of adopter. Walk-ins queue at the till, specials use the side counter, red flags are the warning ones.
public enum AdopterKind { WalkIn, Special, RedFlag }

/// <summary>
/// One customer card (who they are, what they say, which cat suits them).
/// This is only DATA, no behaviour, exactly like TraitData.
/// Create one: right-click in the Project window > Create > Purrfect Place > Adopter.
/// </summary>
[CreateAssetMenu(fileName = "Adopter_", menuName = "Purrfect Place/Adopter")]
public class AdopterData : ScriptableObject
{
    [Header("Who they are")]
    public string displayName;              // "Elif and the kids"
    public string archetype;                // "Young family"
    public AdopterKind kind;
    [Min(1)] public int fromDay = 1;        // the first day they can appear
    [Min(0)] public int fromHomes = 0;      // Happy Homes needed to unlock them (0 = open from the start)

    [Header("What they say")]
    [TextArea] public string[] openingLines;    // several lines, so they don't repeat themselves
    public string[] keyWords;                   // words to highlight inside the line

    [Header("Tags shown under their name")]
    public string lifeTag;                  // hints at what they can't handle
    public string wishTag;                  // hints at what they love

    [Header("Matching")]
    public TraitData loves;                 // the trait that makes a good home
    public TraitData cantHandle;            // the trait that makes a bad match

    [Header("Money")]
    public float offerMultiplier = 1f;      // times the cat's worth: 1.4 high, 1 medium, 0.7 low

    [Header("If it goes badly (for the newspaper)")]
    [TextArea] public string badMatchLine;
}