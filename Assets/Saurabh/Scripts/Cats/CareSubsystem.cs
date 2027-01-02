using UnityEngine;
using UnityEngine.InputSystem;

public class CareSubsystem : MonoBehaviour
{
    private readonly string systemName = "CareSubsystem";

    [Header("Economy Settings")]
    // public int careCost = 10; // OLD: one flat cost. Costs now rise per level, see CareRules
    [SerializeField] private float maxInteractionDistance = 5f; // Max distance to interact with a cat

    private InputSystem_Actions inputActions;
    private InputAction cleanAction;   // E / right shoulder (was named LeftShoulder)
    private InputAction feedAction;    // Q / left shoulder  (was named RightShoulder)
    private InputAction petAction;
    private InputAction optionsAction;

    [Header("Petting")]
    [SerializeField] private float petCooldown = 0.6f;   // seconds between pets, so mashing R doesn't spam hearts
    private float nextPetTime;
    // private InputAction interact1Action;

    [Header("Hold to care")]
    [SerializeField] private float holdDuration = 0.4f;   // seconds you must hold Q or E
    private float holdTimer;        // how long we've been holding so far
    private bool holdingFeed;       // true = Q (feed), false = E (clean)
    private BaseCat holdCat;        // the cat the hold started on (null = not holding)
    private bool waitForRelease;    // true after a level was bought: ignore the key until released

    // 0 to 1 for the UI ring. "=>" makes a read-only property: other scripts can read it but not change it.
    // Mathf.Clamp01 keeps the number between 0 and 1 so the ring never overfills.
    public float HoldProgress => holdCat == null ? 0f : Mathf.Clamp01(holdTimer / holdDuration);

    void OnEnable()
    {
        inputActions = new InputSystem_Actions();
        feedAction = inputActions.Player.FeedCat;
        cleanAction = inputActions.Player.CleanCat;
        petAction = inputActions.Player.PetCat;
        optionsAction = inputActions.Player.CatOptions;
        // interact1Action = inputActions.Player.Interact1;
        inputActions.Enable();
    }

    // Every "new InputSystem_Actions()" must be turned off and thrown away when we're done,
    // or Unity warns "InputSystem_Actions...Disable() has not been called" (a small leak) when Play stops.
    void OnDisable()
    {
        if (inputActions == null) return;
        inputActions.Disable();
        inputActions.Dispose();
        inputActions = null;
        CancelHold();
        waitForRelease = false;
    }

    private void Update()
    {
        // 1. DRAW THE RAYCAST EVERY FRAME (Continuous Visualization)
        if (Camera.main != null)
        {
            // CRITICAL: This must be Camera.main.transform, not just "transform"
            Vector3 rayOrigin = Camera.main.transform.position;
            Vector3 rayDirection = Camera.main.transform.forward;

            // Draws a permanent blue laser in the Scene view exactly where the camera is looking
            Debug.DrawRay(rayOrigin, rayDirection * maxInteractionDistance, Color.blue);
        }

        // 2. CHECK FOR INPUTS
        UpdateHold();   // feed and clean now work by holding the key

        if (petAction.WasPressedThisFrame())
        {
            TryPetCat();
        }
        else if (optionsAction.WasPressedThisFrame())
        {
            TryOpenCatOptions();
        }
    }

    // Which cat is the crosshair on right now? (null if none)
    private BaseCat LookedAtCat()
    {
        if (Camera.main == null) return null;
        Ray ray = new Ray(Camera.main.transform.position, Camera.main.transform.forward);
        if (!Physics.Raycast(ray, out RaycastHit hit, maxInteractionDistance)) return null;
        return hit.collider.GetComponent<BaseCat>();
    }

    // The "can this happen?" checks, split out so we can run them on press AND on completion.
    // Returns true if care is allowed; otherwise shows the message and returns false.
    private bool CanCare(BaseCat cat, bool isFeeding)
    {
        // No money in the evening. Say nothing, because no prompt offered it.
        if (PlaytimeManager.IsEvening) return false;

        if (cat.IsHeldByCustomer)
        {
            MessageUI.Notify("This cat is with a customer.");
            return false;
        }

        // A resident needs no care: do nothing, quietly, because no prompt offered it
        if (cat.IsResident) return false;

        // Stop before spending any money if this stat is already maxed
        bool canUpgrade = isFeeding ? cat.CanUpgradeFeeding : cat.CanUpgradeCleanliness;
        if (!canUpgrade)
        {
            Debug.Log($"{cat.name} is already at max level for this stat. No GP spent.");
            MessageUI.Notify("This stat is already at max level!");
            if (cat.TryGetComponent(out CatReaction fullReaction)) fullReaction.PlayDenied();
            return false;
        }

        int careCost = CareRules.NextCost(cat, isFeeding);   // the price of THIS level (5, 8, 11 ...)
        if (CoreEconomySystem.Instance.GetGP(systemName) < careCost)
        {
            Debug.LogWarning("Not enough GP!");
            MessageUI.Notify($"Not enough GP! This care costs {careCost} GP.", ToastKind.Bad);
            if (cat.TryGetComponent(out CatReaction poorReaction)) poorReaction.PlayDenied();
            return false;
        }

        return true;
    }

    private void BeginHold(bool isFeeding)
    {
        BaseCat cat = LookedAtCat();
        if (cat == null || !CanCare(cat, isFeeding)) return;   // refused on press: no ring, no waiting
        holdingFeed = isFeeding;
        holdCat = cat;
        holdTimer = 0f;
    }

