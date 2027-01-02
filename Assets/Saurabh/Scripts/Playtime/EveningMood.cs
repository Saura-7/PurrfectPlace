using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Switches the shop between its day look and its evening look.
///
/// The evening look is a "Volume": a box of screen effects (warm colour, darker edges).
/// A Volume has a weight. 0 = no effect, 1 = full effect. So evening is just: weight 1.
///
/// Setup: a Global Volume in the scene, with this script on the same object.
/// DayManager calls Set(true) and Set(false) while the screen is fully cream.
/// </summary>
[RequireComponent(typeof(Volume))]
public class EveningMood : MonoBehaviour
{
    [Tooltip("Objects that are only there in the evening, such as a lamp or the play corner. Can stay empty.")]
    [SerializeField] private GameObject[] onlyInEvening;

    private static EveningMood instance;
    private Volume volume;

    private void Awake()
    {
        instance = this;
        volume = GetComponent<Volume>();
        Apply(false);   // the game always starts in the morning
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    /// <summary>true = evening, false = day. Safe to call when there is no EveningMood in the scene.</summary>
    public static void Set(bool evening)
    {
        if (instance != null) instance.Apply(evening);
    }

    private void Apply(bool evening)
    {
        volume.weight = evening ? 1f : 0f;

        foreach (GameObject g in onlyInEvening)
            if (g != null) g.SetActive(evening);
    }
}
