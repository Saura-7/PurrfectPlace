using TMPro;
using UnityEngine;

// A delivery box. It only knows WHAT is inside; opening and placing come on day 2.
public class DecorBox : MonoBehaviour
{
    [SerializeField] private TMP_Text label;   // optional: the item's name printed on the box

    public DecorSlot Item { get; private set; }   // the catalogue entry this box holds

    public void Fill(DecorSlot item)
    {
        Item = item;
        if (label != null) label.text = item.ItemName;
    }
}