    private void CancelHold()
    {
        holdCat = null;
        holdTimer = 0f;
    }

    private void UpdateHold()
    {
        bool feedHeld = feedAction.IsPressed();      // IsPressed = true on EVERY frame the key is down
        bool cleanHeld = cleanAction.IsPressed();    // (WasPressedThisFrame is only true on the first frame)

        if (!feedHeld && !cleanHeld)                 // nothing held: reset, and allow a new hold
        {
            CancelHold();
            waitForRelease = false;
            return;
        }

        if (waitForRelease) return;                  // we already bought a level this hold

        if (holdCat == null)                         // not holding yet: a fresh press can start one
        {
            if (feedAction.WasPressedThisFrame()) BeginHold(true);
            else if (cleanAction.WasPressedThisFrame()) BeginHold(false);
            return;
        }

        // Holding: cancel if the key was let go, the crosshair left the cat, or a customer took it
        bool stillHeld = holdingFeed ? feedHeld : cleanHeld;
        if (!stillHeld || LookedAtCat() != holdCat || holdCat.IsHeldByCustomer)
        {
            CancelHold();
            return;
        }

        holdTimer += Time.deltaTime;                 // 0 while paused, so the ring freezes by itself
        if (holdTimer >= holdDuration)
        {
            TryCareForCat(holdingFeed);              // buy exactly one level
            CancelHold();
            waitForRelease = true;
        }
    }

    // F on a cat: name or rename it. A rare cat on hold, or a resident, also gets keep / adopt.
    private void TryOpenCatOptions()
    {
        if (Camera.main == null) return;

        Ray ray = new Ray(Camera.main.transform.position, Camera.main.transform.forward);
        if (!Physics.Raycast(ray, out RaycastHit hit, maxInteractionDistance)) return;

        BaseCat cat = hit.collider.GetComponent<BaseCat>();
        if (cat == null || cat.IsHeldByCustomer) return;

        RareCatPanel.Open(cat);
    }

    // Petting is free and changes no numbers: it's there so cats feel like characters, not stock
    private void TryPetCat()
    {
        if (Camera.main == null || Time.time < nextPetTime) return;

        Ray ray = new Ray(Camera.main.transform.position, Camera.main.transform.forward);
        if (!Physics.Raycast(ray, out RaycastHit hit, maxInteractionDistance)) return;

        BaseCat cat = hit.collider.GetComponent<BaseCat>();
        if (cat == null || cat.IsHeldByCustomer) return;
        if (!cat.TryGetComponent(out CatReaction reaction)) return;

        nextPetTime = Time.time + petCooldown;

        string said = reaction.PlayPet();          // the cat reacts in its own way and tells us what it "said"
        cat.PlayInteractAnimation();               // its own voice clip
        AudioManager.Play(Sfx.PurrClean, cat.VoicePitch, cat.VoiceVolume);
        // Only a refusal gets words: "Hiss!" is news (it didn't work). A happy pet is shown by the cat itself.
        if (said == "Hiss!") FloatingNumbers.Show(cat.CenterPosition, FloatingNumbers.Spend(said));
    }

    // Runs ONCE when a hold completes. Buys one level of care.
    private void TryCareForCat(bool isFeeding)
    {
        BaseCat clickedCat = LookedAtCat();
        if (clickedCat == null) return;
        if (!CanCare(clickedCat, isFeeding)) return;   // checked again: money may have changed during the hold

        int careCost = CareRules.NextCost(clickedCat, isFeeding);
        CoreEconomySystem.Instance.ModifyGP(-careCost, systemName);

        CareTier tierBefore = CareRules.TierOf(clickedCat.TotalCare);   // remember the tier BEFORE the upgrade

        int knownBefore = clickedCat.KnownTraits;

        if (isFeeding) clickedCat.UpgradeFeeding();
        else clickedCat.UpgradeCleanliness();

        ShowCarePopup(clickedCat, careCost, tierBefore);

        // Did this care uncover something new?
        if (clickedCat.KnownTraits > knownBefore)
        {
            TraitData found = clickedCat.Traits[clickedCat.KnownTraits - 1];   // lists count from 0
            MessageUI.Notify($"{clickedCat.DisplayName}: new trait, {found.traitName}! {found.revealLine}", ToastKind.Heart);
        }

        clickedCat.PlayInteractAnimation();
        if (clickedCat.TryGetComponent(out CatReaction reaction)) reaction.Play(isFeeding);
        AudioManager.Play(isFeeding ? Sfx.MeowFeed : Sfx.PurrClean, clickedCat.VoicePitch, clickedCat.VoiceVolume);
        TutorialNote.Complete(isFeeding ? TutorialStep.Feed : TutorialStep.Clean);
    }

    // The pop-up next to the cat: "-8 GP  +15 worth", plus the new tier if the cat just reached one
    private void ShowCarePopup(BaseCat cat, int cost, CareTier tierBefore)
    {
        // Built in two parts: Unity's C# version can't put quotes inside a {...} of another $"..." string
        string spent = FloatingNumbers.Spend("-" + cost + " GP");
        string gained = FloatingNumbers.Gain("+" + CareRules.ValuePerPoint + " worth");
        string text = spent + "  " + gained;

        CareTier tierNow = CareRules.TierOf(cat.TotalCare);
        // Celebrate only the tiers worth aiming for (Well-cared and Purrfect)
        if (tierNow != tierBefore && tierNow >= CareTier.WellCared)
            text += "\n<b>" + CareRules.ColoredName(tierNow) + "!</b>";

        FloatingNumbers.Show(cat.CenterPosition, text);
    }
}