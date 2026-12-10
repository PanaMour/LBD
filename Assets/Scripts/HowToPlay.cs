using UnityEngine;
using UnityEngine.UI;

// "How to Play": a short paged guide to LBD, opened from the main menu.
// Back / Next (or the arrow keys) turn the pages; Close (or Esc) shuts it.
// Built entirely in code, in the menu's own cyan-on-black style.
public class HowToPlay : MonoBehaviour
{
    static readonly Color Cyan = new Color(0f, 0.85f, 0.92f);
    static readonly Color Gold = new Color(1f, 0.8f, 0.3f);

    static readonly string[][] Pages =
    {
        new[] { "The Goal",
            "Bring your opponent's <b>Life Points</b> from <b>4000</b> to <b>0</b>.\n\n" +
            "Your monsters fight inside a <b>labyrinth</b> between the two <b>Card Bases</b>: yours is the row of squares nearest to you, your opponent's is the far row.\n\n" +
            "Lead your monsters through the maze, beat the monsters in your way and strike your opponent's base." },

        new[] { "Your Turn",
            "<b>1. Draw</b> from your deck. On your first turn press <b>Draw Cards</b> for your opening hand of 5. After that you draw 1 card each turn. " +
            "If you have to draw from an <b>empty deck, you lose</b> (the count is next to your LP).\n\n" +
            "<b>2. Summon</b> one monster per turn: drag a monster card onto one of your monster zones, choose <b>Attack</b> or <b>Defense</b>, then pick a lit square in your Card Base.\n" +
            "Monsters with <b>5 or more stars</b> need a <b>tribute</b>: drag them onto one of your monsters already on the field, which is sent to the Graveyard to pay for them.\n\n" +
            "<b>3. Play cards, move and attack</b> (next pages), then press <b>End Turn</b>." },

        new[] { "Moving",
            "Click one of your monsters: the <color=#7CFC7C><b>green squares</b></color> show where it can go. A monster moves up to as many squares as it has <b>stars</b>.\n\n" +
            "• Each monster can <b>move once</b> and <b>attack once</b> per turn.\n" +
            "• <b>Walls</b> block the way (monsters with <b>Wallwalk</b> pass through them).\n" +
            "• Two monsters can't share a square, and you can't step into your opponent's Card Base.\n" +
            "• Monsters in <b>Defense</b> position stay where they are.\n\n" +
            "<b>Right-click</b> one of your monster cards to switch it between Attack and Defense, or to use its ability." },

        new[] { "Battles",
            "After moving, the monsters you can attack glow <color=#FF6B6B><b>red</b></color>. Click one to attack it.\n\n" +
            "<b>Against an Attack-position monster:</b> the higher ATK wins and the loser is destroyed. Its owner loses the difference in Life Points. A tie destroys both.\n\n" +
            "<b>Against a Defense-position monster:</b> if your ATK is higher than its DEF, it is destroyed (no damage, unless your monster has <b>Piercing</b>). If its DEF is higher, you lose the difference." },

        new[] { "Direct Attacks & Treasure",
            "<b>Direct attack:</b> a monster standing right in front of your opponent's Card Base, with no wall in between, can attack their Life Points directly for its full ATK.\n" +
            "But only while that base is <b>empty</b>: any monsters guarding it have to be beaten first.\n\n" +
            "<b>Treasure chests</b> appear in the labyrinth. Step on one to get a special <b>Labyrinth card</b>: a monster is summoned straight into your base. A new chest appears a few turns later." },

        new[] { "Magic & Action Cards",
            "<b>Magic cards</b> (green): drag one onto a spell zone to play it. If it needs a target, the valid ones light up: click one.\n" +
            "<b>Equip</b> cards are dragged straight onto a monster (its card or the monster on the board) and stay until it leaves the field.\n\n" +
            "<b>Action cards</b> (purple) are traps: set them face down in a spell zone. When something triggers one, for example an attack on your monster, you're asked whether to activate it. Your opponent waits while you decide.\n\n" +
            "When your opponent plays a Magic card, or anyone activates an Action card, it pops up big in the middle of the screen so you see exactly what happened." },

        new[] { "Controls & Tips",
            "• <b>Hover</b> over any card to see it bigger on the left. Hover a monster on the board to see its card.\n" +
            "• <b>Space</b> or the <b>mouse wheel</b> switches between the table view and the board view.\n" +
            "• <b>Right-click</b> cancels choosing a target.\n" +
            "• <b>M</b> (or the corner button) mutes the sound.\n\n" +
            "<b>New to LBD?</b> Pick <b>VS CPU</b> on the main menu and practise against the Robo-Guardian with the Starter Deck. " +
            "Then build your own 20-30 card deck (up to 3 copies of a card) in the <b>Deck Builder</b>, <b>Host</b> a duel and have a friend <b>Join</b> with your IP address." },
    };

    static HowToPlay open;

