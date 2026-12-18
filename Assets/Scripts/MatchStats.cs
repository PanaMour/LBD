using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Match-end screen: when the duel ends, the board dims, the result moves up
// and a "You vs Opponent" table shows how the match went. Rematch / Main Menu
// stay where they are (below the table).
//
// Every number is counted on this screen from what it shows (both players see
// the same events), so it works the same for the host, the joining player and
// against the CPU. A new match loads a fresh scene, which starts fresh stats.
public class MatchStats : MonoBehaviour
{
    static readonly Color Cyan = new Color(0f, 0.85f, 0.92f);
    static readonly Color Gold = new Color(1f, 0.8f, 0.3f);
    static readonly Color Dim = new Color(0.8f, 0.88f, 0.92f);

    static MatchStats current;

    class Side
    {
        public int damage, summons, magic, action, lost;
    }

    readonly Side me = new Side(), them = new Side();
    readonly HashSet<int> monstersOnField = new HashSet<int>();
    int turns;
    float startTime = -1f, endTime = -1f;
    float lastMyLP = -1f, lastTheirLP = -1f;
    bool ignoreMyDrop, ignoreTheirDrop; // the LP drop that follows a deck-out isn't damage
    string reason;

    GameObject screen;

    // Called once per screen (PlayerManager.Start).
    public static void Ensure()
    {
        if (current != null) return;
        current = new GameObject("MatchStats").AddComponent<MatchStats>();
    }

    void OnDestroy()
    {
        if (current == this) current = null;
    }

    // ---- Hooks (called on every screen) ----

    public static void TurnStarted()
    {
        if (current == null || GameManager.IsGameOver) return;
        current.turns++;
        if (current.startTime < 0f) current.startTime = Time.time;
    }

    // A card went onto the field. mine = it belongs to this screen's player.
    public static void CardPlayed(GameObject card, bool mine)
    {
        if (current == null || card == null || GameManager.IsGameOver) return;
        Side s = mine ? current.me : current.them;
        if (card.GetComponent<ThisCard>() != null)
        {
            if (current.monstersOnField.Add(card.GetInstanceID())) s.summons++;
        }
        else if (card.GetComponent<ThisMagic>() != null) s.magic++;
        else if (card.GetComponent<ThisAction>() != null) s.action++;
    }

    // A card went to a Graveyard. Only monsters that were on the field count
    // (a monster discarded from the hand was never "lost").
    public static void CardToGraveyard(GameObject card, bool mine)
    {
        if (current == null || card == null || card.GetComponent<ThisCard>() == null) return;
        if (current.monstersOnField.Remove(card.GetInstanceID()))
            (mine ? current.me : current.them).lost++;
    }

    public static void DeckOut(bool mine)
    {
        if (current == null) return;
        if (mine) current.ignoreMyDrop = true; else current.ignoreTheirDrop = true;
        current.reason = mine ? "You ran out of cards" : "Opponent ran out of cards";
    }

    // ---- Tracking ----

    void Update()
    {
        TrackLP(PlayerLP.staticLP, ref lastMyLP, ref ignoreMyDrop, them);       // my LP lost = their damage
        TrackLP(OpponentLP.staticLP, ref lastTheirLP, ref ignoreTheirDrop, me); // their LP lost = my damage

        bool over = GameManager.IsGameOver;
        if (over && screen == null)
        {
            endTime = Time.time;
            Build();
        }
        else if (!over && screen != null)
        {
            Destroy(screen);
            screen = null;
        }
    }

    void TrackLP(float lp, ref float last, ref bool ignoreDrop, Side dealer)
    {
        if (last >= 0f && lp < last)
        {
            if (ignoreDrop) ignoreDrop = false;
            else if (!GameManager.IsGameOver || lp <= 0f) dealer.damage += Mathf.RoundToInt(last - Mathf.Max(lp, 0f));
        }
        last = lp;
    }

    // ---- The screen ----

