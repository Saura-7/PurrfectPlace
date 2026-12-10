using UnityEngine;
using UnityEngine.InputSystem;

// Lets the player pick up ONE cat from a cage, carry it in front of the camera,
// and put it down in a cage (the one it came from, or an empty one).
public class PlayerCarry : MonoBehaviour
{
    // "static Instance": one shared reference, so the prompt UI can ask "are we carrying?"
    public static PlayerCarry Instance { get; private set; }

    [Header("Hands")]
    [SerializeField] private Transform carryPoint;          // an empty object in front of the camera
    [SerializeField] private float reach = 4f;              // how far you can reach
    [SerializeField] private float cageSnapRadius = 1.2f;   // how close a cage must be to the spot you look at

    private InputSystem_Actions inputActions;
    private InputAction carryAction;

    private BaseCat carriedCat;          // null = empty hands
    private Transform homeCage;          // the cage the cat came from (stays reserved)
    private Collider[] carriedColliders; // remembered so we can switch them back on

    // "=>" makes a read-only property: other scripts can read it but not change it
    public bool IsCarrying => carriedCat != null;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(this);   // "this" = only this component, not the whole player object
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // Same pattern as CareSubsystem: make the input, switch it on, and throw it away when disabled
    private void OnEnable()
    {
        inputActions = new InputSystem_Actions();
        carryAction = inputActions.Player.CarryCat;
        inputActions.Enable();
    }

    private void OnDisable()
    {
        if (inputActions == null) return;
        inputActions.Disable();
        inputActions.Dispose();
        inputActions = null;
    }

    private void Update()
    {
        if (!carryAction.WasPressedThisFrame()) return;   // only the first frame of the press

        if (carriedCat == null) TryPickUp();
        else TryPutDown();
    }

    // A ray from the camera through the crosshair. "~0" means "every layer".
    private bool Look(out RaycastHit hit)
    {
        hit = default;
        if (Camera.main == null) return false;
        Ray ray = new Ray(Camera.main.transform.position, Camera.main.transform.forward);
        // Same plain ray as CareSubsystem, so "what you can feed" and "what you can pick up" always agree
        return Physics.Raycast(ray, out hit, reach);
    }

    private void TryPickUp()
    {
        if (!Look(out RaycastHit hit)) return;

        BaseCat cat = hit.collider.GetComponent<BaseCat>();
        if (cat == null) return;   // not looking at a cat: stay quiet

        if (cat.IsHeldByCustomer)
        {
            MessageUI.Notify("This cat is with a customer.");
            return;
        }

        // CageManager decides: is this cat in a cage, and is nobody else coming for it?
        if (!CageManager.Instance.TryPickUp(cat, out Transform cage, out string refusal))
        {
            MessageUI.Notify(refusal);
            return;
        }

        // A napping cat is squashed into a loaf. Wake it first so we remember its real size.
        if (cat.TryGetComponent(out CatNap nap)) nap.WakeUp();

        carriedCat = cat;
        homeCage = cage;
        cat.IsCarried = true;

        // Switch every collider off, so our rays (and the care ray) pass through the cat in our hands
        carriedColliders = cat.GetComponentsInChildren<Collider>();
        foreach (Collider c in carriedColliders) c.enabled = false;

        // false = don't "stand on a surface": the cat floats in front of the camera
        cat.MoveTo(carryPoint, false);
    }

    private void TryPutDown()
    {
        if (!Look(out RaycastHit hit))
        {
            MessageUI.Notify("Look at a cage to put the cat down.");
            return;
        }

        Transform cage = CageManager.Instance.CageNear(hit.point, cageSnapRadius);
        if (cage == null)
        {
            MessageUI.Notify("Look at a cage to put the cat down.");
            return;
        }

        if (!CageManager.Instance.TryPlace(carriedCat, homeCage, cage))
        {
            MessageUI.Notify("That cage already has a cat.");
            return;
        }

        // Done: switch the cat's colliders back on and empty the hands
        foreach (Collider c in carriedColliders) if (c != null) c.enabled = true;
        carriedCat.IsCarried = false;
        carriedCat = null;
        homeCage = null;
        carriedColliders = null;
    }

    // The line shown on screen while carrying (InteractionPromptUI calls this)
    public string CarryPrompt()
    {
        string key = InputPrompts.Get(PromptAction.Carry);

        if (Look(out RaycastHit hit))
        {
            Transform cage = CageManager.Instance.CageNear(hit.point, cageSnapRadius);
            if (cage != null)
            {
                return CageManager.Instance.CanPlaceIn(homeCage, cage)
                    ? $"Put in cage [{key}]"
                    : "This cage already has a cat";
            }
        }
        return $"Carrying {carriedCat.DisplayName}. Look at a cage [{key}]";
    }
}