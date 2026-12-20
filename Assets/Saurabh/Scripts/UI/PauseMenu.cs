using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Unity.Cinemachine;

/// <summary>
/// Pause menu: Resume, Restart, Quit.
/// Put this on its own always-active object (NOT on the pause panel itself),
/// or it stops running when the panel is hidden.
/// The day summary screen also uses FreezeGame, UnfreezeGame, Restart and QuitGame from here.
/// </summary>
public class PauseMenu : MonoBehaviour
{
    [SerializeField] private GameObject crosshair;   // hidden while the game is frozen (pause menu, day summary)

    public static bool IsPaused { get; private set; }

    // Set to true while the day summary is showing, so the pause key can't un-freeze it
    public static bool PauseDisabled { get; set; }

    [SerializeField] private GameObject pausePanel;

    private InputSystem_Actions inputActions;

    // The gameplay scripts we switch off while the game is frozen
    private readonly List<Behaviour> pausedBehaviours = new List<Behaviour>();

    private void Awake()
    {
        inputActions = new InputSystem_Actions();
    }

    private void OnEnable()
    {
        inputActions.Player.Pause.Enable();
    }

    private void OnDisable()
    {
        inputActions.Player.Pause.Disable();
    }

    private void Start()
    {
        // Always begin in a clean, unpaused state
        IsPaused = false;
        PauseDisabled = false;
        Time.timeScale = 1f;
        if (pausePanel != null) pausePanel.SetActive(false);
    }

    private void OnDestroy()
    {
        // Safety: never leave the game frozen if this object is destroyed while paused
        Time.timeScale = 1f;
        IsPaused = false;
    }

    private void Update()
    {
        if (PauseDisabled) return;
        if (DevConsole.BlocksPause) return;   // Esc closes the console instead of pausing
        if (RareCatPanel.BlocksPause) return; // Esc closes the rare cat panel instead of pausing
        if (ShopComputer.BlocksPause || DealMode.BlocksPause) return; // Esc stands up from the shop PC instead of pausing
        if (TipCard.BlocksPause) return;        // Esc closes the tip card instead of pausing

        if (inputActions.Player.Pause.WasPressedThisFrame())
        {
            if (IsPaused) Resume();
            else Pause();
        }
    }

    // ==========================================
    // BUTTON METHODS (hooked up in the Inspector)
    // ==========================================

    public void Pause()
    {
        if (IsPaused) return;

        FreezeGame();
        pausePanel.SetActive(true);
        AudioManager.SetMuffled(true);   // the music sounds far away while paused
    }

    public void Resume()
    {
        if (!IsPaused) return;

        pausePanel.SetActive(false);
        UnfreezeGame();
        AudioManager.SetMuffled(false);  // the music returns to normal
    }

    public void Restart()
    {
        // IMPORTANT: unfreeze time first, or the reloaded scene starts frozen
        Time.timeScale = 1f;
        AudioManager.SetMuffled(false);   // a static setting survives the reload, so clear it
        IsPaused = false;
        PauseDisabled = false;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ==========================================
    // FREEZE AND UNFREEZE (used by pause and by the day summary)
    // ==========================================

    public void FreezeGame()
    {
        IsPaused = true;
        Time.timeScale = 0f;

        CollectBehaviours();
        SetBehavioursEnabled(false);

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (crosshair != null) crosshair.SetActive(false);   // the mouse cursor takes over
    }

    public void UnfreezeGame()
    {
        IsPaused = false;
        PauseDisabled = false;
        Time.timeScale = 1f;

        SetBehavioursEnabled(true);

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        if (crosshair != null) crosshair.SetActive(true);
    }

    // ==========================================
    // HELPERS
    // ==========================================

    private void CollectBehaviours()
    {
        pausedBehaviours.Clear();

        AddIfFound(FindFirstObjectByType<PlayerMovement>());
        AddIfFound(FindFirstObjectByType<CareSubsystem>());
        AddIfFound(FindFirstObjectByType<ReceptionDesk>());
        AddIfFound(FindFirstObjectByType<InteractionPromptUI>());
        AddIfFound(FindFirstObjectByType<CinemachineInputAxisController>()); // mouse and stick look
    }

    private void AddIfFound(Behaviour behaviour)
    {
        if (behaviour != null) pausedBehaviours.Add(behaviour);
    }

    private void SetBehavioursEnabled(bool value)
    {
        foreach (Behaviour behaviour in pausedBehaviours)
        {
            if (behaviour != null) behaviour.enabled = value;
        }
    }
}