using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Deck rules, the built-in decks, and the player's saved decks.
//
// A deck is a list of card codes: kind * 1000 + id, so monsters, Magic and
// Action cards (whose ids overlap) fit in one int list that can be sent over
// the network. Rules: 20-30 cards, at most 3 copies of a card, and only cards
// that can be drawn (Labyrinth cards come from treasure chests, never decks).
public static class Decks
{
    public const int MinSize = 20, MaxSize = 30, MaxCopies = 3;
    public const int MonsterKind = 0, MagicKind = 1, ActionKind = 2;

    public static int Code(int kind, int id) => kind * 1000 + id;
    public static int KindOf(int code) => code / 1000;
    public static int IdOf(int code) => code % 1000;
    static int M(int id) => Code(MonsterKind, id);
    static int S(int id) => Code(MagicKind, id);
    static int A(int id) => Code(ActionKind, id);

    // ---- built-in decks ----

    public const string StarterName = "Starter Deck";

    public static readonly int[] Starter =
    {
        M(7), M(7), M(9), M(9), M(18), M(18), M(22), M(22),          // Spider Snowman, Dominalien, Crystal Guardian, Pebbler
        M(10), M(12), M(19), M(26), M(51), M(52), M(24),             // Fiery Banana Warrior, Sharpchine, Azure Doodlebug, Heartstealer, Rattlesnake, Spooky Man, Yeti
        S(1), S(2), S(3), S(4), S(7), S(9), S(10),                   // Mooyan Curry, Pot of Greed, Se Mastigwnw, Target Practice, Divine Sword, Exhaust, Teleport
        A(4), A(5), A(2),                                            // Last Stand Barrier, Intercept, Phantom Binding
    };

    // The CPU's deck: machines and guardians.
    public static readonly int[] RoboGuardian =
    {
        M(38), M(38), M(38), M(28), M(28), M(28), M(12), M(12),      // Robo-Guardian, Wind Turbchine, Sharpchine
        M(39), M(39), M(18), M(18), M(41), M(57), M(56),             // Picsie, Crystal Guardian, Zuli, Snalien, Aetherwing Butterfly
        S(7), S(8), S(11), S(4), S(20), S(21), S(17),                // Divine Sword, Blastigator, Crystaline Enhancement, Target Practice, Weighted Shackles, Fatal Square, Sprint Boost
        A(5), A(4), A(3),                                            // Intercept, Last Stand Barrier, Honey Snare
    };

    // ---- card data ----

    static void EnsureLoaded()
    {
        CardDataBase.Load();
        MagicDataBase.Load();
        ActionDataBase.Load();
    }

    public static bool IsDeckable(int code)
    {
        EnsureLoaded();
        int id = IdOf(code);
        if (id <= 0) return false;
        switch (KindOf(code))
        {
            case MonsterKind: { Card c = CardDataBase.GetCard(id); return c != null && c.type != Type.Labyrinth; }
            case MagicKind: { Magic m = PlayerManager.MagicData(id); return m != null && m.magicType != MagicType.Labyrinth; }
            case ActionKind: return ActionData(id) != null;
        }
        return false;
    }

    // Every card a deck may contain, monsters first, then Magic, then Action.
    public static List<int> AllDeckable()
    {
        EnsureLoaded();
        var result = new List<int>();
        var seen = new HashSet<int>();
        foreach (Card c in CardDataBase.cardList) { int code = M(c.id); if (seen.Add(code) && IsDeckable(code)) result.Add(code); }
        foreach (Magic m in MagicDataBase.magicList) { int code = S(m.id); if (seen.Add(code) && IsDeckable(code)) result.Add(code); }
        foreach (Action a in ActionDataBase.actionList) { int code = A(a.id); if (seen.Add(code) && IsDeckable(code)) result.Add(code); }
        return result;
    }

    public static Action ActionData(int id)
    {
        foreach (Action a in ActionDataBase.actionList) if (a.id == id) return a;
        return null;
    }

    public static string NameOf(int code)
    {
        EnsureLoaded();
        int id = IdOf(code);
        switch (KindOf(code))
        {
            case MonsterKind: { Card c = CardDataBase.GetCard(id); return c != null ? c.cardName : "?"; }
            case MagicKind: { Magic m = PlayerManager.MagicData(id); return m != null ? m.cardName : "?"; }
            default: { Action a = ActionData(id); return a != null ? a.cardName : "?"; }
        }
    }

    public static Sprite ArtOf(int code)
    {
        EnsureLoaded();
        int id = IdOf(code);
        switch (KindOf(code))
        {
            case MonsterKind: { Card c = CardDataBase.GetCard(id); return c != null ? c.thisImage : null; }
            case MagicKind: { Magic m = PlayerManager.MagicData(id); return m != null ? m.thisImage : null; }
            default: { Action a = ActionData(id); return a != null ? a.thisImage : null; }
        }
    }

    // ---- rules ----

    // Why this deck can't be played, or null if it's legal.
    public static string Problem(IList<int> deck)
    {
        if (deck == null || deck.Count < MinSize) return "A deck needs at least " + MinSize + " cards.";
        if (deck.Count > MaxSize) return "A deck can have at most " + MaxSize + " cards.";
        var copies = new Dictionary<int, int>();
        foreach (int code in deck)
        {
            if (!IsDeckable(code)) return "A card in this deck can't be used in decks.";
            copies.TryGetValue(code, out int n);
            if (n + 1 > MaxCopies) return "At most " + MaxCopies + " copies of " + NameOf(code) + ".";
            copies[code] = n + 1;
        }
        return null;
    }

    public static int CopiesOf(IList<int> deck, int code)
    {
        int n = 0;
        foreach (int c in deck) if (c == code) n++;
        return n;
    }

    // ---- saved decks (decks.json in the game's save folder) ----

    [Serializable] public class SavedDeck { public string name; public List<int> cards = new List<int>(); }
    [Serializable] class SaveFile { public List<SavedDeck> decks = new List<SavedDeck>(); public string active = StarterName; }

    static SaveFile save;
    static string SavePath => Path.Combine(Application.persistentDataPath, "decks.json");

    static SaveFile Data
    {
        get
        {
            if (save != null) return save;
            try { save = File.Exists(SavePath) ? JsonUtility.FromJson<SaveFile>(File.ReadAllText(SavePath)) : null; }
            catch (Exception e) { Debug.LogWarning("Couldn't read decks.json: " + e.Message); }
            if (save == null) save = new SaveFile();
            if (save.decks == null) save.decks = new List<SavedDeck>();
            return save;
        }
    }

    public static List<SavedDeck> SavedDecks => Data.decks;

    public static void Store(SavedDeck deck)
    {
        if (!Data.decks.Contains(deck)) Data.decks.Add(deck);
        WriteSave();
    }

    public static void Remove(SavedDeck deck)
    {
        Data.decks.Remove(deck);
        if (Data.active == deck.name) Data.active = StarterName;
        WriteSave();
    }

    public static string ActiveName
    {
        get => Data.active;
        set { Data.active = value; WriteSave(); }
    }

    // The deck to play with: the chosen saved deck if it's legal, otherwise the starter deck.
    public static int[] ActiveDeck()
    {
        foreach (SavedDeck d in Data.decks)
            if (d.name == Data.active && Problem(d.cards) == null) return d.cards.ToArray();
        return Starter;
    }

    static void WriteSave()
    {
        try { File.WriteAllText(SavePath, JsonUtility.ToJson(Data, true)); }
        catch (Exception e) { Debug.LogWarning("Couldn't save decks.json: " + e.Message); }
    }
}
