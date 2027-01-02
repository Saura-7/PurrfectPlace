using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// The panel that opens when you press F on a cat, and after you take in a stray.
///
///   An ordinary cat  → name or rename it
///   Rare cat ON HOLD → name it (or roll a random name with the dice) and Keep as resident,
///                      or Put up for adoption, or Decide later
///   A RESIDENT       → Put up for adoption (back into a free cage), or Close
///
/// While it's open the game keeps running, but walking, looking and care keys are switched off
/// and the mouse is free, exactly like the developer console.
/// Put this on the HUD canvas; the panel itself starts hidden.
/// </summary>
public class RareCatPanel : MonoBehaviour
{
    private static RareCatPanel instance;

    [Header("Panel")]
    [SerializeField] private GameObject panel;              // the card that shows and hides
    [SerializeField] private TextMeshProUGUI titleText;     // "A rare cat!" or the resident's name
    [SerializeField] private TextMeshProUGUI infoText;      // what the choices mean

    [Header("Naming")]
    [SerializeField] private GameObject nameRow;            // the input + dice, hidden for residents
    [SerializeField] private TMP_InputField nameInput;
    [SerializeField] private Button diceButton;
    [SerializeField] private int maxNameLength = 14;

    [Header("Buttons")]
    [SerializeField] private Button keepButton;             // Keep as resident
    [SerializeField] private TextMeshProUGUI keepLabel;
    [SerializeField] private Button adoptButton;            // Put up for adoption
    [SerializeField] private TextMeshProUGUI adoptLabel;
    [SerializeField] private Button closeButton;            // Decide later / Close
    [SerializeField] private TextMeshProUGUI closeLabel;

    public static bool IsOpen { get; private set; }

    // Same trick as the console: Esc closes the panel, and the pause menu must not see that same Esc
    private static int closedOnFrame = -10;
    public static bool BlocksPause => IsOpen || Time.frameCount <= closedOnFrame + 1;

    private BaseCat cat;
    private bool onlyNaming;   // true when we only ask for a name, even for a rare cat (see AskName)
    private readonly List<Behaviour> blocked = new List<Behaviour>();

    private void Awake()
    {
        instance = this;
        if (panel != null) panel.SetActive(false);
        if (nameInput != null) nameInput.characterLimit = maxNameLength;

        // Wire the buttons in code, so nothing needs dragging into OnClick lists
        diceButton.onClick.AddListener(RollName);
        keepButton.onClick.AddListener(Keep);
        adoptButton.onClick.AddListener(Adopt);
        closeButton.onClick.AddListener(Close);
    }

    private void Update()
    {
        if (!IsOpen) return;

        // Esc, or the cat was taken away somehow: close
        if ((Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) || cat == null)
            Close();
    }

    // ==========================================
    // OPEN
    // ==========================================

    public static void Open(BaseCat cat)
    {
        if (instance == null || cat == null || IsOpen || DevConsole.IsOpen || PauseMenu.IsPaused) return;
        instance.Show(cat, false);
    }

    /// <summary>
    /// You just won her trust, and she has no name yet: ask for one.
    /// It only shows the name box. A rare cat can't be kept or put up for adoption from here,
    /// because she is standing in the play corner and not in her cage.
    /// </summary>
    public static void AskName(BaseCat cat)
    {
        if (instance == null || cat == null || IsOpen || DevConsole.IsOpen || PauseMenu.IsPaused) return;
        instance.Show(cat, true);
    }

    private void Show(BaseCat target, bool nameOnly)
    {
        cat = target;
        onlyNaming = nameOnly;
        string traits = $"{cat.Pattern} · {cat.Body} · {cat.Behavior}";

        if (onlyNaming) ShowTrustNaming();
        else if (cat.IsResident) ShowResident(traits);
        else if (cat.IsRare && cat.OnHold) ShowRareChoice(traits);
        else ShowNaming(traits);

        panel.SetActive(true);
        Juice.PopIn(panel.transform, 0.25f);
        SetOpen(true);
    }

    // A resident: rename it, or put it up for adoption
    private void ShowResident(string traits)
    {
        titleText.text = cat.CatName;
        infoText.text = $"{traits}\nLives here as part of the family.\n" +
                        $"Put up for adoption: it moves back into a free cage and can be adopted for {cat.CalculateFinalPrice()} GP.";
        SetUpNameRow(cat.CatName);
        SetKeepButton(true, "Save name", true);

        bool cageFree = CageManager.Instance.GetAvailableCage() != null;
        SetAdoptButton(true, cageFree ? "Put up for adoption" : "No free cage", cageFree);
        closeLabel.text = "Close";
    }