    Text title, body, pageLabel;
    Button backButton, nextButton;
    int page;

    public static void Open()
    {
        if (open != null) return;
        Canvas canvas = null;
        foreach (Canvas c in FindObjectsOfType<Canvas>())
            if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay && (canvas == null || c.sortingOrder >= canvas.sortingOrder)) canvas = c;
        if (canvas == null) return;

        Font font = AnyUIFont();

        // full-screen dimmer, which also blocks clicks on the menu behind it
        GameObject root = UI("HowToPlay", canvas.transform);
        root.transform.SetAsLastSibling();
        Stretch((RectTransform)root.transform);
        root.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.8f);
        open = root.AddComponent<HowToPlay>();

        GameObject panel = UI("Panel", root.transform);
        RectTransform pr = (RectTransform)panel.transform;
        pr.sizeDelta = new Vector2(1150f, 760f);
        panel.AddComponent<Image>().color = new Color(0.02f, 0.04f, 0.06f, 0.97f);
        Outline border = panel.AddComponent<Outline>();
        border.effectColor = Cyan;
        border.effectDistance = new Vector2(3f, -3f);

        open.title = NewText("Title", panel.transform, font, 54, Gold, TextAnchor.MiddleCenter);
        Place(open.title.rectTransform, new Vector2(0f, 320f), new Vector2(1050f, 80f));
        open.title.fontStyle = FontStyle.Bold;

        open.body = NewText("Body", panel.transform, font, 30, new Color(0.9f, 0.95f, 1f), TextAnchor.UpperLeft);
        Place(open.body.rectTransform, new Vector2(0f, -10f), new Vector2(1030f, 520f));
        open.body.supportRichText = true;
        open.body.horizontalOverflow = HorizontalWrapMode.Wrap;
        open.body.resizeTextForBestFit = true;
        open.body.resizeTextMinSize = 18;
        open.body.resizeTextMaxSize = 30;

        open.pageLabel = NewText("Page", panel.transform, font, 26, Cyan, TextAnchor.MiddleCenter);
        Place(open.pageLabel.rectTransform, new Vector2(0f, -320f), new Vector2(200f, 50f));

        open.backButton = NewButton("Back", panel.transform, font, new Vector2(-380f, -320f), () => open.Turn(-1));
        open.nextButton = NewButton("Next", panel.transform, font, new Vector2(380f, -320f), () => open.Turn(1));
        NewButton("Close", panel.transform, font, new Vector2(470f, 330f), Close, new Vector2(150f, 56f));

        open.Show(0);
    }

    public static void Close()
    {
        if (open != null) Destroy(open.gameObject);
        open = null;
    }

    void Turn(int delta) => Show(Mathf.Clamp(page + delta, 0, Pages.Length - 1));

    void Show(int index)
    {
        page = index;
        title.text = Pages[page][0];
        body.text = Pages[page][1];
        pageLabel.text = (page + 1) + " / " + Pages.Length;
        backButton.interactable = page > 0;
        nextButton.interactable = page < Pages.Length - 1;
        backButton.GetComponentInChildren<Text>().color = page > 0 ? Cyan : new Color(0.3f, 0.4f, 0.45f);
        nextButton.GetComponentInChildren<Text>().color = page < Pages.Length - 1 ? Cyan : new Color(0.3f, 0.4f, 0.45f);
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) Close();
        else if (Input.GetKeyDown(KeyCode.RightArrow)) Turn(1);
        else if (Input.GetKeyDown(KeyCode.LeftArrow)) Turn(-1);
    }

    // ---- small UI helpers ----

    static GameObject UI(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    static void Place(RectTransform rt, Vector2 pos, Vector2 size)
    {
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    static Text NewText(string name, Transform parent, Font font, int size, Color color, TextAnchor anchor)
    {
        Text t = UI(name, parent).AddComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.color = color;
        t.alignment = anchor;
        t.raycastTarget = false;
        return t;
    }

    static Button NewButton(string label, Transform parent, Font font, Vector2 pos, UnityEngine.Events.UnityAction onClick, Vector2? size = null)
    {
        GameObject go = UI(label + "Button", parent);
        Place((RectTransform)go.transform, pos, size ?? new Vector2(230f, 64f));
        go.AddComponent<Image>().color = Color.black;
        Outline o = go.AddComponent<Outline>();
        o.effectColor = Cyan;
        o.effectDistance = new Vector2(2f, -2f);
        Button b = go.AddComponent<Button>();
        b.transition = Selectable.Transition.None; // a greyed-out label shows a disabled button instead
        b.onClick.AddListener(onClick);
        Text t = NewText("Label", go.transform, font, 32, Cyan, TextAnchor.MiddleCenter);
        Stretch(t.rectTransform);
        t.text = label;
        return b;
    }

    static Font AnyUIFont()
    {
        foreach (Text t in FindObjectsOfType<Text>())
            if (t.font != null) return t.font;
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }
}
