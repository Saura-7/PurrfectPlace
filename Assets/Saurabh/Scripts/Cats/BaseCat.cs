using UnityEngine;

public class BaseCat : MonoBehaviour
{
    [Header("3D Components")]
    // public MeshRenderer catMeshRenderer; // Using MeshRenderer for the prototype cube
    public Renderer[] bodyRenderers; // Every part that should receive the pattern material
    public Animator catAnimator;
    public AudioSource catAudio;

    [Header("Current Traits (DNA)")]
    [SerializeField] private CatBehavior currentBehavior;
    [SerializeField] private CatBody currentBody;
    [SerializeField] private CatPattern currentPattern;

    [Header("MVP Gameplay Stats")]
    public bool isAvailable = true; // True if waiting on a shelf. False if a customer claimed it.

    // The cat's worth and care costs now live in CareRules (one place to tune them)

    public const int MaxLevel = 6;

    [Range(0, MaxLevel)] public int feedingLevel = 0;
    [Range(0, MaxLevel)] public int cleanlinessLevel = 0;

    public bool CanUpgradeFeeding => feedingLevel < MaxLevel;
    public bool CanUpgradeCleanliness => cleanlinessLevel < MaxLevel;
    public int TotalCare => feedingLevel + cleanlinessLevel;   // 0 to 12, decides the care tier
    // The top of the cat's head in the world (used by the info tag)
    public Vector3 TopPosition
    {
        get
        {
            Bounds b = WorldBounds();
            return b.center + Vector3.up * b.extents.y;
        }
    }

    // The middle of the cat's body in the world (used by the pop-up numbers)
    public Vector3 CenterPosition => WorldBounds().center;

