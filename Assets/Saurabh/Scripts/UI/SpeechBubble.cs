using TMPro;
using UnityEngine;

/// <summary>
/// Controls the speech bubble that sits above a customer's head.
/// The bubble itself (canvas, background, text) is built in Unity inside the customer prefab.
/// This script only fills in the words, shows it, and hides it again.
/// Put it on the bubble's canvas object, and leave that object switched OFF.
/// </summary>
public class SpeechBubble : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI words;   // the text inside the bubble
    [SerializeField] private float seconds = 3.5f;    // how long it stays up

    private float timeLeft;

    public void Show(string line)
    {
        if (string.IsNullOrEmpty(line)) return;   // nothing to say

        words.text = line;
        timeLeft = seconds;
        gameObject.SetActive(true);
        Juice.PopIn(transform);                   // the same small pop the patience bar uses
    }

    // LateUpdate runs after everyone has moved. It only runs while the bubble is switched on.
    private void LateUpdate()
    {
        timeLeft -= Time.deltaTime;               // 0 while paused, so the bubble waits too
        if (timeLeft <= 0f)
        {
            gameObject.SetActive(false);
            return;
        }

        // Turn to face the camera, so the text is never edge-on or mirrored
        if (Camera.main != null) transform.rotation = Camera.main.transform.rotation;
    }
}