using Mirror;
using UnityEngine;
using UnityEngine.UI;

// "Deck: N" next to each player's LP icon: how many cards are left to draw.
// Running out means losing the duel the next time you have to draw.
public class DeckCounter : MonoBehaviour
{
    static readonly Color Normal = new Color(0.85f, 0.95f, 1f);
    static readonly Color Low = new Color(1f, 0.45f, 0.4f);
    const int LowAt = 5;

    Text mine, theirs;

    // Called once per screen (PlayerManager.Start).
    public static void Ensure()
    {
        if (FindObjectOfType<DeckCounter>() != null) return;
        GameObject playerLP = GameObject.Find("PlayerLP"), opponentLP = GameObject.Find("OpponentLP");
        if (playerLP == null || opponentLP == null) return;
        DeckCounter dc = new GameObject("DeckCounter").AddComponent<DeckCounter>();
        dc.mine = MakeLabel(playerLP.transform, new Vector2(1f, 0.5f), new Vector2(0f, 0.5f), new Vector2(12f, 0f), TextAnchor.MiddleLeft);
        dc.theirs = MakeLabel(opponentLP.transform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-12f, 0f), TextAnchor.MiddleRight);
    }

    // A label just outside the LP icon (to its right for yours, its left for theirs).
    static Text MakeLabel(Transform lpRoot, Vector2 anchor, Vector2 pivot, Vector2 offset, TextAnchor align)
    {
        Transform icon = lpRoot.childCount > 0 ? lpRoot.GetChild(0) : lpRoot; // the LP circle
        GameObject go = new GameObject("DeckCount", typeof(RectTransform));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(icon, false);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = offset;
        rt.sizeDelta = new Vector2(170f, 40f);
        Text t = go.AddComponent<Text>();
        t.font = AnyUIFont();
        t.fontSize = 28;
        t.fontStyle = FontStyle.Bold;
        t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.raycastTarget = false;
        Outline o = go.AddComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 0.9f);
        o.effectDistance = new Vector2(2f, -2f);
        return t;
    }

    void Update()
    {
        PlayerManager me = null, other = null;
        foreach (PlayerManager p in FindObjectsOfType<PlayerManager>())
        {
            if (p.isLocalPlayer) me = p; else other = p;
        }
        Show(mine, me);
        Show(theirs, other);
    }

    static void Show(Text label, PlayerManager p)
    {
        if (label == null) return;
        bool known = p != null && p.deckCount >= 0;
        label.enabled = known;
        if (!known) return;
        label.text = "Deck: " + p.deckCount;
        label.color = p.deckCount <= LowAt ? Low : Normal;
    }

    static Font AnyUIFont()
    {
        foreach (Text t in FindObjectsOfType<Text>())
            if (t.font != null) return t.font;
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }
}
