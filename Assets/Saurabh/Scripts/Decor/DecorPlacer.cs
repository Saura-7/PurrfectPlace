using UnityEngine;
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
    private bool onFloor;             // is there a good floor spot to put the item on?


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

        onFloor = false;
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
        if (!onFloor)
        {
            MessageUI.Notify("Look at the floor to place it.");
            return false;
        }

        foreach (Collider c in itemColliders) if (c != null) c.enabled = true;
        Juice.PopIn(item.transform, 0.25f);
        item = null;   // let go: the item now belongs to the shop
        itemColliders = null;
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

        if (hitSomething && hit.normal.y >= 0.7f)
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

        onFloor = true;   // there's always a spot now; day 3 decides if it's a GOOD spot (green/red)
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