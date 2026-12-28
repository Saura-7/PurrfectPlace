using System.Collections.Generic;
using UnityEngine;

public class CatFactory : MonoBehaviour
{
    // Singleton so subsystems (like a Delivery Truck) can easily call it
    public static CatFactory Instance { get; private set; }

    [Header("The Blueprint")]
    public GameObject catPrefab; // Drag your Cat_Prototype cube here

    [Header("Prototype Assets (Programmer Art)")]
    // 0=Solid(Red), 1=Spotted(Blue), 2=Calico(Green), 3=Tuxedo(Black)
    public Material[] patternMaterials; 

    [Header("Hidden traits")]
    [SerializeField] private TraitData[] traitLibrary;                  // drag all six trait files here
    [SerializeField, Range(0f, 1f)] private float hintChance = 0.6f;    // how often the personality hints at the first trait

    [Header("Rare cats")]
    [SerializeField, Range(0f, 1f)] private float rareChance = 0.04f;   // 0.04 = about 1 in 25 cats from Givers and strays
    [SerializeField] private int guaranteedRareByDay = 2;   // if none has appeared yet, the first cat from this day on is rare
    [SerializeField] private Material rareCoat;             // optional special coat (leave empty to keep the normal pattern)
    [SerializeField] private GameObject rareSparklePrefab;  // a looping sparkle particle effect that follows the cat

    private bool rareSeen;   // has a rare cat appeared yet this session?
    public bool RareSeen => rareSeen;   // read-only, so the pause menu can hide the rare controls until then

    private void Awake()
    {
        if (Instance != null && Instance != this) Destroy(gameObject);
        else Instance = this;
    }

    /// <summary>
    /// Generates a cat at the given location. Any trait you don't pass is random.
    /// "CatBehavior?" means "a CatBehavior OR null" (null = pick one at random).
    ///     GenerateRandomCat(pos)                              → fully random
    ///     GenerateRandomCat(pos, behavior: CatBehavior.Lazy) → lazy, the rest random
    /// </summary>
    public BaseCat GenerateRandomCat(Vector3 spawnPosition,
                                     CatBehavior? behavior = null, CatBody? body = null, CatPattern? pattern = null)
    {
        GameObject newCatObj = Instantiate(catPrefab, spawnPosition, Quaternion.identity);
        return SetupCat(newCatObj, behavior, body, pattern);
    }

    // ==========================================
    // RARE CATS
    // ==========================================

    // Should the next cat from a Giver or stray finder be rare?
    private bool RollRare()
    {
        int day = DayManager.Instance != null ? DayManager.Instance.Day : 1;

        // Every player should meet one: if none has shown up by day 2, this one is rare
        if (!rareSeen && day >= guaranteedRareByDay) return true;

        // Day 1 is for learning the basics: no surprise rare cats during the tutorial
        if (day < guaranteedRareByDay) return false;

        return Random.value < rareChance;
    }

    /// <summary>
    /// Turns a cat into a rare cat: worth more, a special look, sparkles, and On hold
    /// (so a customer can't take it before the player decides what to do with it).
    /// </summary>
    public void MakeRare(BaseCat cat)
    {
        if (cat == null || cat.IsRare) return;

        rareSeen = true;
        cat.IsRare = true;
        cat.OnHold = true;
        cat.SetCoat(rareCoat);

        if (rareSparklePrefab != null)
        {
            // A child of the cat, so the sparkles follow it into the cage, the desk and hands
            GameObject sparkle = Instantiate(rareSparklePrefab, cat.transform);
            sparkle.transform.position = cat.CenterPosition;
        }

        cat.name += " [RARE]";
    }

    // ==========================================
    // HIDDEN TRAITS
    // ==========================================

    // Two different traits that can live together. The first often matches the visible personality.
    private TraitData[] RollTraits(CatBehavior behavior)
    {
        TraitData first = null;

        // Sometimes pick from the traits this personality hints at, so watching the cat means something
        if (Random.value < hintChance)
            first = PickTrait(t => t.hasHint && t.hint == behavior);

        if (first == null) first = PickTrait(t => true);       // any trait
        if (first == null) return new TraitData[0];            // library not filled in yet

        TraitData second = PickTrait(t => t != first && !Clash(first, t));
        return second == null ? new[] { first } : new[] { first, second };
    }

