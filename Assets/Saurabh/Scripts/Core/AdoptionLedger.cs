using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Remembers today's adoptions and turns them into tomorrow's morning news.
/// "static" means there is only one, and nothing has to be added to the scene.
/// </summary>
public static class AdoptionLedger
{
    private enum Outcome { Good, Okay, Bad }

    // A "struct" is a small bundle of values: here, one line of news and how it went
    private struct Entry
    {
        public Outcome outcome;
        public string line;
        public int gift;        // thank-you money, 0 unless the match went well
    }

    private const int SafeDays = 2;   // no bad news on days 1 and 2, while the player is learning
    private const int MaxLines = 3;   // so the card never overflows
    private static readonly List<Entry> entries = new List<Entry>();

    // {0} becomes the cat's name, {1} becomes the adopter's name
    private static readonly string[] goodLines =
    {
        "{0} has claimed the sunniest spot in the new home. Loud purring reported to {1}.",
        "{0} fits right in, according to {1}.",
        "{0} waits by the door for {1} every evening.",
    };

    private static readonly string[] okayLines =
    {
        "{0} prefers the empty box to every toy from {1}.",
        "Who adopted who? {1} can't tell. {0} can.",
        "Polite beginnings for {0} and {1}. Nobody is rushing.",
    };

    public static void Clear() => entries.Clear();

    // The desk calls this when an adoption goes through
    public static void Record(BaseCat cat, AdopterData card, int gift, int day)
    {
        if (cat == null || card == null) return;

        Outcome outcome = Judge(cat, card);
        if (outcome == Outcome.Bad && day <= SafeDays) outcome = Outcome.Okay;
        string name = cat.DisplayName;
        string line;

        if (outcome == Outcome.Bad)
            line = $"<color=#C4503C><b>{name}</b></color> didn't settle with {card.displayName}. \"{card.badMatchLine}\"";
        else if (outcome == Outcome.Good)
            line = string.Format(Pick(goodLines), $"<color=#2F8570><b>{name}</b></color>", card.displayName);
        else
            line = string.Format(Pick(okayLines), $"<b>{name}</b>", card.displayName);

        // The reason, under the story: what the customer's tag meant ("neither trait" has no lesson)
        if (outcome == Outcome.Bad)
            line += Why(card.lifeTag, "\u00D7", card.cantHandle);
        else if (outcome == Outcome.Good)
            line += Why(card.wishTag, "+", card.loves);

        int earned = outcome == Outcome.Good ? gift : 0;   // only a good match sends the gift
        entries.Add(new Entry { outcome = outcome, line = line, gift = earned });
    }

    // Builds the two tags, for example:  [their tag] x [cat trait]
    private static string Why(string customerTag, string sign, TraitData trait)
    {
        if (trait == null || string.IsNullOrEmpty(customerTag)) return "";
        return $"\n<size=85%>{Tag(customerTag, Color.gray)}  <b>{sign}</b>  {Tag(trait.traitName, trait.color)}</size>";
    }

    // <mark> is TextMeshPro's highlighter pen. The last two digits (55) make it see-through,
    // so the words stay readable. \u00A0 is a space that never breaks onto a new line.
    private static string Tag(string text, Color color)
    {
        string words = text.Replace(' ', '\u00A0');
        return $"<mark=#{ColorUtility.ToHtmlStringRGB(color)}55>\u00A0{words}\u00A0</mark>";
    }

    // The cat's REAL traits count, even the ones the player hasn't discovered yet
    private static Outcome Judge(BaseCat cat, AdopterData card)
    {
        bool loved = Has(cat, card.loves);
        bool clash = Has(cat, card.cantHandle);

        if (loved && !clash) return Outcome.Good;
        if (clash && !loved) return Outcome.Bad;
        if (!loved && !clash) return Outcome.Okay;

        // Half right (both traits): care decides
        CareTier tier = CareRules.TierOf(cat.TotalCare);
        if (tier == CareTier.Purrfect) return Outcome.Good;
        if (tier == CareTier.WellCared && Random.value < 0.5f) return Outcome.Good;
        return Outcome.Bad;
    }

    private static bool Has(BaseCat cat, TraitData trait)
    {
        foreach (TraitData own in cat.Traits)
            if (own == trait && trait != null) return true;
        return false;
    }

    private static string Pick(string[] lines) => lines[Random.Range(0, lines.Length)];

    // Returns the morning's news ("" if there is none) and empties the list.
    // "out" hands back extra answers: all the thank-you gifts, and how the Happy Homes score changes.
    public static string TakeNews(out int gifts, out int homes)
    {
        gifts = 0;
        homes = 0;
        foreach (Entry e in entries)    // every adoption counts, even if its story doesn't fit
        {
            gifts += e.gift;
            if (e.outcome == Outcome.Good) homes++;
            if (e.outcome == Outcome.Bad) homes--;
        }

        List<string> lines = new List<string>();

        // At most ONE sad story a morning, and it goes first
        foreach (Entry e in entries)
            if (e.outcome == Outcome.Bad) { lines.Add(e.line); break; }

        // Then the happy ones, each showing the gift that deal earned
        int hiddenGifts = 0;   // gifts whose story didn't fit on the card
        foreach (Entry e in entries)
        {
            if (e.outcome != Outcome.Good) continue;

            if (lines.Count < MaxLines)
                lines.Add(e.gift > 0 ? $"{e.line}\n<color=#2F8570><b>Thank-you gift: +{e.gift} GP</b></color>" : e.line);
            else
                hiddenGifts += e.gift;
        }

        // Light stories fill whatever room is left
        foreach (Entry e in entries)
            if (e.outcome == Outcome.Okay && lines.Count < MaxLines) lines.Add(e.line);

        entries.Clear();
        if (hiddenGifts > 0) lines.Add($"<color=#2F8570><b>More happy homes sent: +{hiddenGifts} GP</b></color>");
        return string.Join("\n\n", lines);
    }
}