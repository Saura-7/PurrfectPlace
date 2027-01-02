using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The evening: look at a cat in her cage, press the PlayWithCat key, and play with her.
///
/// It does everything AROUND a minigame, so the games only have to be games:
///   fade out → move the cat from her cage to the play corner → fade in → play
///   fade out → put her back in her cage → fade in
///
/// The rules it guards:
///   - only in the evening
///   - one cat, one try, each evening (win or lose)
///   - only cats whose personality has a minigame
/// </summary>
public class PlaytimeManager : MonoBehaviour
{
    public static PlaytimeManager Instance { get; private set; }

    [Header("The minigames")]
    [SerializeField] private MiniGame[] games;               // one for each personality. For now: only CatchGame

    [Header("Settings")]
    [SerializeField] private float reach = 5f;               // how close you must be to the cage (metres)
    [SerializeField] private float fadeTime = 0.4f;
    [Tooltip("How much of her body type you still see while playing. 0 = every cat is the same size, 1 = her real size (a chonky cat won't fit on the screen)")]
    [SerializeField, Range(0f, 1f)] private float bodyDifference = 0.2f;
    [SerializeField] private GameObject[] hideWhilePlaying;  // HUD parts that only distract here

    private bool playedTonight;
    private bool wasEvening;
    private bool busy;              // true from the first fade to the last one
    private MiniGame current;       // the game being played, or null

    // The keys live in the InputSystem_Actions asset, not in this script. So changing a key needs no code.
    private InputSystem_Actions inputActions;
    private InputAction playAction;     // PlayWithCat: a normal press
    private InputAction stopAction;     // StopPlaying: has a Hold interaction, so it only fires after holding

    private readonly List<Behaviour> blocked = new List<Behaviour>();    // the scripts we switched off
    private readonly List<GameObject> hidden = new List<GameObject>();   // the HUD parts we hid

    /// <summary>Is it evening? Other scripts ask this to follow the rule "no money in the evening".</summary>
    public static bool IsEvening => DayManager.Instance != null && DayManager.Instance.Phase == DayPhase.Evening;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // The same pattern as CareSubsystem: make the input, switch it on, and throw it away when we're done
    private void OnEnable()
    {
        inputActions = new InputSystem_Actions();
        playAction = inputActions.Player.PlayWithCat;
        stopAction = inputActions.Player.StopPlaying;
        playAction.Enable();
        stopAction.Enable();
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
        // A new evening has started: you may play again
        if (IsEvening && !wasEvening) playedTonight = false;
        wasEvening = IsEvening;

        if (Time.timeScale == 0f || DevConsole.IsOpen || RareCatPanel.IsOpen) return;   // paused, or typing
        if (busy) KeepBlocked();

        if (current != null && current.IsRunning)
        {
            // Stopping uses up tonight's only try, so a quick tap by accident must not do it.
            // WasPerformedThisFrame = "the action is complete". For a Hold, that is after the full second.
            if (stopAction.WasPerformedThisFrame()) current.GiveUp();
        }
        else if (!busy && playAction.WasPressedThisFrame())
        {
            TryPlay();
        }
    }

    // ==========================================
    // WHO CAN PLAY
    // ==========================================

    /// <summary>Can the player play with this cat right now? The prompt at the cage uses it too, so they always agree.</summary>
    public static bool CanPlayWith(BaseCat cat)
    {
        return Instance != null && cat != null && IsEvening
               && !Instance.playedTonight && !Instance.busy
               && Instance.GameFor(cat) != null
               && CageManager.Instance != null && CageManager.Instance.CageOf(cat) != null;   // only cats in a cage
    }

    private MiniGame GameFor(BaseCat cat)
    {
        foreach (MiniGame game in games)
            if (game != null && game.CatSpot != null && game.Personality == cat.Behavior) return game;
        return null;   // no game for this personality yet
    }

    private void TryPlay()
    {
        // Hands full, sitting down or moving furniture: finish that first
        if (PlayerCarry.Instance != null && PlayerCarry.Instance.IsCarrying) return;
        if (DealMode.IsOpen || ShopComputer.IsOpen) return;
        if (DecorPlacer.Instance != null && (DecorPlacer.Instance.MoveModeOn || DecorPlacer.Instance.IsMoving)) return;

        // The same ray as feeding and petting: straight from the middle of the screen
        Camera cam = Camera.main;
        if (cam == null) return;
        if (!Physics.Raycast(new Ray(cam.transform.position, cam.transform.forward), out RaycastHit hit, reach)) return;

        BaseCat cat = hit.collider.GetComponent<BaseCat>();
        if (CanPlayWith(cat)) StartCoroutine(PlayRoutine(cat, GameFor(cat)));
    }

    // ==========================================
    // ONE PLAYTIME, FROM CAGE TO CAGE
    // ==========================================

