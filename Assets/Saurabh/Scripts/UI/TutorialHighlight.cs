using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Put this on an object the day 1 guide points at (cages, shop computer, sign, deal monitor).
/// While the tutorial's current step is one of this object's steps, a soft glow shell is shown and pulses gently.
/// The glow fades out as the player walks up close, so it never covers the screen.
/// The glow shell is a child object with a see-through glowing material. Artists can recolour it later.
/// </summary>
public class TutorialHighlight : MonoBehaviour
{
    [Header("When should this object glow?")]
    [SerializeField] private TutorialStep[] steps;        // e.g. Feed + Clean for the cages
    [SerializeField] private DealGuideStep dealStep;      // first deal only: monitor and stamps = Stamp, register = Count

    [Header("The glow")]
    [SerializeField] private GameObject highlightVisual;  // the glow shell (a child of this object)
    [SerializeField] private float pulseSpeed = 2f;
    [SerializeField] private float pulseAmount = 0.03f;   // 0.03 = grows and shrinks by 3 percent

    [Header("Fade when the player is close")]
    [SerializeField] private float fadeStartDistance = 4f;  // farther than this: full glow
    [SerializeField] private float fadeEndDistance = 1.5f;  // closer than this: glow is gone

    // Every highlight in the scene, so the guide arrow can find "what to point at" for a step.
    // Each one adds itself when enabled and removes itself when disabled.
    public static readonly List<TutorialHighlight> All = new List<TutorialHighlight>();

    private void OnEnable()  { All.Add(this); }
    private void OnDisable() { All.Remove(this); }

    /// <summary>Is this object the target for that step? (e.g. a cage for Feed and Clean)</summary>
    public bool Covers(TutorialStep step) => System.Array.IndexOf(steps, step) >= 0;

    /// <summary>The point just above the top of this object, for the guide arrow to point at.</summary>
    public Vector3 GuidePoint
    {
        get
        {
            // The collider is the object's clickable shape, so its top is the top of the object
            Collider col = GetComponentInChildren<Collider>();
            if (col != null && col.enabled)
            {
                Bounds b = col.bounds;
                return new Vector3(b.center.x, b.max.y, b.center.z);
            }
            return transform.position + Vector3.up;   // no collider: a little above the pivot
        }
    }

    // HDRP Unlit materials store their colour under this name
    private const string ColorProperty = "_UnlitColor";

    private Vector3 baseScale;
    private bool glowing;

    private Renderer glowRenderer;
    private MaterialPropertyBlock block;
    private Color baseColor = Color.white;
    private bool canFade;          // true if the material has a colour we can fade

    private void Awake()
    {
        if (highlightVisual == null) return;

        baseScale = highlightVisual.transform.localScale;  // remember the size we set in the editor

        glowRenderer = highlightVisual.GetComponentInChildren<Renderer>(true);
        if (glowRenderer != null && glowRenderer.sharedMaterial != null
            && glowRenderer.sharedMaterial.HasProperty(ColorProperty))
        {
            baseColor = glowRenderer.sharedMaterial.GetColor(ColorProperty);  // the colour and alpha we set in the editor
            block = new MaterialPropertyBlock();
            canFade = true;
        }

        highlightVisual.SetActive(false);                  // start switched off
    }

    private void Update()
    {
        if (highlightVisual == null) return;

        bool shouldGlow = ShouldGlow();

        // Only switch the object on/off when the answer changes
        if (shouldGlow != glowing)
        {
            glowing = shouldGlow;
            highlightVisual.SetActive(glowing);
            if (!glowing) highlightVisual.transform.localScale = baseScale;
        }

        if (!glowing) return;

        // Gentle pulse: Sin gives a smooth wave between -1 and 1
        float pulse = 1f + Mathf.Sin(Time.time * pulseSpeed) * pulseAmount;
        highlightVisual.transform.localScale = baseScale * pulse;

        // Desk glows are seen from the chair, so they must not fade when close
        if (TutorialNote.CurrentDealStep == DealGuideStep.None) ApplyDistanceFade();
        else ShowFullGlow();
    }

    // Undoes any earlier distance fade
    private void ShowFullGlow()
    {
        if (glowRenderer == null) return;
        glowRenderer.enabled = true;
        if (canFade) glowRenderer.SetPropertyBlock(null);   // null = back to the material's own colour
    }

    // 1 = full glow (far away), 0 = invisible (right next to it)
    private void ApplyDistanceFade()
    {
        Camera cam = Camera.main;
        if (cam == null || glowRenderer == null) return;

        // Distance to the nearest point of the glow, not its centre,
        // so big objects like the desk fade when you stand beside them
        Vector3 nearest = glowRenderer.bounds.ClosestPoint(cam.transform.position);
        float distance = Vector3.Distance(cam.transform.position, nearest);

        float visibility = Mathf.InverseLerp(fadeEndDistance, fadeStartDistance, distance);

        if (canFade)
        {
            // Same colour, but the alpha (see-through amount) is scaled by visibility
            Color c = baseColor;
            c.a = baseColor.a * visibility;

            glowRenderer.GetPropertyBlock(block);
            block.SetColor(ColorProperty, c);
            glowRenderer.SetPropertyBlock(block);
        }
        else
        {
            // Fallback if the material has no fadeable colour: just hide it when close
            glowRenderer.enabled = visibility > 0.01f;
        }
    }

    private bool ShouldGlow()
    {
        // During the first deal, only the object for this part of the deal glows
        DealGuideStep deal = TutorialNote.CurrentDealStep;
        if (deal != DealGuideStep.None) return dealStep == deal;

        TutorialStep? current = TutorialNote.CurrentStep;
        if (!current.HasValue) return false;

        foreach (TutorialStep step in steps)
        {
            if (step == current.Value) return true;
        }
        return false;
    }
}