    // An invisible box around the cat, in world space.
    // We use the collider first: it's the same box the crosshair raycast hits, so it's always where the cat is.
    // (The cat prefab's ROOT has a MeshRenderer with no mesh. Its bounds never move, so they stay
    //  wherever the cat was created: fine for starter cats made in a cage, wrong for a Giver's cat made at the door.)
    private Bounds WorldBounds()
    {
        Collider col = GetComponent<Collider>();
        if (col != null && col.enabled) return col.bounds;

        // Fallback: the first renderer that actually draws a mesh
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            MeshFilter filter = r.GetComponent<MeshFilter>();
            bool drawsSomething = !(r is MeshRenderer) || (filter != null && filter.sharedMesh != null);
            if (drawsSomething) return r.bounds;
        }
        return new Bounds(transform.position, Vector3.zero);
    }

    // ==========================================
    // HIDDEN TRAITS
    // ==========================================

    // Rolled once by CatFactory. Starts as an empty list, so it is never null.
    public TraitData[] Traits { get; private set; } = new TraitData[0];

    public void SetTraits(TraitData[] traits) => Traits = traits;

    // How many the player has discovered. There are two ways, and they add up:
    //   care: Average shows 1, Well-cared or better shows 2
    //   play: every minigame you win shows 1 more
    // Neither ever goes down, so a trait that has appeared never hides again.
    public int KnownTraits
    {
        get
        {
            CareTier tier = CareRules.TierOf(TotalCare);
            int fromCare = tier >= CareTier.WellCared ? 2 : tier >= CareTier.Average ? 1 : 0;
            return Mathf.Min(fromCare + traitsFromPlay, Traits.Length);   // never more than the cat actually has
        }
    }

    // ==========================================
    // PLAYTIME (see PlaytimeManager)
    // ==========================================

    private int traitsFromPlay;   // how many traits she told you by playing

    // A star: you know both her traits AND you played with her after that. It can't be bought.
    public bool IsStar { get; private set; }

    // True once you have won a minigame with her. Trust never drops.
    public bool TrustsYou => traitsFromPlay > 0 || IsStar;

    /// <summary>
    /// You won a minigame with this cat. She tells you a trait she was still hiding, and we return it.
    /// If there was nothing left to tell, she becomes a star, and we return null ("nothing").
    /// </summary>
    public TraitData LearnFromPlay()
    {
        if (KnownTraits >= Traits.Length)
        {
            IsStar = true;
            return null;
        }

        traitsFromPlay++;
        return Traits[KnownTraits - 1];   // lists count from 0, so the 1st trait is number 0
    }

    // RARE CATS (see CatFactory.MakeRare)
    public bool IsRare { get; set; }     // a special cat: worth more, looks different
    public bool OnHold { get; set; }     // rare cats arrive on hold: Takers skip them until YOU decide
    public bool IsResident { get; set; } // kept by the player: lives on a resident spot, needs no care
    public string CatName { get; set; } = "";   // empty = not named yet (strays arrive like this)
    public bool NeedsName => string.IsNullOrEmpty(CatName);   // true when there is no text in her name

    // "Biscuit" for a named cat, otherwise e.g. "The lazy one"
    public string DisplayName
    {
        get
        {
            if (!string.IsNullOrEmpty(CatName)) return CatName;
            switch (currentBehavior)
            {
                case CatBehavior.Lazy:     return "The lazy one";
                case CatBehavior.Skittish: return "The shy one";
                case CatBehavior.Angry:    return "The grumpy one";
                default:                   return "The playful one";
            }
        }
    }

    /// <summary>Gives the cat a different coat (used for rare cats).</summary>
    public void SetCoat(Material coat)
    {
        if (coat == null) return;
        ApplyCoat(coat);
    }

    // True while the cat sits on the reception desk during a deal (set by CustomerAI)
    public bool OnDesk { get; set; }

    // True while the player is carrying this cat in their hands (set by PlayerCarry)
    public bool IsCarried { get; set; }

    // "Belongs to a customer right now": in their hands OR on the desk in a deal.
    // Care and reactions check this, so you can't feed a cat that's being sold or bought.
    public bool IsHeldByCustomer => OnDesk || GetComponentInParent<CustomerAI>() != null;

    // How this cat's meows and purrs sound. All cats share one clip; pitch and volume give each personality its voice.
    public float VoicePitch
    {
        get
        {
            switch (currentBehavior)
            {
                case CatBehavior.Lazy:     return 0.85f;   // low and slow
                case CatBehavior.Skittish: return 1.3f;    // high and quick
                case CatBehavior.Angry:    return 0.95f;   // a little low, said firmly (louder)
                default:                   return 1.1f;    // playful: bright
            }
        }
    }

    public float VoiceVolume
    {
        get
        {
            switch (currentBehavior)
            {
                case CatBehavior.Lazy:     return 0.75f;   // can barely be bothered
                case CatBehavior.Skittish: return 0.8f;    // shy
                case CatBehavior.Angry:    return 1.15f;   // loud about it
                default:                   return 1f;
            }
        }
    }

    // ==========================================
    // MOVING THE CAT (hand, desk, cage)
    // ==========================================

    // The cat's real size in the world, remembered the first time it moves.
    // Why: a child's size is MULTIPLIED by its parent's size. If a parent is stretched
    // (a desk scaled to 3 x 1 x 1.5), the cat gets stretched too, and it keeps that shape
    // when it moves on. Re-applying the remembered size after every move undoes that.
    private Vector3 naturalSize;
    private bool hasNaturalSize;

    /// <summary>
    /// Puts the cat on a new spot (a hand, the desk, a cage) at its normal size.
    /// standOnSurface = true drops it so its feet touch the desk or cage floor below.
    /// size = 1 is her normal size. Only playtime uses another one, and the next MoveTo undoes it.
    /// </summary>
    public void MoveTo(Transform parent, bool standOnSurface = true, float size = 1f)
    {
        if (!hasNaturalSize)
        {
            naturalSize = transform.lossyScale;   // lossyScale = the size you actually see in the world
            hasNaturalSize = true;
        }

        // "false" = don't try to keep the old world position/size; we set them ourselves below
        transform.SetParent(parent, false);
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;

        // Divide by the parent's size, so (parent size x our local size) = our natural size
        Vector3 p = parent != null ? parent.lossyScale : Vector3.one;
        if (p.x != 0f && p.y != 0f && p.z != 0f)
            transform.localScale = new Vector3(naturalSize.x / p.x, naturalSize.y / p.y, naturalSize.z / p.z) * size;

        if (standOnSurface) StandOnSurface();
    }

    // Puts the cat in the hands with its feet resting on a floor point, e.g. the bottom of a basket
    public void MoveToHands(Transform handPoint, Transform floorPoint)
    {
        MoveTo(handPoint, standOnSurface: false);      // the normal move: right size, pivot on the hold point
        if (floorPoint == null) return;                // no basket set up: leave the cat where it is

        Bounds body = VisualBounds();                  // the box around everything the cat draws
        if (body.size == Vector3.zero) return;

        // body.min.y is the cat's feet. Lift the cat by the gap between its feet and the floor point
        transform.position += Vector3.up * (floorPoint.position.y - body.min.y);
    }  
    
    // Why this is needed: the cat model's pivot (the point Unity puts on the spot) is NOT at its feet.
    // Skinny and normal cats are scaled down around that pivot, so their feet ended up in the air,
    // and on the desk the big ones sank in. Instead of trusting the pivot, we find the real
    // surface under the cat and move the cat so the bottom of its body sits exactly on it.
    private void StandOnSurface()
    {
        Bounds body = VisualBounds();
        if (body.size == Vector3.zero) return;

        // Shoot a ray straight down from the TOP of the cat. Starting at the top (not the middle)
        // means it still finds the desk when the cat has sunk halfway into it.
        Vector3 start = new Vector3(body.center.x, body.max.y, body.center.z);
        RaycastHit[] hits = Physics.RaycastAll(start, Vector3.down, body.size.y + 2f, ~0, QueryTriggerInteraction.Ignore);

        // Find the closest hit that is not part of this cat
        float closest = float.MaxValue;
        float surfaceY = 0f;
        bool found = false;
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.transform.IsChildOf(transform)) continue;   // our own collider
            if (hit.distance < closest)
            {
                closest = hit.distance;
                surfaceY = hit.point.y;
                found = true;
            }
        }

        if (!found) return;   // nothing below (no collider): leave the cat where the spot put it

        // Lift (or lower) the cat by the gap between its feet and the surface
        transform.position += Vector3.up * (surfaceY - body.min.y);
    }

    // The box around everything the cat draws (body, head, tail), in world space.
    // Renderer bounds update the moment the cat moves, unlike collider bounds,
    // which only update on the next physics step.
    public Bounds VisualBounds()   // public: CatNap uses it to keep the feet on the floor
    {
        Bounds total = new Bounds(transform.position, Vector3.zero);
        bool first = true;
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;  // skip particles etc.
            if (first) { total = r.bounds; first = false; }
            else total.Encapsulate(r.bounds);   // grow the box to include this part
        }
        return total;
    }

    // Getters for subsystems to read the DNA
    public CatBehavior Behavior => currentBehavior;
    public CatBody Body => currentBody;
    public CatPattern Pattern => currentPattern;

    /// <summary>
    /// Called by the CatFactory right after spawning.
    /// </summary>
    public void InitializeCat(CatBehavior behavior, CatBody body, CatPattern pattern, Material material, AudioClip voiceClip)
    {
        // 1. Store DNA
        currentBehavior = behavior;
        currentBody = body;
        currentPattern = pattern;
        
        // Reset MVP Stats for new cats
        isAvailable = true;
        feedingLevel = 0;
        cleanlinessLevel = 0;
        traitsFromPlay = 0;
        IsStar = false;

        // 2. Apply Visuals & Audio
        if (material != null) ApplyCoat(material);
        if (catAudio != null && voiceClip != null) catAudio.clip = voiceClip;
        if (catAnimator != null) catAnimator.SetInteger("BehaviorType", (int)currentBehavior);
    }

    // Puts the coat material on every part in bodyRenderers.
    // A mesh can have SEVERAL material slots (the eyeballs have one per eye).
    // "sharedMaterial = coat" only fills the FIRST slot, so we fill every slot instead.
    private void ApplyCoat(Material coat)
    {
        foreach (Renderer part in bodyRenderers)
        {
            if (part == null) continue;

            Material[] slots = new Material[part.sharedMaterials.Length];   // one entry per slot
            for (int i = 0; i < slots.Length; i++) slots[i] = coat;
            part.sharedMaterials = slots;   // must assign the whole array back; editing it in place does nothing
        }
    }

    // Only these parts wear the coat. Eyes, nose, collar and lines keep the artist's own materials.
    private static readonly string[] furParts = { "body", "catHead", "tail"};

    [ContextMenu("Fill Body Renderers")]
    private void FillBodyRenderers()
    {
        var found = new System.Collections.Generic.List<Renderer>();
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))   // true = include hidden parts
            if (System.Array.IndexOf(furParts, r.name) >= 0) found.Add(r); // IndexOf gives -1 when the name isn't in the list
        bodyRenderers = found.ToArray();
        Debug.Log($"{name}: found {bodyRenderers.Length} of {furParts.Length} fur parts", this);
    }

    /// <summary>
    /// Called by Subsystems (like GroomingSubsystem) to make the cat react physically.
    /// </summary>
    public void PlayInteractAnimation()
    {
        if (catAnimator != null) catAnimator.SetTrigger("Interact");
        if (catAudio != null && catAudio.clip != null) catAudio.Play();
    }

    // ==========================================
    // MVP ECONOMY & STAT METHODS
    // ==========================================

    public void UpgradeFeeding()
    {
        if (feedingLevel < MaxLevel) feedingLevel++;
        // Debug.Log($"[BaseCat] Feeding level upgraded to {feedingLevel} for {name}");
        // MessageUI.Notify("Feeding level upgraded! to " + feedingLevel); // replaced by the pop-up number
    }

    public void UpgradeCleanliness()
    {
        if (cleanlinessLevel < MaxLevel) cleanlinessLevel++;
        // Debug.Log($"[BaseCat] Cleanliness level upgraded to {cleanlinessLevel} for {name}");
        // MessageUI.Notify("Cleanliness level upgraded! to " + cleanlinessLevel); // replaced by the pop-up number
    }

    public int CalculateFinalPrice()
    {
        // Base worth + worth per care point. The numbers are set in CareRules.
        return CareRules.Value(this);
    }
}