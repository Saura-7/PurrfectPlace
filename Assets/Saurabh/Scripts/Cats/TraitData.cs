using UnityEngine;

/// <summary>
/// One hidden cat trait (Shy, Lap cat ...). This is only DATA, no behaviour.
/// A ScriptableObject is a data file you create in the Project window:
/// right-click > Create > Purrfect Place > Cat Trait.
/// Changing a trait means editing its file, not the code.
/// </summary>
[CreateAssetMenu(fileName = "Trait_", menuName = "Purrfect Place/Cat Trait")]
public class TraitData : ScriptableObject
{
    public string traitName;                  // "Shy"
    public Color color = Color.white;         // the colour of its dot and name on the cat tag
    [TextArea] public string revealLine;      // what the player reads once they know it

    [Header("Visible personality that hints at it")]
    public bool hasHint;                      // off for traits any cat can have (Night owl)
    public CatBehavior hint;

    [Header("Traits that cannot be on the same cat")]
    public TraitData[] neverWith;
}
