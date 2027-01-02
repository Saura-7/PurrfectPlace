using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The grumpy cat's minigame: she pushes a toy off the shelf, you move the cushion and catch it.
///
///   3 catches = she trusts you a little.      3 misses = she turns her back on you.
///
/// First test version: press T to start, and T again to stop.
///
/// How one round goes:
///   1. The toy appears beside her left or right paw (random)
///   2. PawSwipe plays. At the moment the paw hits, it "shouts" OnPush
///   3. We hear OnPush and let the toy fly to a random spot
///   4. When it lands, we check: is the cushion underneath?
///
/// Two things make her feel alive:
///   - BLUFFS: sometimes she lifts her paw, stares at you, and puts it back down
///   - HER FACE: every catch makes her a little less grumpy, so you can see the trust growing
///
/// Nothing here uses physics. We move the toy ourselves, so it always falls at the speed
/// we want and never gets stuck or bounces somewhere strange.
/// </summary>
public class CatchGame : MonoBehaviour
{
    [Header("Drag these in from the scene")]
    [SerializeField] private PawSwipe cat;                 // Cat_Playtime
    [SerializeField] private Transform toy;                // Playtime_ToyMouse
    [SerializeField] private Transform cushion;            // Playtime_Cushion
    [SerializeField] private CinemachineCamera gameCamera; // the camera in front of the shelf
    [SerializeField] private GameObject[] hideWhilePlaying; // HUD parts that only distract here (crosshair, arrow, panels)

    [Header("Winning and losing")]
    [SerializeField] private int catchesToWin = 3;
    [SerializeField] private int missesToLose = 3;

    [Header("The cushion")]
    [SerializeField] private float mouseSpeed = 0.003f;    // metres the cushion moves per pixel of mouse movement
    [SerializeField] private float cushionRange = 1.1f;    // how far it can go left and right (metres)
    [SerializeField] private float catchDistance = 0.32f;  // how close counts as a catch (half the cushion is 0.26)
    [SerializeField] private float cushionHeight = 0.12f;  // where the toy rests on top of it

    [Header("The toy")]
    [SerializeField] private float fallTime = 1.1f;        // seconds from the paw to the landing
    [SerializeField] private float fallHop = 0.15f;        // the small hop up as it leaves the shelf
    [SerializeField] private Vector2 landing = new Vector2(0.2f, 0.9f);  // lands this far to the side, between X and Y
    [SerializeField] private Vector2 waitBetween = new Vector2(0.5f, 1.3f); // random pause, so you can't learn the rhythm

    [Header("Bluffing")]
    [SerializeField, Range(0f, 1f)] private float bluffChance = 0.35f;  // 0 = never, 1 = every time she can
    [SerializeField] private int maxBluffs = 2;                         // more than this stops being funny

    private CatBrows brows;           // her eyebrows. Empty = the game still works, she just has no expressions
    private int bluffs;               // how many times she has bluffed this game

    private bool playing;
    private int catches, misses;
    private bool pushed;              // becomes true at the moment the paw hits the toy
    private float cushionX;           // where the cushion is: 0 = under the cat, minus = left, plus = right

    // Where everything stood before the game, so we can put it all back
    private Vector3 toyHome, cushionHome;
    private Quaternion toyHomeRotation, catHomeRotation;

    private Coroutine game;
    private readonly List<Behaviour> blocked = new List<Behaviour>();   // the scripts we switched off
    private readonly List<GameObject> hidden = new List<GameObject>();  // the HUD parts we hid

    private bool riding;              // true while the toy lies on the cushion
    private float ridingOffset;       // where on the cushion it landed, measured from the middle

    // The cat's position and right-hand direction when the game started. Everything slides along this
    // one line. We remember them, because when she turns her back her "right" turns with her.
    private Vector3 centre, right;

    // ==========================================
    // START AND STOP
    // ==========================================

    private void Awake()
    {
        if (gameCamera != null) gameCamera.gameObject.SetActive(false);   // only on while playing
    }

    private void Update()
    {
        if (Time.timeScale == 0f || DevConsole.IsOpen || RareCatPanel.IsOpen) return;   // paused, or typing

        if (Keyboard.current != null && Keyboard.current.tKey.wasPressedThisFrame)
        {
            if (playing) StopGame();
            else StartGame();
        }

        if (!playing) return;
        KeepPlayerBlocked();
        MoveCushion();
    }

    private void StartGame()
    {
        if (cat == null || toy == null || cushion == null || gameCamera == null)
        {
            Debug.LogWarning("CatchGame: a slot in the Inspector is still empty.", this);
            return;
        }

        playing = true;
        catches = 0;
        misses = 0;
        riding = false;

        bluffs = 0;
        brows = cat.GetComponent<CatBrows>();
        ShowTrust();   // she always starts out grumpy

        toyHome = toy.position;
        toyHomeRotation = toy.rotation;
        cushionHome = cushion.position;
        catHomeRotation = cat.transform.rotation;
        centre = cat.transform.position;
        right = cat.transform.right;
        cushionX = SideOf(cushionHome);

        cat.OnPush += HandlePush;   // start listening for the moment the paw hits
        gameCamera.gameObject.SetActive(true);
        BlockPlayer();
        HideHud();

        MessageUI.Notify("Move the mouse. Catch what she drops!");
        game = StartCoroutine(GameRoutine());
    }

