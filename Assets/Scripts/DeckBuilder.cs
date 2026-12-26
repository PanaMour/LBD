using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// The Deck Builder, opened from the main menu. Left: every card a deck may
// hold (click to add a copy). Right: the deck being edited (click a row to
// take a copy out), its size and whether it's legal yet. Top: switch between
// decks, rename, New / Copy / Delete, and "Use This Deck" for matches.
// Saved decks change as you edit them; the Starter Deck is read-only (copy it
// to make your own). Rules live in Decks.
public class DeckBuilder : MonoBehaviour
{
    static readonly Color Cyan = new Color(0f, 0.85f, 0.92f);
    static readonly Color Gold = new Color(1f, 0.8f, 0.3f);
    static readonly Color Dim = new Color(0.45f, 0.55f, 0.6f);
    static readonly Color Bad = new Color(1f, 0.45f, 0.4f);
    static readonly Color Good = new Color(0.45f, 1f, 0.55f);
    static readonly Color[] KindColor = { new Color(0.85f, 0.55f, 0.15f), new Color(0.16f, 0.6f, 0.45f), new Color(0.68f, 0.24f, 0.58f) };
    static readonly string[] KindName = { "Monster", "Magic", "Action" };

    static DeckBuilder open;

    Font font;
    int filter = -1; // -1 all, else a Decks kind
    int deckIndex;   // 0 = Starter Deck, 1.. = saved decks
    List<int> pool;

    RectTransform gridContent, listContent;
    Text deckTitle, countText, statusText, detailText, activeText;
    InputField nameField;
    Image detailArt;
    Button[] filterButtons = new Button[4];
    readonly Dictionary<int, (Text badge, CanvasGroup group)> tiles = new Dictionary<int, (Text, CanvasGroup)>();

    bool IsStarter => deckIndex == 0;
    Decks.SavedDeck Current => IsStarter ? null : Decks.SavedDecks[deckIndex - 1];
    List<int> Cards => IsStarter ? new List<int>(Decks.Starter) : Current.cards;
    string CurrentName => IsStarter ? Decks.StarterName : Current.name;

    // ---- opening and closing ----

    public static void Open()
    {
        if (open != null) return;
        Canvas canvas = null;
        foreach (Canvas c in FindObjectsOfType<Canvas>())
            if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay && (canvas == null || c.sortingOrder >= canvas.sortingOrder)) canvas = c;
        if (canvas == null) return;

