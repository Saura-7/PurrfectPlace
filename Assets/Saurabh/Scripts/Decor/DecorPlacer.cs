using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

// Moves an opened item around the floor under the crosshair: grid snap, 45° rotation, then place.
// PlayerCarry owns the keys and the box; this script only handles where the item goes.
public class DecorPlacer : MonoBehaviour
{
    [SerializeField] private float reach = 6f;          // how far away you can place
    [SerializeField] private float gridSize = 0.25f;    // metres between grid points
    [SerializeField] private float rotateStep = 45f;    // degrees per scroll notch
    [SerializeField] private float wallGap = 0.3f;   // metres to keep in front of a wall you're looking at
    private float floorY;                            // the height of the floor the item stands on

    private InputSystem_Actions inputActions;
    private InputAction rotateAction;

    private GameObject item;          // the item being placed (null = not placing)
    private Collider[] itemColliders; // switched off while it follows the crosshair
    private float yaw;                // the item's turn around the up axis, in degrees
    
    [Header("Placement check")]
    [SerializeField] private Color goodColor = new Color(0.4f, 1f, 0.5f);   // green: can place
    [SerializeField] private Color badColor = new Color(1f, 0.35f, 0.35f);  // red: blocked

    private bool valid;                    // is the current spot free?
    private InputAction moveAction;
    private InputAction useAction;
    private InputAction packAction;
    private bool moveMode;          // V toggles it
    private int placedFrame = -1;   // the frame number when something was last placed    
    private DecorSlot source;       // catalogue entry of the item in hand
    private Placeable moving;       // set when we are moving an already placed item (null = placing a new one)
    private Renderer[] itemRenderers;
    private MaterialPropertyBlock tint;    // colours one renderer without touching the shared material
    private Vector3 localCenter, localSize; // footprint box, measured once with the item unturned
    private readonly Collider[] overlaps = new Collider[16]; // reused every frame, so no garbage is created


    public bool IsPlacing => item != null;
    
    public static DecorPlacer Instance { get; private set; }
    public bool MoveModeOn => moveMode;
    public bool IsMoving => moving != null;

    private void Awake()
    {
        if (Instance == null) Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }    

    private void OnEnable()
    {
        inputActions = new InputSystem_Actions();
        rotateAction = inputActions.Player.RotateItem;
        moveAction = inputActions.Player.MoveMode;
        useAction = inputActions.Player.UseItem;
        packAction = inputActions.Player.PackItem;
        inputActions.Enable();
    }

    private void OnDisable()
    {
        if (inputActions == null) return;
        inputActions.Disable();
        inputActions.Dispose();
        inputActions = null;
    }

    // Take the item out of the box
    public void Begin(GameObject prefab, DecorSlot slot)
    {
        source = slot;
        moving = null;
        item = Instantiate(prefab);
        itemColliders = item.GetComponentsInChildren<Collider>();
        foreach (Collider c in itemColliders) c.enabled = false;   // so rays pass through it

        // Start facing the way the player looks, snapped to the nearest step
        yaw = Mathf.Round(Camera.main.transform.eulerAngles.y / rotateStep) * rotateStep;

        valid = false;
        itemRenderers = item.GetComponentsInChildren<Renderer>();
        tint = new MaterialPropertyBlock();
        MeasureFootprint();
        
        // Start with the floor height under the player (a ray straight down from the camera)
        Transform cam = Camera.main.transform;
        floorY = Physics.Raycast(cam.position, Vector3.down, out RaycastHit ground, 5f) ? ground.point.y : transform.position.y;
        item.SetActive(false);   // hidden until the crosshair finds a floor
    }

