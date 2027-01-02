using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The card that appears beside the cat when you win a minigame: what she just told you about herself.
///
/// It only DRAWS. PlaytimeManager decides what to show and when it closes.
/// Put this on an object that is always on, and drag in the panel that switches on and off.
/// (If the script sat on the panel itself, it would switch itself off and never wake up.)
/// </summary>
public class PlaytimeCard : MonoBehaviour
{
    public static PlaytimeCard Instance { get; private set; }

    [SerializeField] private GameObject panel;
    [SerializeField] private TextMeshProUGUI titleText;      // "Mochi trusts you"
    [SerializeField] private Image chip;                     // the coloured box behind the trait name
    [SerializeField] private TextMeshProUGUI chipText;       // "Night owl"
    [SerializeField] private TextMeshProUGUI lineText;       // "Wide awake at midnight."
    [SerializeField] private TextMeshProUGUI continueText;   // "[E] Continue"

    [Header("When she becomes a star")]
    [SerializeField] private Color starColor = new Color(0.91f, 0.64f, 0.23f);   // warm gold
    [SerializeField, TextArea] private string starLine = "You know her by heart, and she trusts you.";

    private void Awake()
    {
        Instance = this;
        Hide();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>She told you one of her traits.</summary>
    public void ShowTrait(BaseCat cat, TraitData trait)
    {
        Show($"{cat.DisplayName} trusts you", trait.traitName, trait.color, trait.revealLine);
    }

    /// <summary>You already knew both her traits: now she is a star.</summary>
    public void ShowStar(BaseCat cat)
    {
        Show($"{cat.DisplayName} is a star!", "STAR", starColor, starLine);
    }

    public void Hide()
    {
        if (panel != null) panel.SetActive(false);
    }

    // Both cards look the same, only the words and the colour differ
    private void Show(string title, string chipWords, Color color, string line)
    {
        titleText.text = title;
        chipText.text = chipWords;
        chip.color = color;
        lineText.text = line;
        continueText.text = $"<b>[{InputPrompts.Get(PromptAction.Play)}]</b> Continue";

        panel.SetActive(true);
        Juice.PopIn(panel.transform, 0.25f);
    }
}