        GameObject root = UI("DeckBuilder", canvas.transform);
        root.transform.SetAsLastSibling();
        Stretch((RectTransform)root.transform);
        root.AddComponent<Image>().color = new Color(0.01f, 0.02f, 0.03f, 1f); // fully covers the menu
        open = root.AddComponent<DeckBuilder>();
        open.Build();
    }

    // Fired after the Deck Builder closes (the main menu's DeckPicker refreshes).
    public static event System.Action Closed;

    public static void Close()
    {
        if (open != null) Destroy(open.gameObject);
        open = null;
        Closed?.Invoke();
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape) && !(nameField != null && nameField.isFocused)) Close();
    }

    // ---- layout ----

    void Build()
    {
        font = AnyUIFont();
        pool = Decks.AllDeckable();
        string active = Decks.ActiveName;
        deckIndex = 0;
        for (int i = 0; i < Decks.SavedDecks.Count; i++) if (Decks.SavedDecks[i].name == active) deckIndex = i + 1;

        Text title = NewText("Title", transform, 48, Gold, TextAnchor.MiddleLeft, "DECK BUILDER");
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(40f, -20f), new Vector2(500f, 60f), new Vector2(0f, 1f));
        title.fontStyle = FontStyle.Bold;
        Button close = NewButton("Close", transform, () => Close(), 28);
        Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(-30f, -22f), new Vector2(150f, 56f), new Vector2(1f, 1f));

        // deck selector: < name > [name box] New Copy Delete | Use This Deck
        Button prev = NewButton("<", transform, () => SwitchDeck(-1), 30);
        Place((RectTransform)prev.transform, new Vector2(0f, 1f), new Vector2(40f, -100f), new Vector2(60f, 56f), new Vector2(0f, 1f));
        deckTitle = NewText("DeckName", transform, 32, Color.white, TextAnchor.MiddleCenter, "");
        Place(deckTitle.rectTransform, new Vector2(0f, 1f), new Vector2(110f, -100f), new Vector2(420f, 56f), new Vector2(0f, 1f));
        Button next = NewButton(">", transform, () => SwitchDeck(1), 30);
        Place((RectTransform)next.transform, new Vector2(0f, 1f), new Vector2(540f, -100f), new Vector2(60f, 56f), new Vector2(0f, 1f));

        nameField = NewInputField(transform);
        Place((RectTransform)nameField.transform, new Vector2(0f, 1f), new Vector2(630f, -100f), new Vector2(360f, 56f), new Vector2(0f, 1f));
        nameField.onEndEdit.AddListener(Rename);

        float x = 1010f;
        foreach (var (label, action) in new (string, UnityEngine.Events.UnityAction)[] { ("New", NewDeck), ("Copy", CopyDeck), ("Delete", DeleteDeck) })
        {
            Button b = NewButton(label, transform, action, 26);
            Place((RectTransform)b.transform, new Vector2(0f, 1f), new Vector2(x, -100f), new Vector2(130f, 56f), new Vector2(0f, 1f));
            x += 145f;
        }
        Button use = NewButton("Use This Deck", transform, UseDeck, 26);
        Place((RectTransform)use.transform, new Vector2(1f, 1f), new Vector2(-30f, -100f), new Vector2(260f, 56f), new Vector2(1f, 1f));
        activeText = NewText("Active", transform, 22, Good, TextAnchor.MiddleRight, "");
        Place(activeText.rectTransform, new Vector2(1f, 1f), new Vector2(-30f, -160f), new Vector2(500f, 30f), new Vector2(1f, 1f));

        // filters
        string[] filters = { "All", "Monsters", "Magic", "Action" };
        for (int i = 0; i < 4; i++)
        {
            int f = i - 1;
            filterButtons[i] = NewButton(filters[i], transform, () => SetFilter(f), 24);
            Place((RectTransform)filterButtons[i].transform, new Vector2(0f, 1f), new Vector2(40f + i * 165f, -185f), new Vector2(150f, 46f), new Vector2(0f, 1f));
        }

        // share codes, after the filters
        Button share = NewButton("Share Code", transform, ShareDeck, 24);
        Place((RectTransform)share.transform, new Vector2(0f, 1f), new Vector2(720f, -185f), new Vector2(190f, 46f), new Vector2(0f, 1f));
        Button paste = NewButton("Paste Code", transform, PasteDeck, 24);
        Place((RectTransform)paste.transform, new Vector2(0f, 1f), new Vector2(925f, -185f), new Vector2(190f, 46f), new Vector2(0f, 1f));

        // card browser (left) and deck list (right)
        // card browser: fills everything left of the deck column, below the filters
        gridContent = NewScroll("Cards", new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(40f, 30f), new Vector2(-690f, -250f), true);
        // deck list: the right column, between the counter (top) and the card details (bottom)
        listContent = NewScroll("DeckList", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-650f, 290f), new Vector2(-30f, -300f), false);

        countText = NewText("Count", transform, 24, Color.white, TextAnchor.MiddleLeft, "");
        Place(countText.rectTransform, new Vector2(1f, 1f), new Vector2(-650f, -195f), new Vector2(620f, 40f), new Vector2(0f, 1f));
        statusText = NewText("Status", transform, 22, Dim, TextAnchor.UpperLeft, "");
        Place(statusText.rectTransform, new Vector2(1f, 1f), new Vector2(-650f, -235f), new Vector2(620f, 60f), new Vector2(0f, 1f));
        statusText.horizontalOverflow = HorizontalWrapMode.Wrap;

        // card details (bottom right)
        GameObject detail = UI("Detail", transform);
        Place((RectTransform)detail.transform, new Vector2(1f, 0f), new Vector2(-30f, 30f), new Vector2(620f, 240f), new Vector2(1f, 0f));
        detail.AddComponent<Image>().color = new Color(0.04f, 0.07f, 0.1f, 1f);
        detailArt = UI("Art", detail.transform).AddComponent<Image>();
        Place(detailArt.rectTransform, new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(200f, 220f), new Vector2(0f, 0.5f));
        detailArt.preserveAspect = true;
        detailArt.enabled = false;
        detailText = NewText("Text", detail.transform, 20, new Color(0.9f, 0.95f, 1f), TextAnchor.UpperLeft, "Hover over a card to see it here.");
        Place(detailText.rectTransform, new Vector2(0f, 0.5f), new Vector2(225f, 0f), new Vector2(380f, 220f), new Vector2(0f, 0.5f));
        detailText.horizontalOverflow = HorizontalWrapMode.Wrap;
        detailText.supportRichText = true;
        detailText.resizeTextForBestFit = true;
        detailText.resizeTextMinSize = 12;
        detailText.resizeTextMaxSize = 20;

        BuildGrid();
        Refresh();
    }

    // A scrolling area stretched between its anchors, inset by the offsets.
    RectTransform NewScroll(string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, bool grid)
    {
        GameObject view = UI(name, transform);
        RectTransform vr = (RectTransform)view.transform;
        vr.anchorMin = anchorMin; vr.anchorMax = anchorMax;
        vr.offsetMin = offsetMin;
        vr.offsetMax = offsetMax;
        view.AddComponent<Image>().color = new Color(0.03f, 0.05f, 0.07f, 1f);
        view.AddComponent<RectMask2D>();
        ScrollRect sr = view.AddComponent<ScrollRect>();
        sr.horizontal = false;
        sr.scrollSensitivity = 40f;
        sr.movementType = ScrollRect.MovementType.Clamped;

        GameObject content = UI("Content", view.transform);
        RectTransform cr = (RectTransform)content.transform;
        cr.anchorMin = new Vector2(0f, 1f); cr.anchorMax = new Vector2(1f, 1f);
        cr.pivot = new Vector2(0.5f, 1f);
        cr.sizeDelta = Vector2.zero;
        if (grid)
        {
            GridLayoutGroup g = content.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(150f, 220f);
            g.spacing = new Vector2(14f, 14f);
            g.padding = new RectOffset(16, 16, 16, 16);
        }
        else
        {
            VerticalLayoutGroup v = content.AddComponent<VerticalLayoutGroup>();
            v.spacing = 4f;
            v.padding = new RectOffset(10, 10, 10, 10);
            v.childForceExpandHeight = false;
            v.childControlHeight = true;
            v.childControlWidth = true;
        }
        content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        sr.content = cr;
        sr.viewport = vr;
        return cr;
    }

    // ---- the card browser ----

    void BuildGrid()
    {
        foreach (int code in pool)
        {
            int c = code;
            GameObject tile = UI("Card_" + code, gridContent);
            tile.AddComponent<Image>().color = KindColor[Decks.KindOf(code)];
            CanvasGroup group = tile.AddComponent<CanvasGroup>();
            Button b = tile.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => AddCard(c));
            Hover(tile, () => ShowDetail(c));

            Image art = UI("Art", tile.transform).AddComponent<Image>();
            Place(art.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(138f, 150f), new Vector2(0.5f, 1f));
            art.sprite = Decks.ArtOf(code);
            art.preserveAspect = true;
            art.raycastTarget = false;

            Text name = NewText("Name", tile.transform, 16, Color.white, TextAnchor.MiddleCenter, Decks.NameOf(code));
            Place(name.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 6f), new Vector2(142f, 56f), new Vector2(0.5f, 0f));
            name.horizontalOverflow = HorizontalWrapMode.Wrap;
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 10;
            name.resizeTextMaxSize = 16;

            // copies-in-deck badge on a dark backing, readable over any art
            GameObject badgeBack = UI("CopiesBack", tile.transform);
            Place((RectTransform)badgeBack.transform, new Vector2(1f, 1f), new Vector2(-4f, -4f), new Vector2(48f, 34f), new Vector2(1f, 1f));
            Image back = badgeBack.AddComponent<Image>();
            back.color = new Color(0f, 0f, 0f, 0.8f);
            back.raycastTarget = false;
            Text badge = NewText("Copies", badgeBack.transform, 22, Gold, TextAnchor.MiddleCenter, "");
            Stretch(badge.rectTransform);
            badge.fontStyle = FontStyle.Bold;

            tiles[code] = (badge, group);
        }
    }

    void SetFilter(int kind)
    {
        filter = kind;
        Refresh();
    }

    // ---- editing ----

    void AddCard(int code)
    {
        if (IsStarter) { Status("The Starter Deck can't be changed. Press Copy to make your own version of it.", Bad); return; }
        List<int> cards = Current.cards;
        if (cards.Count >= Decks.MaxSize) { Status("A deck can have at most " + Decks.MaxSize + " cards.", Bad); return; }
        if (Decks.CopiesOf(cards, code) >= Decks.MaxCopies) { Status("At most " + Decks.MaxCopies + " copies of " + Decks.NameOf(code) + ".", Bad); return; }
        cards.Add(code);
        cards.Sort(CompareCards);
        Decks.Store(Current);
        Refresh();
    }

    void RemoveCard(int code)
    {
        if (IsStarter) { Status("The Starter Deck can't be changed. Press Copy to make your own version of it.", Bad); return; }
        Current.cards.Remove(code);
        Decks.Store(Current);
        Refresh();
    }

    static int CompareCards(int a, int b)
    {
        int k = Decks.KindOf(a).CompareTo(Decks.KindOf(b));
        return k != 0 ? k : string.Compare(Decks.NameOf(a), Decks.NameOf(b), System.StringComparison.Ordinal);
    }

    void SwitchDeck(int delta)
    {
        int count = Decks.SavedDecks.Count + 1;
        deckIndex = ((deckIndex + delta) % count + count) % count;
        Refresh();
    }

    void NewDeck()
    {
        var deck = new Decks.SavedDeck { name = UniqueName("New Deck") };
        Decks.Store(deck);
        deckIndex = Decks.SavedDecks.Count;
        Status("New empty deck. Click cards on the left to add them.", Dim);
        Refresh();
    }

    void CopyDeck()
    {
        var deck = new Decks.SavedDeck { name = UniqueName(CurrentName + " (copy)"), cards = new List<int>(Cards) };
        deck.cards.Sort(CompareCards);
        Decks.Store(deck);
        deckIndex = Decks.SavedDecks.Count;
        Status("Copied. This copy is yours to change.", Dim);
        Refresh();
    }

    // Copies this deck's code, ready to paste into a chat.
    void ShareDeck()
    {
        if (Cards.Count == 0) { Status("This deck is empty: add some cards before sharing it.", Bad); return; }
        GUIUtility.systemCopyBuffer = Decks.ShareCode(CurrentName, Cards);
        Status("Deck code copied! Paste it to a friend; they press Paste Code to get this deck.", Good);
    }

    // Makes a new deck from a code the player copied.
    void PasteDeck()
    {
        Decks.SavedDeck deck = Decks.FromShareCode(GUIUtility.systemCopyBuffer, out string problem);
        if (deck == null) { Status(problem + " Copy a deck code (it starts with LBD-), then press Paste Code.", Bad); return; }
        deck.name = UniqueName(deck.name);
        deck.cards.Sort(CompareCards);
        Decks.Store(deck);
        deckIndex = Decks.SavedDecks.Count;
        string legal = Decks.Problem(deck.cards);
        Status("Added \"" + deck.name + "\" (" + deck.cards.Count + " cards)." + (legal == null ? " Press Use This Deck to play with it." : " " + legal), legal == null ? Good : Bad);
        Refresh();
    }

    void DeleteDeck()
    {
        if (IsStarter) { Status("The Starter Deck can't be deleted.", Bad); return; }
        string name = CurrentName;
        Decks.Remove(Current);
        deckIndex = Mathf.Min(deckIndex, Decks.SavedDecks.Count);
        Status("Deleted \"" + name + "\".", Dim);
        Refresh();
    }

    void Rename(string newName)
    {
        if (IsStarter) { nameField.text = CurrentName; return; }
        newName = newName.Trim();
        if (newName.Length == 0 || newName == CurrentName) { nameField.text = CurrentName; return; }
        if (newName == Decks.StarterName || Decks.SavedDecks.Exists(d => d != Current && d.name == newName))
        {
            Status("There's already a deck called \"" + newName + "\".", Bad);
            nameField.text = CurrentName;
            return;
        }
        bool wasActive = Decks.ActiveName == Current.name;
        Current.name = newName;
        Decks.Store(Current);
        if (wasActive) Decks.ActiveName = newName;
        Refresh();
    }

    void UseDeck()
    {
        string problem = Decks.Problem(Cards);
        if (problem != null) { Status("Can't use this deck yet: " + problem, Bad); return; }
        Decks.ActiveName = CurrentName;
        Status("You'll play with \"" + CurrentName + "\".", Good);
        Refresh();
    }

    static string UniqueName(string wanted)
    {
        string name = wanted;
        for (int i = 2; name == Decks.StarterName || Decks.SavedDecks.Exists(d => d.name == name); i++) name = wanted + " " + i;
        return name;
    }

    // ---- showing the state ----

    void Refresh()
    {
        List<int> cards = Cards;
        deckTitle.text = CurrentName;
        nameField.text = CurrentName;
        nameField.interactable = !IsStarter;
        activeText.text = Decks.ActiveName == CurrentName ? "In use for your matches" : "";

        for (int i = 0; i < 4; i++)
            filterButtons[i].GetComponentInChildren<Text>().color = (i - 1) == filter ? Gold : Cyan;

        foreach (var pair in tiles)
        {
            int copies = Decks.CopiesOf(cards, pair.Key);
            pair.Value.badge.text = copies > 0 ? "x" + copies : "";
            pair.Value.badge.transform.parent.gameObject.SetActive(copies > 0);
            bool shown = filter < 0 || Decks.KindOf(pair.Key) == filter;
            pair.Value.group.gameObject.SetActive(shown);
            pair.Value.group.alpha = !IsStarter && (copies >= Decks.MaxCopies || cards.Count >= Decks.MaxSize) ? 0.4f : 1f;
        }

        // the deck list: one row per different card
        foreach (Transform child in listContent) Destroy(child.gameObject);
        var seen = new List<int>();
        foreach (int code in cards) if (!seen.Contains(code)) seen.Add(code);
        seen.Sort(CompareCards);
        foreach (int code in seen)
        {
            int c = code;
            GameObject row = UI("Row", listContent);
            row.AddComponent<LayoutElement>().preferredHeight = 40f;
            row.AddComponent<Image>().color = KindColor[Decks.KindOf(code)] * new Color(1f, 1f, 1f, 0.35f);
            Button b = row.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => RemoveCard(c));
            Hover(row, () => ShowDetail(c));
            Text t = NewText("Label", row.transform, 22, Color.white, TextAnchor.MiddleLeft, Decks.CopiesOf(cards, code) + "x  " + Decks.NameOf(code));
            Stretch(t.rectTransform);
            t.rectTransform.offsetMin = new Vector2(12f, 0f);
        }

        int monsters = 0, magic = 0, actions = 0;
        foreach (int code in cards)
        {
            if (Decks.KindOf(code) == Decks.MonsterKind) monsters++;
            else if (Decks.KindOf(code) == Decks.MagicKind) magic++;
            else actions++;
        }
        string problem = Decks.Problem(cards);
        countText.text = "<b><size=30>" + cards.Count + "</size></b> / " + Decks.MaxSize + " cards  \u2022  " + monsters + " monsters, " + magic + " magic, " + actions + " action";
        countText.supportRichText = true;
        countText.color = problem == null ? Good : Bad;
        if (!statusPinned)
            Status(problem ?? (IsStarter ? "The ready-made deck everyone starts with. Copy it to make your own." : "Ready to play. Click a card to add it, a row to remove it."), problem == null ? Dim : Bad, false);
        statusPinned = false;
    }

    bool statusPinned;

    void Status(string message, Color color, bool pin = true)
    {
        statusText.text = message;
        statusText.color = color;
        statusPinned = pin;
    }

    void ShowDetail(int code)
    {
        detailArt.sprite = Decks.ArtOf(code);
        detailArt.enabled = detailArt.sprite != null;
        int id = Decks.IdOf(code);
        string text;
        switch (Decks.KindOf(code))
        {
            case Decks.MonsterKind:
            {
                Card c = CardDataBase.GetCard(id);
                text = "<b>" + c.cardName + "</b>\n" + c.stars + " stars  |  " + c.type + " / " + c.attribute
                     + (c.property != Property.None ? "  |  " + c.property : "") + "\n<b>ATK " + c.atk + "  DEF " + c.def + "</b>\n\n" + c.cardDescription;
                break;
            }
            case Decks.MagicKind:
            {
                Magic m = PlayerManager.MagicData(id);
                text = "<b>" + m.cardName + "</b>\nMagic card" + (m.equip ? " (Equip)" : "") + "\n\n" + m.cardDescription;
                break;
            }
            default:
            {
                Action a = Decks.ActionData(id);
                text = "<b>" + a.cardName + "</b>\nAction card\n\n<i>" + a.cardRequirement + "</i>\n" + a.cardDescription;
                break;
            }
        }
        detailText.text = text;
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

    static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size, Vector2 pivot)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    Text NewText(string name, Transform parent, int size, Color color, TextAnchor anchor, string value)
    {
        Text t = UI(name, parent).AddComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.color = color;
        t.alignment = anchor;
        t.text = value;
        t.raycastTarget = false;
        return t;
    }

    Button NewButton(string label, Transform parent, UnityEngine.Events.UnityAction onClick, int fontSize)
    {
        GameObject go = UI(label + "Button", parent);
        go.AddComponent<Image>().color = Color.black;
        Outline o = go.AddComponent<Outline>();
        o.effectColor = Cyan;
        o.effectDistance = new Vector2(2f, -2f);
        Button b = go.AddComponent<Button>();
        b.transition = Selectable.Transition.None;
        b.onClick.AddListener(onClick);
        Text t = NewText("Label", go.transform, fontSize, Cyan, TextAnchor.MiddleCenter, label);
        Stretch(t.rectTransform);
        return b;
    }

    InputField NewInputField(Transform parent)
    {
        GameObject go = UI("NameField", parent);
        go.AddComponent<Image>().color = new Color(0.08f, 0.12f, 0.15f, 1f);
        Outline o = go.AddComponent<Outline>();
        o.effectColor = Dim;
        Text text = NewText("Text", go.transform, 26, Color.white, TextAnchor.MiddleLeft, "");
        Stretch(text.rectTransform);
        text.rectTransform.offsetMin = new Vector2(12f, 0f);
        text.rectTransform.offsetMax = new Vector2(-12f, 0f);
        text.supportRichText = false;
        Text hint = NewText("Placeholder", go.transform, 24, Dim, TextAnchor.MiddleLeft, "Deck name");
        Stretch(hint.rectTransform);
        hint.rectTransform.offsetMin = new Vector2(12f, 0f);
        hint.fontStyle = FontStyle.Italic;
        InputField field = go.AddComponent<InputField>();
        field.textComponent = text;
        field.placeholder = hint;
        field.characterLimit = 24;
        return field;
    }

    // Calls onEnter when the pointer moves onto the object. (Only listens for
    // that one event, so the mouse wheel still scrolls the list underneath --
    // an EventTrigger would swallow scrolling.)
    static void Hover(GameObject go, System.Action onEnter)
    {
        go.AddComponent<HoverRelay>().onEnter = onEnter;
    }

    class HoverRelay : MonoBehaviour, IPointerEnterHandler
    {
        public System.Action onEnter;
        public void OnPointerEnter(PointerEventData eventData) => onEnter?.Invoke();
    }

    static Font AnyUIFont()
    {
        foreach (Text t in FindObjectsOfType<Text>())
            if (t.font != null) return t.font;
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }
}
