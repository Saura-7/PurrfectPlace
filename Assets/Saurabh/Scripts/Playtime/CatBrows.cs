using System.Collections;
using UnityEngine;

/// <summary>The faces she can pull.</summary>
public enum BrowMood
{
    Grumpy,      // both brows down: "go away"
    Suspicious,  // one brow up: "what do you want?"
    Softer,      // almost flat: "...fine"
    Happy,       // both up and relaxed
    Annoyed,     // extra angry: you missed
    Neutral      // exactly as the artist made them: for cats that aren't grumpy
}

/// <summary>
/// Gives the cat expressions by moving her two eyebrows.
///
/// Every mood is just four numbers: how far each brow tilts, and how high it sits.
/// This script slides the brows smoothly from the old numbers to the new ones.
///
/// Put it on the cat's top object (the one with BaseCat). It finds Brow_L and Brow_R by name.
/// It only moves the brows, so it never fights with CatFace (head, eyelids, tail).
/// </summary>
public class CatBrows : MonoBehaviour
{
    [System.Serializable]   // lets Unity show these numbers in the Inspector
    public struct Pose
    {
        public float leftTilt, rightTilt;       // degrees. Plus = the inner end goes down (angry)
        public float leftHeight, rightHeight;   // plus = higher on her forehead
    }

    [Header("Brows (left empty = found by name)")]
    [SerializeField] private Transform leftBrow;
    [SerializeField] private Transform rightBrow;

    [Header("The faces")]
    [SerializeField] private Pose grumpy     = new Pose { leftTilt = 48f, rightTilt = 48f, leftHeight = -0.01f,  rightHeight = -0.01f };
    [SerializeField] private Pose suspicious = new Pose { leftTilt = 48f, rightTilt = 8f,  leftHeight = -0.008f, rightHeight = 0.03f };
    [SerializeField] private Pose softer     = new Pose { leftTilt = 20f, rightTilt = 20f, leftHeight = 0.008f,  rightHeight = 0.008f };
    [SerializeField] private Pose happy      = new Pose { leftTilt = 12f, rightTilt = 12f, leftHeight = 0.03f,   rightHeight = 0.03f };
    [SerializeField] private Pose annoyed    = new Pose { leftTilt = 60f, rightTilt = 60f, leftHeight = -0.004f, rightHeight = -0.004f };

    [Header("All faces")]
    [SerializeField] private float browSize = 1.6f;    // bigger than the artist's brows, so you can read them from far away
    [SerializeField] private float forward = 0.025f;   // moved out a little, so a tilted brow doesn't sink into her head
    [SerializeField] private float speed = 12f;        // how quickly the face changes

    private Vector3 leftHome, rightHome;   // where the artist put the brows
    private Vector3 leftSize, rightSize;
    private Pose now;                      // where the brows are this frame
    private BrowMood? mood;                // the mood somebody gave her. Empty ("null") = just her personality
    private BrowMood? flashing;            // a face she pulls for a moment, on top of her mood
    private float strength;                // 0 = the artist's own brows, 1 = our big expressive ones
    private BaseCat cat;

    // A grumpy cat looks grumpy, even in her cage. Every other cat keeps the artist's eyebrows.
    private BrowMood RestingFace => cat != null && cat.Behavior == CatBehavior.Angry ? BrowMood.Grumpy : BrowMood.Neutral;

    // "??" means: use the left one, and if that is empty, use the right one
    private BrowMood Face => flashing ?? mood ?? RestingFace;
    private Coroutine flash;

    private void Awake()
    {
        cat = GetComponent<BaseCat>();
        if (leftBrow == null)  leftBrow  = FindDeep(transform, "Brow_L");
        if (rightBrow == null) rightBrow = FindDeep(transform, "Brow_R");

        if (leftBrow == null || rightBrow == null)
        {
            Debug.LogWarning($"{name}: CatBrows can't find Brow_L and Brow_R. Is Cat_Brows inside HeadPivot?", this);
            enabled = false;   // nothing to move, so stop running
            return;
        }

        leftHome = leftBrow.localPosition;
        rightHome = rightBrow.localPosition;
        leftSize = leftBrow.localScale;
        rightSize = rightBrow.localScale;
    }

    /// <summary>Change her mood. She keeps this face until you change it again.</summary>
    public void Show(BrowMood newMood)
    {
        if (flash != null) { StopCoroutine(flash); flash = null; }
        flashing = null;
        mood = newMood;
    }

    /// <summary>Forget the mood: back to the face that fits her personality.</summary>
    public void Rest()
    {
        if (flash != null) { StopCoroutine(flash); flash = null; }
        flashing = null;
        mood = null;
    }

    /// <summary>Pull a face for a moment, then go back to her real mood.</summary>
    public void Flash(BrowMood face, float seconds)
    {
        if (!isActiveAndEnabled) return;   // a switched-off script can't run a coroutine
        if (flash != null) StopCoroutine(flash);
        flash = StartCoroutine(FlashRoutine(face, seconds));
    }

    private IEnumerator FlashRoutine(BrowMood face, float seconds)
    {
        flashing = face;
        yield return new WaitForSeconds(seconds);
        flashing = null;
        flash = null;
    }

    private void Update()
    {
        // Each frame, go part of the way to the face we want. This gives a smooth, soft movement.
        Pose goal = PoseOf(Face);
        float step = 1f - Mathf.Exp(-speed * Time.deltaTime);
        now.leftTilt    = Mathf.Lerp(now.leftTilt,    goal.leftTilt,    step);
        now.rightTilt   = Mathf.Lerp(now.rightTilt,   goal.rightTilt,   step);
        now.leftHeight  = Mathf.Lerp(now.leftHeight,  goal.leftHeight,  step);
        now.rightHeight = Mathf.Lerp(now.rightHeight, goal.rightHeight, step);
        strength        = Mathf.Lerp(strength, Face == BrowMood.Neutral ? 0f : 1f, step);

        // The brows mirror each other, so "inner end down" is a minus turn on the left and a plus turn on the right
        Place(leftBrow,  leftHome,  leftSize,  -now.leftTilt,  now.leftHeight);
        Place(rightBrow, rightHome, rightSize, now.rightTilt, now.rightHeight);
    }

    private void Place(Transform brow, Vector3 home, Vector3 size, float angle, float height)
    {
        brow.localPosition = home + new Vector3(0f, height, forward * strength);
        brow.localRotation = Quaternion.Euler(0f, 0f, angle);

        float bigger = Mathf.Lerp(1f, browSize, strength);
        brow.localScale = new Vector3(size.x * bigger, size.y * bigger, size.z);
    }

    private Pose PoseOf(BrowMood m)
    {
        switch (m)
        {
            case BrowMood.Suspicious: return suspicious;
            case BrowMood.Softer:     return softer;
            case BrowMood.Happy:      return happy;
            case BrowMood.Annoyed:    return annoyed;
            case BrowMood.Neutral:    return default;   // all zeros: nothing moved
            default:                  return grumpy;
        }
    }

    // transform.Find only looks one level down; this looks through every child, grandchild, ...
    private static Transform FindDeep(Transform parent, string wanted)
    {
        foreach (Transform child in parent)
        {
            if (child.name == wanted) return child;
            Transform found = FindDeep(child, wanted);
            if (found != null) return found;
        }
        return null;
    }
}