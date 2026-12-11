using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// On the main menu, under the buttons: which deck you'll play with,
//   <  Deck: Starter Deck · 25 cards  >
// The arrows cycle through your playable decks (the Starter Deck and every
// legal saved deck); clicking the name opens the Deck Builder. What's shown
// is exactly what Host / Join / VS CPU will use.
public class DeckPicker : MonoBehaviour
{
    static readonly Color Cyan = new Color(0f, 0.85f, 0.92f);
    static readonly Color Warn = new Color(1f, 0.75f, 0.35f);

    Text label;

    public static void Create()
    {
        if (FindObjectOfType<DeckPicker>() != null) return;
        Canvas canvas = null;
        foreach (Canvas c in FindObjectsOfType<Canvas>())
            if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay) { canvas = c; break; }
        if (canvas == null) return;

        GameObject root = UI("DeckPicker", canvas.transform);
        RectTransform rt = (RectTransform)root.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f); // bottom centre
        rt.anchoredPosition = new Vector2(0f, 40f);
        rt.sizeDelta = new Vector2(900f, 64f);
        DeckPicker picker = root.AddComponent<DeckPicker>();
        Font font = AnyUIFont();

        picker.Arrow("<", root.transform, font, new Vector2(-420f, 0f), () => picker.Cycle(-1));
        picker.Arrow(">", root.transform, font, new Vector2(420f, 0f), () => picker.Cycle(1));

        GameObject nameObj = UI("DeckName", root.transform);
        RectTransform nr = (RectTransform)nameObj.transform;
        nr.sizeDelta = new Vector2(740f, 64f);
        nameObj.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);
        Button open = nameObj.AddComponent<Button>();
        open.transition = Selectable.Transition.None;
        open.onClick.AddListener(DeckBuilder.Open); // opens on the deck in use
        picker.label = Label(nameObj.transform, font, 34, Cyan);

        DeckBuilder.Closed += picker.Refresh;
        picker.Refresh();
    }

    void OnDestroy()
    {
        DeckBuilder.Closed -= Refresh;
    }

    // The decks you can actually play with: the Starter Deck, then each legal saved deck.
    static List<string> PlayableDecks()
    {
        var names = new List<string> { Decks.StarterName };
        foreach (Decks.SavedDeck d in Decks.SavedDecks)
            if (Decks.Problem(d.cards) == null) names.Add(d.name);
        return names;
    }

    void Cycle(int delta)
    {
        List<string> names = PlayableDecks();
        int i = Mathf.Max(0, names.IndexOf(Decks.ActiveName));
        Decks.ActiveName = names[((i + delta) % names.Count + names.Count) % names.Count];
        Refresh();
    }

    void Refresh()
    {
        if (label == null) return;
        string chosen = Decks.ActiveName;
        int size = Decks.ActiveDeck().Length;
        bool playable = PlayableDecks().Contains(chosen);
        if (playable)
        {
            label.text = "Deck: <b>" + chosen + "</b>  •  " + size + " cards";
            label.color = Cyan;
        }
        else
        {
            // The chosen deck isn't legal yet (e.g. under 20 cards): matches use the Starter Deck.
            label.text = "Deck: <b>" + Decks.StarterName + "</b>  (your “" + chosen + "” isn't complete yet)";
            label.color = Warn;
        }
    }

    void Arrow(string text, Transform parent, Font font, Vector2 pos, UnityEngine.Events.UnityAction onClick)
    {
        GameObject go = UI("Arrow" + (text == "<" ? "Left" : "Right"), parent);
        RectTransform rt = (RectTransform)go.transform;
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(64f, 64f);
        go.AddComponent<Image>().color = Color.black;
        Outline o = go.AddComponent<Outline>();
        o.effectColor = Cyan;
        o.effectDistance = new Vector2(2f, -2f);
        Button b = go.AddComponent<Button>();
        b.transition = Selectable.Transition.None;
        b.onClick.AddListener(onClick);
        Label(go.transform, font, 34, Cyan).text = text;
    }

    static Text Label(Transform parent, Font font, int size, Color color)
    {
        GameObject go = UI("Label", parent);
        RectTransform rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        Text t = go.AddComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.supportRichText = true;
        t.raycastTarget = false;
        return t;
    }

    static GameObject UI(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    static Font AnyUIFont()
    {
        foreach (Text t in FindObjectsOfType<Text>())
            if (t.font != null) return t.font;
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }
}