    private void StopGame()
    {
        if (!playing) return;
        playing = false;

        if (game != null) StopCoroutine(game);
        game = null;

        // When you quit Play mode, Unity may have removed these already. Then there is nothing to put back.
        if (cat == null || toy == null || cushion == null || gameCamera == null) return;

        riding = false;
        cat.OnPush -= HandlePush;   // stop listening, or the next game would hear every push twice
        gameCamera.gameObject.SetActive(false);

        // Put everything back where it was
        toy.SetPositionAndRotation(toyHome, toyHomeRotation);
        cushion.position = cushionHome;
        cat.transform.rotation = catHomeRotation;

        foreach (Behaviour b in blocked)
            if (b != null) b.enabled = true;
        blocked.Clear();

        foreach (GameObject g in hidden)
            if (g != null) g.SetActive(true);
        hidden.Clear();
    }

    private void OnDisable()
    {
        StopGame();   // never leave the player stuck if this object is switched off
    }

    private void HandlePush() => pushed = true;

    // ==========================================
    // THE GAME
    // ==========================================

    // A coroutine is a function that can wait. So this reads from top to bottom like a story.
    private IEnumerator GameRoutine()
    {
        yield return new WaitForSeconds(1f);   // let the camera arrive

        while (catches < catchesToWin && misses < missesToLose)
        {
            bool rightPaw = Random.value < 0.5f;   // a coin flip
            PlaceToy(rightPaw);
            yield return new WaitForSeconds(Random.Range(waitBetween.x, waitBetween.y));

            if (ShouldBluff())
            {
                bluffs++;
                cat.Bluff(rightPaw);
                while (cat.IsSwiping) yield return null;
                if (brows != null) brows.Flash(BrowMood.Suspicious, 1f);   // one brow up: "what? I didn't do anything"
                yield return new WaitForSeconds(Random.Range(waitBetween.x, waitBetween.y));
            }

            while (cat.IsSwiping) yield return null;   // never ask for a swipe while the last one is still going
            pushed = false;
            cat.Swipe(rightPaw);
            while (!pushed) yield return null;     // wait here until the paw hits

            float landX = Random.Range(landing.x, landing.y) * (rightPaw ? 1f : -1f);
            yield return Fall(landX);
        }

        yield return Ending(catches >= catchesToWin);
        StopGame();
    }

    private bool ShouldBluff()
    {
        if (catches + misses == 0) return false;   // never the first time: the player is still learning what the paw means
        if (bluffs >= maxBluffs) return false;

        // One catch away from winning and she hasn't bluffed yet? Then she does it now.
        // So every game has at least one bluff, and it comes at the most exciting moment.
        bool lastChance = bluffs == 0 && catches == catchesToWin - 1;
        return lastChance || Random.value < bluffChance;
    }

    // Her face follows the number of catches. It never goes back, because trust never drops.
    private void ShowTrust()
    {
        if (brows == null) return;

        if (catches >= catchesToWin) brows.Show(BrowMood.Happy);
        else if (catches == 0)       brows.Show(BrowMood.Grumpy);
        else if (catches == 1)       brows.Show(BrowMood.Suspicious);
        else                         brows.Show(BrowMood.Softer);
    }

    // Puts the toy beside the paw that is about to push it
    private void PlaceToy(bool rightPaw)
    {
        riding = false;   // off the cushion, back on the shelf

        // You placed the toy beside one paw. For the other paw we mirror it to the other side.
        float side = SideOf(toyHome);
        float wanted = Mathf.Abs(side) * (rightPaw ? 1f : -1f);

        toy.SetPositionAndRotation(toyHome + right * (wanted - side), toyHomeRotation);
        Juice.PopIn(toy);
    }

    private IEnumerator Fall(float landX)
    {
        Vector3 start = toy.position;
        Vector3 end = CushionLine(landX) + Vector3.up * cushionHeight;

        for (float t = 0f; t < 1f; t += Time.deltaTime / fallTime)
        {
            // Sideways and forwards: quick at first, so it clears the edge of the shelf
            Vector3 p = Vector3.Lerp(start, end, Juice.EaseOut(t));

            // Downwards: t * t starts slowly and gets faster, which is how falling looks.
            // The second part is the small hop: 0 at the start, highest in the middle, 0 at the end.
            p.y = Mathf.Lerp(start.y, end.y, t * t) + fallHop * 4f * t * (1f - t);

            toy.position = p;
            toy.Rotate(right, 360f * Time.deltaTime, Space.World);   // tumble
            yield return null;
        }
        toy.SetPositionAndRotation(end, toyHomeRotation);

        // THE CHECK: how far is the cushion from where the toy landed?
        bool caught = Mathf.Abs(cushionX - landX) <= catchDistance;
        if (caught) yield return Caught(cushionX - landX);
        else yield return Missed(end);
    }

