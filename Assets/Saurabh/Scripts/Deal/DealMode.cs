using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

public class DealMode : MonoBehaviour
{
    [SerializeField] private CinemachineCamera dealCamera;           // the desk camera, starts switched off
    [SerializeField] private CinemachinePanTilt dealPanTilt;         // lets us reset where it looks
    [SerializeField] private CinemachineInputAxisController playerLook; // the normal camera's mouse look

    [SerializeField] private float enterRadius = 1.2f;   // how close to the desk spot you must stand (metres)

    public static DealMode Instance { get; private set; }
    public static bool IsOpen { get; private set; }

    private static int closedOnFrame = -10;
    // True while open, and for one frame after, so the Esc that closes it doesn't also pause the game
    public static bool BlocksPause => IsOpen || Time.frameCount <= closedOnFrame + 1;

    private readonly List<Behaviour> blocked = new List<Behaviour>();
    private int openedOnFrame;
    private bool moveArmed;      // true once the walk keys have been released at least once
    private float emptyTimer;    // how long nobody has been waiting
    private float baseFov;            // the camera's normal field of view, remembered at start
    private Coroutine punchRoutine;   // the running push-in, so we can stop it

    private void Awake()
    {
        Instance = this;
        if (dealCamera != null) baseFov = dealCamera.Lens.FieldOfView;
        if (dealCamera != null) dealCamera.gameObject.SetActive(false);
    }

    // True when the player is standing at the desk spot (where the deal camera sits)
    public bool PlayerInPlace()
    {
        Camera cam = Camera.main;
        if (cam == null || dealCamera == null) return true;   // can't measure: don't block the player

        Vector3 player = cam.transform.position;
        Vector3 spot = dealCamera.transform.position;
        player.y = 0f;   // ignore height: only the floor position matters
        spot.y = 0f;
        return Vector3.Distance(player, spot) <= enterRadius;
    }

    // Draws the zone as a yellow circle in the Scene view while the DealMode object is selected
    private void OnDrawGizmosSelected()
    {
        if (dealCamera == null) return;
        Gizmos.color = Color.yellow;
        Vector3 p = dealCamera.transform.position;
        Gizmos.DrawWireSphere(new Vector3(p.x, 0.05f, p.z), enterRadius);
    }

    public void Enter()
    {
        if (IsOpen) return;
        Debug.Log("DealMode: ENTER");
        IsOpen = true;
        openedOnFrame = Time.frameCount;
        moveArmed = false;   // holding W as you arrive must not throw you out
        emptyTimer = 0f;

        // Face the desk every time, whatever the last deal did
        if (dealPanTilt != null)
        {
            dealPanTilt.PanAxis.Value = 0f;
            dealPanTilt.TiltAxis.Value = 0f;
        }
        if (dealCamera != null) dealCamera.gameObject.SetActive(true);

        blocked.Clear();
        TryBlock(FindFirstObjectByType<PlayerMovement>());
        TryBlock(FindFirstObjectByType<CareSubsystem>());
        TryBlock(FindFirstObjectByType<PlayerCarry>());
        TryBlock(playerLook);
    }

    public void Exit()
    {
        if (!IsOpen) return;
        Debug.Log("DealMode: EXIT");
        IsOpen = false;
        closedOnFrame = Time.frameCount;

// If a push-in is mid-way when the deal ends, stop it and restore the normal view
        if (punchRoutine != null) { StopCoroutine(punchRoutine); punchRoutine = null; }
        if (dealCamera != null) dealCamera.Lens.FieldOfView = baseFov;

        if (dealCamera != null) dealCamera.gameObject.SetActive(false);
        foreach (Behaviour b in blocked)
            if (b != null) b.enabled = true;
        blocked.Clear();
    }

    private void Update()
    {
        if (!IsOpen) return;
        if (Time.frameCount <= openedOnFrame) return;   // ignore the key press that opened the mode

        bool dealOpen = ReceptionDesk.Instance != null && ReceptionDesk.Instance.dealUIPanel.activeSelf;

        // Esc: leave, and cancel the deal if one is open
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (dealOpen) ReceptionDesk.Instance.CancelCurrentDeal();   // this also calls Exit()
            else Exit();
            return;
        }

        // Walking: leave (an open deal stays open, you just stepped back)
        bool moving = MoveHeld();
        if (!moving) moveArmed = true;
        else if (moveArmed) { Exit(); return; }

        // Nobody waiting for a couple of seconds: leave by yourself
        bool queueEmpty = CustomerQueueManager.Instance == null || CustomerQueueManager.Instance.Front == null;
        if (!dealOpen && queueEmpty)
        {
            emptyTimer += Time.deltaTime;
            if (emptyTimer > 2f) Exit();
        }
        else emptyTimer = 0f;
    }

    // True while any walk input is held (keyboard or gamepad stick)
    private bool MoveHeld()
    {
        Keyboard k = Keyboard.current;
        if (k != null && (k.wKey.isPressed || k.aKey.isPressed || k.sKey.isPressed || k.dKey.isPressed
                          || k.upArrowKey.isPressed || k.downArrowKey.isPressed
                          || k.leftArrowKey.isPressed || k.rightArrowKey.isPressed))
            return true;

        Gamepad g = Gamepad.current;
        return g != null && g.leftStick.ReadValue().magnitude > 0.5f;
    }

    // A quick push-in: the view narrows a little and settles back. amount 0.07 = 7% narrower.
    public void Punch(float amount = 0.07f)
    {
        if (!IsOpen || dealCamera == null || Juice.ReducedMotion) return;
        if (punchRoutine != null) StopCoroutine(punchRoutine);   // a new punch replaces an old one
        punchRoutine = StartCoroutine(PunchRoutine(amount));
    }

    private IEnumerator PunchRoutine(float amount)
    {
        float narrow = baseFov * (1f - amount);
        yield return ChangeFov(baseFov, narrow, 0.05f);   // fast push in, so it feels like an impact
        yield return ChangeFov(narrow, baseFov, 0.25f);   // slow settle back
        punchRoutine = null;
    }

    private IEnumerator ChangeFov(float from, float to, float duration)
    {
        for (float t = 0f; t < 1f; t += Time.deltaTime / duration)
        {
            dealCamera.Lens.FieldOfView = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        dealCamera.Lens.FieldOfView = to;
    }

    private void TryBlock(Behaviour b)
    {
        if (b == null || !b.enabled) return;
        b.enabled = false;   // switching a script's "enabled" off stops its Update()
        blocked.Add(b);      // remember it, so Exit() only re-enables what we switched off
    }
}