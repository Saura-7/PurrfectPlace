using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using TMPro;

// One shared tag that appears above whichever cat the player is looking at.
// InteractionPromptUI calls Show(cat) every frame while looking at a cat, and Hide() otherwise.
//
// The tag lives on the HUD canvas (Screen Space - Overlay), NOT in the 3D world.
// Every frame we find where the cat's head is ON SCREEN and move the tag there.
// Because it is drawn on top of the screen, cages can't cover it, and HDRP fog,
// exposure and depth of field can't wash it out.
public class CatInfoTag : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GameObject content;                  // the panel (background), turned on/off
    // FormerlySerializedAs keeps the Inspector link this field had when it was called "label"
    [FormerlySerializedAs("label")]
    [SerializeField] private TextMeshProUGUI title;               // personality, or the cat's name
    [SerializeField] private TextMeshProUGUI priceText;           // what the cat is worth

    [Header("Dots: care still needed for the next trait")]
    [SerializeField] private GameObject dotsRow;                  // hidden once every trait is known
    [SerializeField] private Image[] dots;                        // the 4 small circles
    [SerializeField] private Color dotFilled = Color.white;
    [SerializeField] private Color dotEmpty = new Color(1f, 1f, 1f, 0.25f);

    [Header("Trait chips")]
    [SerializeField] private Image[] chips;                       // the 2 coloured boxes
    [SerializeField] private TextMeshProUGUI[] chipLabels;        // the text inside each box, same order
    [SerializeField] private Color unknownChip = new Color(0f, 0f, 0f, 0.35f);

    [Header("Tip")]
    [SerializeField] private TipData traitTip;                    // explains the dots, the first time only

    [Header("Placement")]
    [SerializeField] private float heightAboveCat = 0.15f; // gap above the cat's head (world units)
    [SerializeField] private float screenOffsetY = 20f;    // extra gap on screen (pixels)

    // True while the tag is up. "static" means other scripts can ask CatInfoTag itself,
    // without needing a link to this object. Only this script can change it.
    public static bool IsShowing { get; private set; }

    private BaseCat target;
    private string lastState = "";
    private RectTransform rect;

    private void Awake()
    {
        rect = (RectTransform)transform;
        Hide();
    }

    // Called by InteractionPromptUI while the player looks at a cat.
    public void Show(BaseCat cat)
    {
        bool newCat = cat != target || (content != null && !content.activeSelf);
        target = cat;
        IsShowing = true;
        if (content != null && !content.activeSelf) content.SetActive(true);

        // Only redraw when something on the tag changed (saves work every frame)
        string state = $"{cat.TotalCare}|{cat.IsRare}|{cat.OnHold}|{cat.IsResident}|{cat.CatName}|{cat.KnownTraits}|{cat.IsStar}|{PlaytimeManager.IsEvening}";
        bool changed = newCat || state != lastState;
        if (changed)
        {
            lastState = state;
            Redraw(cat);
        }

        // First look at a cat with something left to discover: explain the dots.
        // TipCard remembers what it has shown, so this appears only once per run.
        if (newCat && cat.KnownTraits < cat.Traits.Length) TipCard.Show(traitTip);

        if (content == null) return;
        if (newCat) Juice.PopIn(content.transform, 0.15f);          // looked at a different cat: quick pop
        else if (changed) Juice.Punch(content.transform, 0.08f);    // same cat, new numbers (you just fed it): small bump
    }

    // The tag shows only what helps you decide: who the cat is, what you know, what it's worth.
    // What you can DO (keys and costs) is in the prompt under the crosshair.
    private void Redraw(BaseCat cat)
    {
        title.text = TitleText(cat);
        int bonus = CareRules.StarBonus(cat);
        string extra = bonus > 0 ? $"  <color=#E9A23B>+{bonus}</color>" : "";   // what a star adds at the desk
        priceText.text = $"{cat.CalculateFinalPrice()} GP{extra}";
        priceText.gameObject.SetActive(!PlaytimeManager.IsEvening);   // in the evening she is a cat, not a price
        DrawDots(cat);
        DrawChips(cat);
    }

    // A named cat shows its name with the personality under it, an unnamed cat shows just the personality
    private static string TitleText(BaseCat cat)
    {
        string name = string.IsNullOrEmpty(cat.CatName)
            ? cat.Behavior.ToString()
            : $"{cat.CatName}\n<size=65%>{cat.Behavior}</size>";

        string badge = "";
        if (cat.IsResident) badge = "RARE · Resident";
        else if (cat.IsRare) badge = cat.OnHold ? "RARE · On hold" : "RARE";

        // A star can also be rare: then she wears both
        if (cat.IsStar) badge = badge == "" ? "STAR" : "STAR · " + badge;

        if (badge == "") return name;
        return $"<size=65%><color=#E9A23B>{badge}</color></size>\n{name}";
    }

    private void DrawDots(BaseCat cat)
    {
        int care = cat.TotalCare;
        int target = CareRules.NextTierAt(care);        // care total that reveals the next trait
        bool more = cat.KnownTraits < cat.Traits.Length && target > 0;
        dotsRow.SetActive(more);
        if (!more) return;

        int firstStep = CareRules.NextTierAt(0);        // where the first trait appears
        int start = care < firstStep ? 0 : firstStep;   // where the current stretch began
        for (int i = 0; i < dots.Length; i++)
        {
            dots[i].gameObject.SetActive(i < target - start);
            dots[i].color = i < care - start ? dotFilled : dotEmpty;
        }
    }

    private void DrawChips(BaseCat cat)
    {
        for (int i = 0; i < chips.Length; i++)
        {
            bool exists = i < cat.Traits.Length;
            chips[i].gameObject.SetActive(exists);
            if (!exists) continue;

            bool known = i < cat.KnownTraits;
            chips[i].color = known ? cat.Traits[i].color : unknownChip;
            chipLabels[i].text = known ? cat.Traits[i].traitName : "?";
        }
    }

    public void Hide()
    {
        target = null;
        IsShowing = false;
        lastState = "";
        if (content != null) content.SetActive(false);
    }

    // LateUpdate runs after everything else moved this frame (including the cat's hop),
    // so the tag follows the cat smoothly.
    private void LateUpdate()
    {
        if (target == null) return;

        Camera cam = Camera.main;
        if (cam == null) return;

        // Find the top of the cat using its real size in the world (BaseCat works it out)
        Vector3 top = target.TopPosition;

        // WorldToScreenPoint turns a 3D position into a pixel position on the screen.
        // x and y are pixels; z is how far in front of the camera the point is.
        Vector3 screenPoint = cam.WorldToScreenPoint(top + Vector3.up * heightAboveCat);

        // z below 0 means the point is behind the camera, so don't draw it
        if (screenPoint.z < 0f)
        {
            content.SetActive(false);
            return;
        }
        if (!content.activeSelf) content.SetActive(true);

        rect.position = new Vector3(screenPoint.x, screenPoint.y + screenOffsetY, 0f);
    }
}