    private IEnumerator Caught(float offset)
    {
        catches++;
        ShowTrust();
        AudioManager.Play(Sfx.PurrClean);
        Juice.Squash(cushion);
        MessageUI.Notify($"Caught! {catches} of {catchesToWin}", ToastKind.Heart);

        // From now on MoveCushion carries the toy along, until PlaceToy puts it back on the shelf
        riding = true;
        ridingOffset = -offset;
        yield return new WaitForSeconds(0.7f);
    }

    private IEnumerator Missed(Vector3 from)
    {
        misses++;

        // The last little bit, from cushion height down to the floor
        Vector3 floor = from - Vector3.up * cushionHeight;
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.08f)
        {
            toy.position = Vector3.Lerp(from, floor, t);
            yield return null;
        }
        toy.position = floor;

        AudioManager.Play(Sfx.Thunk);
        Juice.Squash(toy);
        if (brows != null) brows.Flash(BrowMood.Annoyed, 0.9f);   // one cross look, then back to how she really feels
        MessageUI.Notify($"Missed! {misses} of {missesToLose}", ToastKind.Warning);
        yield return new WaitForSeconds(0.7f);
    }

    private IEnumerator Ending(bool won)
    {
        while (cat.IsSwiping) yield return null;   // let the paw come down first

        if (won)
        {
            if (cat.TryGetComponent(out CatReaction reaction)) reaction.Play(true);   // a hop with hearts
            if (cat.TryGetComponent(out CatFace face)) face.Content(2f);              // eyes closed: a happy cat
            MessageUI.Notify("Hmph. She likes you. Don't tell anyone.", ToastKind.Heart);
        }
        else
        {
            MessageUI.Notify("She's had enough of you for tonight.", ToastKind.Bad);

            // She turns her back on you
            Quaternion away = catHomeRotation * Quaternion.Euler(0f, 160f, 0f);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.7f)
            {
                cat.transform.rotation = Quaternion.Slerp(catHomeRotation, away, Juice.EaseOut(t));
                yield return null;
            }
        }
        yield return new WaitForSeconds(2.2f);
    }

    // ==========================================
    // THE CUSHION
    // ==========================================

    private void MoveCushion()
    {
        if (Mouse.current == null) return;

        // delta = how many pixels the mouse moved since the last frame
        float mouse = Mouse.current.delta.ReadValue().x;

        // The camera faces the cat, so the player's right is the CAT's left. That's why this is minus.
        cushionX = Mathf.Clamp(cushionX - mouse * mouseSpeed, -cushionRange, cushionRange);
        cushion.position = CushionLine(cushionX);

        // A caught toy lies on the cushion, so it goes wherever the cushion goes
        if (riding) toy.position = CushionLine(cushionX + ridingOffset) + Vector3.up * cushionHeight;
    }

    // How far a point is to the cat's right (plus) or left (minus).
    // Vector3.Dot measures how much of one arrow points along another arrow.
    private float SideOf(Vector3 point) => Vector3.Dot(point - centre, right);

    // The point on the cushion's line that is "x" metres to the side of the cat
    private Vector3 CushionLine(float x) => cushionHome + right * (x - SideOf(cushionHome));

    // ==========================================
    // HOLDING THE PLAYER STILL (the same idea as DealMode)
    // ==========================================

    private void BlockPlayer()
    {
        blocked.Clear();
        Block(FindFirstObjectByType<PlayerMovement>());
        Block(FindFirstObjectByType<CareSubsystem>());
        Block(FindFirstObjectByType<PlayerCarry>());
        Block(FindFirstObjectByType<InteractionPromptUI>());   // no "Feed" prompt while playing
        foreach (CinemachineInputAxisController look in FindObjectsByType<CinemachineInputAxisController>(FindObjectsSortMode.None))
            Block(look);                                       // the mouse moves the cushion, not your head
    }

    private void HideHud()
    {
        hidden.Clear();
        foreach (GameObject g in hideWhilePlaying)
        {
            if (g == null || !g.activeSelf) continue;   // already hidden: not ours to bring back
            g.SetActive(false);
            hidden.Add(g);
        }
    }

    private void Block(Behaviour b)
    {
        if (b == null || !b.enabled) return;
        b.enabled = false;
        blocked.Add(b);   // remember it, so StopGame only switches on what we switched off
    }

    // Closing the pause menu switches the player's scripts back on, so we switch them off again
    private void KeepPlayerBlocked()
    {
        foreach (Behaviour b in blocked)
            if (b != null && b.enabled) b.enabled = false;
        foreach (GameObject g in hidden)
            if (g != null && g.activeSelf) g.SetActive(false);   // the pause menu also brings back the crosshair
    }
}