using System.Collections;
using UnityEngine;

/// <summary>
/// Makes the grumpy cat lift a front paw and push something off the shelf.
///
/// How it works: the cat's body now has a tiny skeleton. A "bone" is an invisible object
/// inside the model; when a bone turns, the skin around it follows. This script turns
/// one of the two paw bones: pull back, wait a moment, push, and put the paw down again.
///
/// Put it on the cat's top object (the one that has BaseCat).
/// To try it: press Play, then right-click this component's title > Test Right Paw.
///
/// Who moves what: this script only turns FrontPaw_L and FrontPaw_R. CatFace, CatIdle and
/// CatReaction never touch those, so they can't fight.
/// </summary>
public class PawSwipe : MonoBehaviour
{
    [Header("Paw bones (left empty = found by name)")]
    [SerializeField] private Transform leftPaw;
    [SerializeField] private Transform rightPaw;

    [Header("How far the paw moves (degrees)")]
    [SerializeField] private float liftForward = 38f;   // how high the paw comes up in front of her
    [SerializeField] private float pushOut = 44f;       // how far it pushes out to the side
    [SerializeField] private float pullBack = 12f;      // the small "getting ready" move the other way

    [Header("How long each step takes (seconds)")]
    [SerializeField] private float readyTime = 0.6f;    // slow, so the player sees it coming
    [SerializeField] private float stareTime = 0.4f;    // paw in the air, not moving: "I'm going to do it..."
    [SerializeField] private float pushTime = 0.12f;    // fast
    [SerializeField] private float holdTime = 0.4f;     // paw stays out: "yes, I did that"
    [SerializeField] private float returnTime = 0.3f;

    [Header("The bluff (she changes her mind)")]
    [SerializeField] private float bluffStare = 1.1f;   // longer than a real one... she's enjoying this
    [SerializeField] private float bluffReturn = 0.7f;  // slowly, slowly putting it back

    // The paws' normal rotation, remembered so they always come back to it
    private Quaternion leftRest, rightRest;
    private Coroutine running;   // the swipe currently playing, or null

    /// <summary>True while a swipe is playing.</summary>
    public bool IsSwiping => running != null;

    /// <summary>Called at the exact moment the paw hits. The toy will listen to this to know when to fall.</summary>
    public event System.Action OnPush;

    private void Awake()
    {
        if (leftPaw == null)  leftPaw  = FindDeep(transform, "FrontPaw_L");
        if (rightPaw == null) rightPaw = FindDeep(transform, "FrontPaw_R");

        if (leftPaw == null || rightPaw == null)
        {
            Debug.LogWarning($"{name}: PawSwipe can't find the paw bones. Is Cat_Body_Paws inside this cat?", this);
            return;
        }

        leftRest = leftPaw.localRotation;
        rightRest = rightPaw.localRotation;
    }

    private void OnDisable()
    {
        // Switching the cat off also kills the coroutine, so put the paws back ourselves
        running = null;
        if (leftPaw != null && rightPaw != null)
        {
            leftPaw.localRotation = leftRest;
            rightPaw.localRotation = rightRest;
        }
    }

    /// <summary>Push with one paw. Left and right are the CAT's own left and right.</summary>
    public void Swipe(bool useRightPaw)
    {
        if (running != null || leftPaw == null || rightPaw == null) return;   // busy, or not set up
        running = StartCoroutine(SwipeRoutine(useRightPaw));
    }

    /// <summary>Lift the paw, stare at the player, and put it down again. Nothing gets pushed, so OnPush never fires.</summary>
    public void Bluff(bool useRightPaw)
    {
        if (running != null || leftPaw == null || rightPaw == null) return;
        running = StartCoroutine(BluffRoutine(useRightPaw));
    }

    private IEnumerator BluffRoutine(bool useRightPaw)
    {
        Transform paw = useRightPaw ? rightPaw : leftPaw;
        Quaternion rest = useRightPaw ? rightRest : leftRest;
        float side = useRightPaw ? 1f : -1f;

        // The start is exactly the same as a real swipe. That's why it fools you.
        yield return Turn(paw, rest, 0f, 0f, liftForward, -pullBack * side, readyTime);
        yield return new WaitForSeconds(bluffStare);
        yield return Turn(paw, rest, liftForward, -pullBack * side, 0f, 0f, bluffReturn);

        paw.localRotation = rest;
        running = null;
    }

    private IEnumerator SwipeRoutine(bool useRightPaw)
    {
        Transform paw = useRightPaw ? rightPaw : leftPaw;
        Quaternion rest = useRightPaw ? rightRest : leftRest;
        float side = useRightPaw ? 1f : -1f;   // the left paw is a mirror image, so its angle is flipped

        // Each line: turn from these angles to those angles, in this many seconds
        yield return Turn(paw, rest, 0f, 0f, liftForward, -pullBack * side, readyTime);
        yield return new WaitForSeconds(stareTime);   // the pause that makes it funny, and fair

        yield return Turn(paw, rest, liftForward, -pullBack * side, liftForward, pushOut * side, pushTime);
        OnPush?.Invoke();   // "?." means: only call it if somebody is listening

        yield return new WaitForSeconds(holdTime);
        yield return Turn(paw, rest, liftForward, pushOut * side, 0f, 0f, returnTime);

        paw.localRotation = rest;   // finish on the exact starting rotation
        running = null;
    }

    // Moves the paw smoothly from one pose to another.
    private IEnumerator Turn(Transform paw, Quaternion rest, float liftFrom, float outFrom, float liftTo, float outTo, float seconds)
    {
        float t = 0f;
        while (t < seconds)
        {
            t += Time.deltaTime;
            float step = Mathf.SmoothStep(0f, 1f, t / seconds);   // 0 to 1, starting and ending gently
            Pose(paw, rest, Mathf.Lerp(liftFrom, liftTo, step), Mathf.Lerp(outFrom, outTo, step));
            yield return null;   // wait for the next frame
        }
    }

    // Puts the paw at "lift" degrees forward and "sideways" degrees out.
    private void Pose(Transform paw, Quaternion rest, float lift, float sideways)
    {
        // We turn around the CAT's own directions, not the bone's, because a bone's axes
        // point in odd directions after the trip from Blender to Unity.
        // Minus lift: in Unity a positive turn around "right" would send the paw backwards.
        Quaternion turn = Quaternion.AngleAxis(sideways, transform.forward)
                        * Quaternion.AngleAxis(-lift, transform.right);

        // Where the paw would be if it were resting, and then our turn on top of that
        Quaternion restInWorld = paw.parent.rotation * rest;
        paw.rotation = turn * restInWorld;
    }

    // ---------- FOR TESTING ----------

    [ContextMenu("Test Right Paw")]
    private void TestRight() { if (Application.isPlaying) Swipe(true); }

    [ContextMenu("Test Left Paw")]
    private void TestLeft() { if (Application.isPlaying) Swipe(false); }

    // transform.Find only looks one level down; this looks through every child, grandchild, ...
    private static Transform FindDeep(Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (child.name == name) return child;
            Transform found = FindDeep(child, name);
            if (found != null) return found;
        }
        return null;
    }
}