    // Pick up an item that is already placed in the shop
    private void BeginMove(Placeable p)
    {
        moving = p;
        source = p.Source;
        item = p.gameObject;
        p.Lift();   // remembers the spot, removes its obstacle, announces it

        itemColliders = item.GetComponentsInChildren<Collider>();
        foreach (Collider c in itemColliders) c.enabled = false;   // so our rays pass through it

        floorY = LowestPoint(item);   // the item is standing on the floor right now
        yaw = Mathf.Round(item.transform.eulerAngles.y / rotateStep) * rotateStep;
        itemRenderers = item.GetComponentsInChildren<Renderer>();
        tint = new MaterialPropertyBlock();
        MeasureFootprint();
        valid = false;
        MessageUI.Notify("Click to place   X to pack into a box   C to cancel");        
    }

    // Move mode: click the item you're looking at
    private void TryGrab()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Ray ray = new Ray(cam.transform.position, cam.transform.forward);
        if (!Physics.Raycast(ray, out RaycastHit hit, reach)) return;

        // GetComponentInParent also finds it when the ray hits a child of the item
        Placeable p = hit.collider.GetComponentInParent<Placeable>();
        if (p != null) BeginMove(p);
    }    
    
    // What the keys do right now (InteractionPromptUI shows this)
    public string MovePrompt()
    {
        string use = InputPrompts.Get(PromptAction.Use);
        string carry = InputPrompts.Get(PromptAction.Carry);

        if (moving != null)
            return $"Place [{use}]     Rotate [Scroll]     Free [hold Ctrl]     Pack [X]     Cancel [{carry}]";

        Camera cam = Camera.main;
        if (cam != null && Physics.Raycast(new Ray(cam.transform.position, cam.transform.forward), out RaycastHit hit, reach)
                        && hit.collider.GetComponentInParent<Placeable>() != null)
            return $"Pick up [{use}]     Leave move mode [V]";

        return "Move mode: look at an item     Leave [V]";
    }    
    
    // Put the item back: a new item returns to its box, a moved item returns to where it was
    public void Cancel()
    {
        if (item == null) return;

        if (moving != null)
        {
            item.transform.SetPositionAndRotation(moving.OriginalPosition, moving.OriginalRotation);
            Finish(moving);
            return;
        }

        Destroy(item);
        item = null;
        itemColliders = null;
        itemRenderers = null;
    }
    
    // Returns true if the item was placed
    public bool TryPlace()
    {
        if (!valid)
        {
            // Two reasons a spot can be bad: it's outside the shop, or something is there
            bool insideShop = shopArea.Contains(item.transform.position);
            MessageUI.Notify(insideShop ? "Something is in the way." : "Can't place outside the store.");
            return false;
        }

        Placeable p = moving;
        if (p == null)
        {
            // The prefab may already carry one; if not, a new item becomes movable from now on
            if (!item.TryGetComponent(out p)) p = item.AddComponent<Placeable>();
            p.Source = source;

            // A bought cage starts working as a cage once it is placed
            if (source != null && source.IsCage)
            {
                if (p.CatHolder != null) CageManager.Instance.AddCage(p.CatHolder);
                else Debug.LogWarning("Cage prefab has no child named CatHolder.");
            }
        }
        Finish(p);
        return true;
    }
    
    // Turn the item in hand back into a box at the drop-off
    private void TryPack()
    {
        if (moving.Source == null)
        {
            MessageUI.Notify("This item can't be packed.");
            return;
        }

        // A cage with a cat in it, or one a customer is walking to, can't be packed
        Transform holder = moving.CatHolder;
        if (holder != null && CageManager.Instance.IsInUse(holder))
        {
            MessageUI.Notify("Move the cat out of this cage first.", ToastKind.Bad);
            return;
        }        
        
        // Same rule as buying: check for room first so nothing is lost
        if (DropOffZone.Instance == null || !DropOffZone.Instance.HasRoom(1))
        {
            MessageUI.Notify("The drop-off is full. Move a box first.", ToastKind.Bad);
            return;
        }

        Placeable p = moving;
        DropOffZone.Instance.Deliver(p.Source, 1);   // a new box appears at a free drop-off spot
        if (holder != null) CageManager.Instance.RemoveCage(holder);        

        // Forget the item BEFORE destroying it, so no code touches a destroyed object
        item = null;
        moving = null;
        itemColliders = null;
        itemRenderers = null;
        source = null;

        p.Pack();   // announces Removed, then destroys the item
        MessageUI.Notify("Packed. The box is at the drop-off.");
    }    

    // Shared ending for placing and cancelling: back to real colours, solid again, blocks customers again
    private void Finish(Placeable p)
    {
        placedFrame = Time.frameCount;   // remember: something was placed this very frame        
        foreach (Renderer r in itemRenderers) r.SetPropertyBlock(null);
        foreach (Collider c in itemColliders) if (c != null) c.enabled = true;
        AddObstacle();
        Juice.PopIn(item.transform, 0.25f);
        p.Drop();   // announce that it has been placed

        item = null;
        itemColliders = null;
        itemRenderers = null;
        moving = null;
        source = null;
    }

    private void Update()
    {
        if (DevConsole.IsOpen) return;   // typing a command: V, X and clicks are not for move mode

        if (item == null)
        {
            // V turns move mode on or off, but not while your hands hold a box
            bool carrying = PlayerCarry.Instance != null && PlayerCarry.Instance.IsCarrying;
            if (moveAction.WasPressedThisFrame() && !carrying)
            {
                moveMode = !moveMode;
                MessageUI.Notify(moveMode ? "Move mode on. Click an item to pick it up. [V] to leave." : "Move mode off.");
            }
            
            // Not in the frame where an item was just placed: that click already did its job
            if (moveMode && !carrying && useAction.WasPressedThisFrame() && Time.frameCount != placedFrame) TryGrab();
            return;
        }

        // Moving an existing item: click puts it down here, X packs it into a box
        if (moving != null)
        {
            if (useAction.WasPressedThisFrame())
            {
                TryPlace();
                return;
            }
            if (packAction.WasPressedThisFrame())
            {
                TryPack();
                return;
            }
        }
        
        if (moving != null && useAction.WasPressedThisFrame())
        {
            TryPlace();
            return;
        }

        // Scroll gives a different number per notch on different mice, so only its sign is used: +1 or -1
        float scroll = rotateAction.ReadValue<float>();
        if (scroll != 0f) yaw += rotateStep * Mathf.Sign(scroll);

        Camera cam = Camera.main;
        if (cam == null) return;

        Ray ray = new Ray(cam.transform.position, cam.transform.forward);
        bool hitSomething = Physics.Raycast(ray, out RaycastHit hit, reach);
        // flatForward = where you face, ignoring how far up or down you look
        Vector3 flatForward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
        Vector3 target;

        // Only surfaces tagged ShopFloor count as floor. Cage tops and the desk are treated like walls
        bool lookingAtFloor = hitSomething && hit.normal.y >= 0.7f && hit.collider.CompareTag("ShopFloor");
        
        if (lookingAtFloor)
        {
            // 1. Crosshair on the floor: right there
            target = hit.point;
            floorY = hit.point.y;
        }
        else if (hitSomething)
        {
            // 2. Crosshair on a wall or the side of something: stand at its foot, a little in front of it
            target = hit.point - flatForward * wallGap;
        }
        else
        {
            // 3. Nothing within reach: where your look line meets an endless floor...
            Plane floor = new Plane(Vector3.up, new Vector3(0f, floorY, 0f));
            target = floor.Raycast(ray, out float distance)
                ? ray.GetPoint(distance)
                : cam.transform.position + flatForward * reach;   // looking up: the line never meets the floor
        }

        // ...and never further than your reach (measured along the floor)
        Vector3 flat = target - cam.transform.position;
        flat.y = 0f;
        if (flat.magnitude > reach) flat = flat.normalized * reach;
        target = new Vector3(cam.transform.position.x + flat.x, floorY, cam.transform.position.z + flat.z);

        item.SetActive(true);

        Vector3 spot = target;
        bool free = Keyboard.current != null && Keyboard.current.leftCtrlKey.isPressed;
        if (!free)
        {
            spot.x = Snap(spot.x);
            spot.z = Snap(spot.z);
        }

        item.transform.SetPositionAndRotation(spot, Quaternion.Euler(0f, yaw, 0f));

        // Artist models don't always have their pivot at the bottom: lift or lower so the lowest point touches the floor
        float bottom = LowestPoint(item);
        item.transform.position += Vector3.up * (floorY - bottom);
        valid = SpotIsFree();
        Tint(valid ? goodColor : badColor);
    }
    
    // Measure the item's size and centre while it sits unturned at the world origin
    private void MeasureFootprint()
    {
        Vector3 oldPos = item.transform.position;
        Quaternion oldRot = item.transform.rotation;

        item.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        Bounds b = new Bounds();
        bool first = true;
        foreach (Renderer r in itemRenderers)
        {
            if (first) { b = r.bounds; first = false; }
            else b.Encapsulate(r.bounds);
        }
        localCenter = b.center;
        localSize = b.size;

        item.transform.SetPositionAndRotation(oldPos, oldRot);   // put it back
    }

    // Is the invisible footprint box free of anything except the floor?
    // The main room, as an invisible box. Items can only be placed inside it.
    [SerializeField] private Bounds shopArea = new Bounds(new Vector3(4.4f, 4f, 0.25f), new Vector3(23.2f, 10f, 19.5f));

    private bool SpotIsFree()
    {
        // Outside the main room? Then it's not a valid spot, and the item turns red
        if (!shopArea.Contains(item.transform.position)) return false;
        Quaternion rot = item.transform.rotation;
        // rot * localCenter turns the centre offset the same way the item is turned
        Vector3 center = item.transform.position + rot * localCenter + Vector3.up * 0.05f;
        // Slightly smaller than the item, and the lowest 10 cm ignored, so the floor itself never counts
        Vector3 half = Vector3.Max(localSize * 0.5f - new Vector3(0.02f, 0.05f, 0.02f), Vector3.one * 0.01f);

        int count = Physics.OverlapBoxNonAlloc(center, half, overlaps, rot, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (!overlaps[i].CompareTag("ShopFloor")) return false;   // something solid is in the way
        return true;
    }

    private void Tint(Color color)
    {
        tint.SetColor("_BaseColor", color);   // HDRP / URP Lit materials
        tint.SetColor("_Color", color);       // built-in Standard materials
        foreach (Renderer r in itemRenderers) r.SetPropertyBlock(tint);
    }

    // Customers walk around placed items: cut a hole in the walkable area
    private void AddObstacle()
    {
        // Reuse an obstacle the item already has (its prefab, or an earlier placement); otherwise add one
        if (!item.TryGetComponent(out NavMeshObstacle obstacle)) obstacle = item.AddComponent<NavMeshObstacle>();
        if (obstacle == null)
        {
            Debug.LogWarning($"Could not add a NavMeshObstacle to '{item.name}'. Does it have a NavMeshAgent?");
            return;
        }
        obstacle.enabled = true;
        obstacle.shape = NavMeshObstacleShape.Box;
        Vector3 s = item.transform.lossyScale;   // the obstacle's size is in local units, so undo the item's scale
        Vector3 unscale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
        obstacle.center = Vector3.Scale(localCenter, unscale);
        obstacle.size = Vector3.Scale(localSize, unscale);
        obstacle.carving = true;
    }    
    
    private float Snap(float value) => Mathf.Round(value / gridSize) * gridSize;

    // The lowest point of everything the item draws, in world space
    private static float LowestPoint(GameObject obj)
    {
        float lowest = float.MaxValue;
        foreach (Renderer r in obj.GetComponentsInChildren<Renderer>())
            lowest = Mathf.Min(lowest, r.bounds.min.y);
        return lowest == float.MaxValue ? obj.transform.position.y : lowest;
    }
}