    void Build()
    {
        EndGame endGame = FindObjectOfType<EndGame>();
        GameObject main = GameObject.Find("Main Canvas");
        if (main == null) return;
        Font font = endGame != null && endGame.victoryText != null ? endGame.victoryText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        screen = new GameObject("MatchEndScreen", typeof(RectTransform));
        RectTransform root = (RectTransform)screen.transform;
        root.SetParent(main.transform, false);
        Stretch(root);

        // Over the whole board and UI; only the result, Rematch / Main Menu
        // and the mute button stay in front of it.
        root.SetAsLastSibling();
        if (endGame != null && endGame.textObject != null) endGame.textObject.transform.SetAsLastSibling();
        foreach (string name in new[] { "PlayAgainButton", "MainMenuButton", "MuteButton" })
        {
            GameObject go = GameObject.Find(name);
            if (go != null && go.transform.parent == main.transform) go.transform.SetAsLastSibling();
        }

        Image dim = screen.AddComponent<Image>();
        dim.color = new Color(0f, 0.02f, 0.05f, 0.88f); // also stops clicks reaching the board

        // The big result moves up to make room for the table.
        if (endGame != null && endGame.victoryText != null)
        {
            Text v = endGame.victoryText;
            RectTransform vr = v.GetComponent<RectTransform>();
            vr.anchoredPosition = new Vector2(0f, 400f);
            vr.sizeDelta = new Vector2(1920f, 220f);
            v.fontSize = 160;
            v.alignment = TextAnchor.MiddleCenter;
            bool iLost = PlayerLP.staticLP <= 0, theyLost = OpponentLP.staticLP <= 0;
            v.color = iLost && theyLost ? Cyan : theyLost ? Gold : new Color(1f, 0.45f, 0.4f);
            if (v.GetComponent<Outline>() == null)
            {
                Outline o = v.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(0f, 0f, 0f, 0.9f);
                o.effectDistance = new Vector2(4f, -4f);
            }
        }

        // Table panel.
        RectTransform panel = Box(root, "StatsPanel", new Vector2(0f, 70f), new Vector2(820f, 420f), new Color(0.02f, 0.1f, 0.14f, 0.95f));
        Outline border = panel.gameObject.AddComponent<Outline>();
        border.effectColor = new Color(Cyan.r, Cyan.g, Cyan.b, 0.8f);
        border.effectDistance = new Vector2(3f, -3f);

        float seconds = Mathf.Max(0f, (startTime >= 0f ? endTime - startTime : 0f));
        string summary = "Turns: " + turns + "     Time: " + (int)(seconds / 60f) + ":" + ((int)seconds % 60).ToString("00");
        if (!string.IsNullOrEmpty(reason)) summary = reason + "     " + summary;
        Label(panel, summary, font, 30, Dim, new Vector2(0f, 170f), new Vector2(780f, 50f), TextAnchor.MiddleCenter, FontStyle.Normal);

        float y = 110f;
        Row(panel, font, "", "YOU", "OPPONENT", y, Cyan, true); y -= 58f;
        Row(panel, font, "Damage dealt", me.damage.ToString(), them.damage.ToString(), y, Color.white, false); y -= 52f;
        Row(panel, font, "Monsters summoned", me.summons.ToString(), them.summons.ToString(), y, Color.white, false); y -= 52f;
        Row(panel, font, "Magic cards played", me.magic.ToString(), them.magic.ToString(), y, Color.white, false); y -= 52f;
        Row(panel, font, "Action cards played", me.action.ToString(), them.action.ToString(), y, Color.white, false); y -= 52f;
        Row(panel, font, "Monsters lost", me.lost.ToString(), them.lost.ToString(), y, Color.white, false);
    }

    void Row(RectTransform panel, Font font, string name, string mine, string theirs, float y, Color color, bool header)
    {
        int size = header ? 30 : 32;
        FontStyle style = header ? FontStyle.Bold : FontStyle.Normal;
        Label(panel, name, font, size, header ? color : Dim, new Vector2(-170f, y), new Vector2(380f, 50f), TextAnchor.MiddleLeft, style);
        Label(panel, mine, font, size, header ? color : Gold, new Vector2(120f, y), new Vector2(170f, 50f), TextAnchor.MiddleCenter, FontStyle.Bold);
        Label(panel, theirs, font, size, header ? color : Color.white, new Vector2(300f, y), new Vector2(190f, 50f), TextAnchor.MiddleCenter, FontStyle.Bold);
    }

    static RectTransform Box(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        go.AddComponent<Image>().color = color;
        return rt;
    }

    static void Label(Transform parent, string text, Font font, int size, Color color, Vector2 pos, Vector2 box, TextAnchor align, FontStyle style)
    {
        GameObject go = new GameObject("Label", typeof(RectTransform));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = box;
        Text t = go.AddComponent<Text>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = style;
        t.color = color;
        t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.raycastTarget = false;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
}