    private IEnumerator PlayRoutine(BaseCat cat, MiniGame game)
    {
        busy = true;
        playedTonight = true;      // one try. It counts from the moment you choose her.
        current = game;
        Transform cage = CageManager.Instance.CageOf(cat);
        BlockPlayer();

        // --- To the play corner ---
        yield return CoverScreen();

        SetPlaying(cat, true);
        // The real cat, not a copy. CageManager still remembers her cage.
        cat.MoveTo(game.CatSpot, standOnSurface: true, size: PlaySize(cat));
        game.SetUp(cat);
        HideHud();

        yield return ShowScreen();

        // --- Play, and wait until the game says it's over ---
        bool over = false;
        bool won = false;
        void WhenFinished(bool result) { won = result; over = true; }   // a small function inside a function: only used here
        game.Finished += WhenFinished;
        game.Begin();
        while (!over) yield return null;
        game.Finished -= WhenFinished;

        // --- You won: she tells you something, while she is still standing in front of you ---
        if (won) yield return ShowReward(cat);

        // --- Back to her cage ---
        yield return CoverScreen();

        game.CleanUp();
        SetPlaying(cat, false);
        CageManager.Instance.ReturnCatToCage(cage, cat);
        ShowHud();
        current = null;

        yield return ShowScreen();
        UnblockPlayer();
        busy = false;
    }

    // A chonky cat is 1.5 times bigger than a normal one: her head left the screen, and her paws didn't match the toy.
    // So while playing, every cat is close to normal size. Chonky: 1.1, skinny: 0.9.
    private float PlaySize(BaseCat cat)
    {
        float real = CatFactory.SizeOf(cat.Body);               // chonky = 1.5
        float wanted = Mathf.Lerp(1f, real, bodyDifference);    // Lerp = go part of the way from 1 to her real size
        return wanted / real;                                   // what to multiply her real size by, to get there
    }

    private IEnumerator ShowReward(BaseCat cat)
    {
        if (cat.IsStar) yield break;   // already a star: this evening was just for fun

        bool firstTrust = !cat.TrustsYou;        // ask this BEFORE LearnFromPlay, because that line changes the answer
        TraitData trait = cat.LearnFromPlay();   // a trait, or null when she became a star

        // The first time she trusts you, she should have a name
        if (firstTrust && cat.NeedsName)
        {
            RareCatPanel.AskName(cat);
            while (RareCatPanel.IsOpen) yield return null;   // wait here until you saved a name or chose "Name later"
        }

        PlaytimeCard card = PlaytimeCard.Instance;
        if (card == null) yield break;           // no card in the scene: she still learned it, and the tag will show it

        if (trait != null) card.ShowTrait(cat, trait);
        else card.ShowStar(cat);
        AudioManager.Play(trait != null ? Sfx.PurrClean : Sfx.RareCat, cat.VoicePitch, 1f);

        // No timer: everybody reads at their own speed.
        // We skip one frame first, so a key press from the game can't close the card straight away.
        yield return null;
        while (Time.timeScale == 0f || !playAction.WasPressedThisFrame()) yield return null;
        card.Hide();
    }

    private IEnumerator CoverScreen()
    {
        PauseMenu.PauseDisabled = true;      // no pause menu in the middle of a fade
        yield return ScreenFader.FadeTo(1f, fadeTime);
    }

    private IEnumerator ShowScreen()
    {
        yield return new WaitForSeconds(0.35f);   // the camera needs a moment to slide to its new place
        yield return ScreenFader.FadeTo(0f, fadeTime);
        PauseMenu.PauseDisabled = false;
    }

    // While playing she doesn't nap or wander off in her thoughts, and she looks straight at you
    private static void SetPlaying(BaseCat cat, bool playing)
    {
        if (cat.TryGetComponent(out CatIdle idle)) idle.enabled = !playing;
        if (playing && cat.TryGetComponent(out CatNap nap)) nap.WakeUp();
        if (cat.TryGetComponent(out CatFace face)) face.StareAtPlayer = playing;
    }

    // ==========================================
    // HOLDING THE PLAYER STILL (the same idea as DealMode)
    // ==========================================

    private void BlockPlayer()
    {
        blocked.Clear();
        Block(FindFirstObjectByType<PlayerMovement>());
        Block(FindFirstObjectByType<CareSubsystem>());
        Block(FindFirstObjectByType<PlayerCarry>());
        Block(FindFirstObjectByType<DecorPlacer>());
        Block(FindFirstObjectByType<ReceptionDesk>());         // it also handles clicks on the sign
        Block(FindFirstObjectByType<InteractionPromptUI>());
        foreach (CinemachineInputAxisController look in FindObjectsByType<CinemachineInputAxisController>(FindObjectsSortMode.None))
            Block(look);                                       // the mouse is for the game, not for your head
    }

    private void Block(Behaviour b)
    {
        if (b == null || !b.enabled) return;
        b.enabled = false;
        blocked.Add(b);   // remember it, so we only switch on what we switched off
    }

    private void UnblockPlayer()
    {
        foreach (Behaviour b in blocked)
            if (b != null) b.enabled = true;
        blocked.Clear();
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

    private void ShowHud()
    {
        foreach (GameObject g in hidden)
            if (g != null) g.SetActive(true);
        hidden.Clear();
    }

    // Closing the pause menu switches the player's scripts and the crosshair back on, so we switch them off again
    private void KeepBlocked()
    {
        foreach (Behaviour b in blocked)
            if (b != null && b.enabled) b.enabled = false;
        foreach (GameObject g in hidden)
            if (g != null && g.activeSelf) g.SetActive(false);
    }
}