    // A random trait that passes the test, or null if none does.
    // "System.Predicate<TraitData>" is a question you pass in: it takes a trait and answers yes or no.
    private TraitData PickTrait(System.Predicate<TraitData> allowed)
    {
        if (traitLibrary == null) return null;

        List<TraitData> options = new List<TraitData>();
        foreach (TraitData trait in traitLibrary)
            if (trait != null && allowed(trait)) options.Add(trait);

        return options.Count == 0 ? null : options[Random.Range(0, options.Count)];
    }

    // Checked both ways, so you only need to set "never with" on one of the two files
    private static bool Clash(TraitData a, TraitData b)
    {
        return (a.neverWith != null && System.Array.IndexOf(a.neverWith, b) >= 0)
            || (b.neverWith != null && System.Array.IndexOf(b.neverWith, a) >= 0);
    }

    // --- Helper Methods ---

    // A generic helper to pick a random item from any Enum
    private T GetRandomEnum<T>()
    {
        System.Array values = System.Enum.GetValues(typeof(T));
        return (T)values.GetValue(Random.Range(0, values.Length));
    }

    // A temporary method to visualize the body types without 3D models
    private void ApplyPrototypeScale(Transform catTransform, CatBody bodyType)
{
    Vector3 baseScale = catTransform.localScale; // keep the model's own scale (118.55)

    switch (bodyType)
    {
        case CatBody.Normal:
            break; // leave it as it is
        case CatBody.Chonky:
            catTransform.localScale = new Vector3(baseScale.x * 1.5f, baseScale.y * 1.5f, baseScale.z * 1.5f);
            break;
        case CatBody.Skinny:
            catTransform.localScale = new Vector3(baseScale.x * 0.5f, baseScale.y * 0.5f, baseScale.z * 0.5f);
            break;
    }
}

        // Add this method to your existing CatFactory.cs
    public BaseCat GenerateGiverCat(Transform handPoint)
    {
        // Spawn without a parent first, so the cat keeps its normal size
        GameObject newCatObj = Instantiate(catPrefab, handPoint.position, handPoint.rotation);
        // "true" = keep the cat's world size when attaching it to the hand
        newCatObj.transform.SetParent(handPoint, true);
        BaseCat newCat = SetupCat(newCatObj);

        // IMPORTANT: set the stats AFTER SetupCat, because InitializeCat resets them to 0
        newCat.feedingLevel = Random.Range(0, 3);      // 0, 1 or 2 (the max value is excluded)
        newCat.cleanlinessLevel = Random.Range(0, 3);  // 0, 1 or 2

        if (RollRare()) MakeRare(newCat);

        return newCat;
    }

    // Shared setup used by every way of creating a cat
    private BaseCat SetupCat(GameObject catObj,
                             CatBehavior? behavior = null, CatBody? body = null, CatPattern? pattern = null)
    {
        // 1. Roll the dice for the DNA (Enums), unless a trait was chosen.
        // "a ?? b" means "use a, but if a is null use b".
        CatBehavior randomBehavior = behavior ?? GetRandomEnum<CatBehavior>();
        CatBody randomBody = body ?? GetRandomEnum<CatBody>();
        CatPattern randomPattern = pattern ?? GetRandomEnum<CatPattern>();

        // 2. Pick the material from the Pattern enum
        BaseCat catScript = catObj.GetComponent<BaseCat>();
        Material selectedMat = patternMaterials[(int)randomPattern];

        // 3. Initialize the data inside the cat
        catScript.InitializeCat(randomBehavior, randomBody, randomPattern, selectedMat, null);

        catScript.SetTraits(RollTraits(randomBehavior));

        // 4. PROTOTYPE ONLY: change the shape of the cube based on body type
        ApplyPrototypeScale(catObj.transform, randomBody);

        // 5. Rename for easy debugging in the Hierarchy
        catObj.name = $"Cat [{randomPattern} | {randomBody} | {randomBehavior}]";

        return catScript;
    }
}