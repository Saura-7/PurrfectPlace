using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Every cat name in the game lives here. Add or remove names freely.
/// "static" means there is nothing to put in the scene: other scripts just call NameList.Pick().
/// </summary>
public static class NameList
{
    // Short and warm, so they fit on the cat tag
    private static readonly string[] Names =
    {
        "Biscuit", "Mochi", "Pumpkin", "Noodle", "Pepper", "Clover", "Waffles", "Miso",
        "Toffee", "Pickles", "Juniper", "Nugget", "Sprout", "Marble", "Cocoa", "Tofu",
        "Bean", "Sushi", "Maple", "Pudding", "Ginger", "Olive", "Muffin", "Peanut",
        "Hazel", "Dumpling", "Cinnamon", "Pixel", "Socks", "Butter"
    };

    // A random name that no cat in the shop is using right now
    public static string Pick()
    {
        // A HashSet is a list with no repeats that is very quick to search
        HashSet<string> taken = new HashSet<string>();
        foreach (BaseCat cat in Object.FindObjectsByType<BaseCat>(FindObjectsSortMode.None))
            taken.Add(cat.CatName);

        List<string> free = new List<string>();
        foreach (string name in Names)
            if (!taken.Contains(name)) free.Add(name);

        // All 30 in use (very unlikely): allow a repeat rather than fail
        if (free.Count == 0) return Names[Random.Range(0, Names.Length)];
        return free[Random.Range(0, free.Count)];
    }
}