    // A rare cat on hold: keep it, or put it up for adoption
    private void ShowRareChoice(string traits)
    {
        titleText.text = "A rare cat!";
        infoText.text = $"{traits}\nKeep it as a resident: it leaves its cage and needs no care.\n" +
                        $"Or put it up for adoption: worth {cat.CalculateFinalPrice()} GP now.";
        SetUpNameRow(string.IsNullOrEmpty(cat.CatName) ? NameList.Pick() : cat.CatName);

        // Explain WHY a button can't be used, right on the button
        bool spot = ResidentCats.Instance != null && ResidentCats.Instance.HasFreeSpot;
        SetKeepButton(true, spot ? "Keep as resident" : "No free resident spot", spot);
        SetAdoptButton(true, "Put up for adoption", true);
        closeLabel.text = "Decide later";
    }

    // Any other cat: just the name
    private void ShowNaming(string traits)
    {
        bool unnamed = string.IsNullOrEmpty(cat.CatName);
        titleText.text = unnamed ? "Name this cat" : $"Rename {cat.CatName}";
        infoText.text = unnamed ? $"{traits}\nType a name, or roll the dice." : traits;
        SetUpNameRow(unnamed ? NameList.Pick() : cat.CatName);
        SetKeepButton(true, "Save name", true);
        SetAdoptButton(false, "", false);
        closeLabel.text = unnamed ? "Name later" : "Cancel";
    }

    // The first time she trusts you
    private void ShowTrustNaming()
    {
        titleText.text = "She trusts you!";
        infoText.text = "What will you call her?\nType a name, or roll the dice.";
        SetUpNameRow(NameList.Pick());
        SetKeepButton(true, "Save name", true);
        SetAdoptButton(false, "", false);
        closeLabel.text = "Name later";
    }

    private void SetUpNameRow(string startingName)
    {
        nameRow.SetActive(true);
        nameInput.text = startingName;
    }

    private void SetKeepButton(bool visible, string text, bool usable)
    {
        keepButton.gameObject.SetActive(visible);
        keepButton.interactable = usable;
        keepLabel.text = text;
    }

    private void SetAdoptButton(bool visible, string text, bool usable)
    {
        adoptButton.gameObject.SetActive(visible);
        adoptButton.interactable = usable;
        adoptLabel.text = text;
    }

    // ==========================================
    // THE BUTTONS
    // ==========================================

    private void RollName()
    {
        nameInput.text = NameList.Pick();
        Juice.Punch(diceButton.transform, 0.2f);
    }

    // The first button: "Keep as resident" for a rare cat on hold, "Save name" for everyone else
    private void Keep()
    {
        if (cat == null) return;

        if (cat.IsRare && cat.OnHold && !onlyNaming)
        {
            if (ResidentCats.Instance != null && ResidentCats.Instance.MakeResident(cat, TypedName())) Close();
            return;
        }

        cat.CatName = TypedName();
        if (!onlyNaming)   // after playtime, the card says her name instead
            MessageUI.Notify($"Say hello to {cat.CatName}!", ToastKind.Heart);
        Close();
    }

    private void Adopt()
    {
        if (cat == null || ResidentCats.Instance == null) return;

        string chosen = TypedName();
        if (ResidentCats.Instance.PutUpForAdoption(cat))
        {
            cat.CatName = chosen;   // keep the name even though it is leaving one day
            Close();
        }
    }

    // What is in the box, without spaces at the ends. An empty box gets a random name, so no cat is ever called ""
    private string TypedName()
    {
        string chosen = nameInput.text.Trim();
        return chosen.Length == 0 ? NameList.Pick() : chosen;
    }

    public void Close()
    {
        if (!IsOpen) return;
        panel.SetActive(false);
        cat = null;
        SetOpen(false);
    }

    // ==========================================
    // BLOCKING THE GAME WHILE OPEN (same as the console)
    // ==========================================

    private void SetOpen(bool open)
    {
        IsOpen = open;
        if (!open) closedOnFrame = Time.frameCount;

        if (open)
        {
            blocked.Clear();
            TryBlock(FindFirstObjectByType<PlayerMovement>());
            TryBlock(FindFirstObjectByType<CareSubsystem>());
            TryBlock(FindFirstObjectByType<ReceptionDesk>());
            TryBlock(FindFirstObjectByType<InteractionPromptUI>());
            TryBlock(FindFirstObjectByType<PlayerCarry>());           // so typing "c" doesn't pick up a cat
            TryBlock(FindFirstObjectByType<DecorPlacer>());           // so typing "v" doesn't start move mode
            TryBlock(FindFirstObjectByType<CinemachineInputAxisController>());   // mouse look

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            foreach (Behaviour b in blocked)
            {
                if (b != null) b.enabled = true;
            }
            blocked.Clear();

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void TryBlock(Behaviour behaviour)
    {
        if (behaviour == null || !behaviour.enabled) return;   // only switch back on what WE switched off
        behaviour.enabled = false;
        blocked.Add(behaviour);
    }
}