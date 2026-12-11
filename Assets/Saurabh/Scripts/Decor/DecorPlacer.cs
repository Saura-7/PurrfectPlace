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
    private Renderer[] itemRenderers;
    private MaterialPropertyBlock tint;    // colours one renderer without touching the shared material
    private Vector3 localCenter, localSize; // footprint box, measured once with the item unturned
    private readonly Collider[] overlaps = new Collider[16]; // reused every frame, so no garbage is created


    public bool IsPlacing => item != null;

    private void OnEnable()
    {
        inputActions = new InputSystem_Actions();
        rotateAction = inputActions.Player.RotateItem;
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
    public void Begin(GameObject prefab)
    {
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

    // Put the item back in the box
    public void Cancel()
    {
        if (item != null) Destroy(item);
        item = null;
        itemColliders = null;
    }
   
    // Returns true if the item was placed
    public bool TryPlace()
    {
        if (!valid)
        {
            MessageUI.Notify("Something is in the way.");
            return false;
        }

        foreach (Renderer r in itemRenderers) r.SetPropertyBlock(null);   // back to the real colours
        foreach (Collider c in itemColliders) if (c != null) c.enabled = true;
        AddObstacle();
        Juice.PopIn(item.transform, 0.25f);
        item = null;   // let go: the item now belongs to the shop
        itemColliders = null;
        itemRenderers = null;
        return true;
    }

    private void Update()
    {
        if (item == null) return;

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
        item.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        Bounds b = new Bounds();
        bool first = true;
        foreach (Renderer r in itemRenderers)
        {
            if (first) { b = r.bounds; first = false; }
            else b.Encapsulate(r.bounds);   // grow the box to include this renderer too
        }
        localCenter = b.center;
        localSize = b.size;
    }

    // Is the invisible footprint box free of anything except the floor?
    private bool SpotIsFree()
    {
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
        NavMeshObstacle obstacle = item.AddComponent<NavMeshObstacle>();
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