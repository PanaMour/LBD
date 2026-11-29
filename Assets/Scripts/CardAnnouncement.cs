using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Shows a card big in the middle of the screen for a moment when an action
// card is activated or the opponent plays a magic card, so it's clear what
// just happened: a headline ("OPPONENT ACTIVATED AN ACTION CARD"), then the card itself (name, art,
// effect text). Several in a row are shown one after another. Never blocks
// clicks.
public class CardAnnouncement : MonoBehaviour
{
    const float PopTime = 0.25f;
    const float HoldTime = 1.5f;
    const float FadeTime = 0.3f;
    public const float TotalTime = PopTime + HoldTime + FadeTime;

    static readonly Color SpellFrame = new Color(0.16f, 0.6f, 0.45f);
    static readonly Color TrapFrame = new Color(0.68f, 0.24f, 0.58f);

    struct Entry { public string headline, name, text; public Sprite art; public bool trap; }
    static readonly Queue<Entry> queue = new Queue<Entry>();
    static CardAnnouncement runner;

    // Called on each screen (PlayerManager.RpcAnnounceCard).
    public static void Show(GameObject card, bool mine)
    {
        if (card == null) return;
        Entry e = new Entry();
        ThisMagic magic = card.GetComponent<ThisMagic>();
        ThisAction action = card.GetComponent<ThisAction>();
        if (magic != null)
        {
            if (mine) return; // you know which magic card you just played
            Magic data = PlayerManager.MagicData(magic.thisId);
            if (data == null) return;
            e.trap = false;
            e.name = data.cardName;
            e.text = data.cardDescription;
            e.art = data.thisImage;
            e.headline = mine ? "YOU PLAYED A MAGIC CARD" : "OPPONENT PLAYED A MAGIC CARD";
        }
        else if (action != null)
        {
            Action data = null;
            foreach (Action a in ActionDataBase.actionList) if (a.id == action.thisId) { data = a; break; }
            if (data == null) return;
            e.trap = true;
            e.name = data.cardName;
            e.text = data.cardRequirement + "\n" + data.cardDescription;
            e.art = data.thisImage;
            e.headline = mine ? "YOU ACTIVATED AN ACTION CARD" : "OPPONENT ACTIVATED AN ACTION CARD";
        }
        else return;

        queue.Enqueue(e);
        if (runner == null)
        {
            GameObject host = new GameObject("CardAnnouncement");
            runner = host.AddComponent<CardAnnouncement>();
            runner.StartCoroutine(runner.RunQueue());
        }
    }

    IEnumerator RunQueue()
    {
        while (queue.Count > 0)
        {
            Entry e = queue.Dequeue();
            GameObject main = GameObject.Find("Main Canvas");
            Canvas canvas = main != null ? main.GetComponent<Canvas>() : null;
            if (canvas != null) yield return Play(canvas, e);
        }
        runner = null;
        Destroy(gameObject);
    }

    IEnumerator Play(Canvas canvas, Entry e)
    {
        Font font = AnyUIFont();

        // full-screen dimmer
        GameObject root = NewUI("CardAnnouncementView", canvas.transform);
        root.transform.SetAsLastSibling();
        RectTransform rootRect = (RectTransform)root.transform;
        rootRect.anchorMin = Vector2.zero; rootRect.anchorMax = Vector2.one;
        rootRect.offsetMin = rootRect.offsetMax = Vector2.zero;
        Image dim = root.AddComponent<Image>();
        dim.raycastTarget = false;
        CanvasGroup group = root.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        // headline
        Text headline = NewText("Headline", root.transform, font, e.headline, 44, FontStyle.Bold,
            e.trap ? new Color(1f, 0.6f, 0.9f) : new Color(0.55f, 1f, 0.8f));
        RectTransform hr = (RectTransform)headline.transform;
        hr.sizeDelta = new Vector2(1000f, 70f);
        hr.anchoredPosition = new Vector2(0f, 330f);

        // the card
        GameObject cardObj = NewUI("Card", root.transform);
        RectTransform card = (RectTransform)cardObj.transform;
        card.sizeDelta = new Vector2(380f, 540f);
        card.anchoredPosition = new Vector2(0f, -20f);
        Image frame = cardObj.AddComponent<Image>();
        frame.color = e.trap ? TrapFrame : SpellFrame;
        frame.raycastTarget = false;
        Outline edge = cardObj.AddComponent<Outline>();
        edge.effectColor = new Color(0f, 0f, 0f, 0.9f);
        edge.effectDistance = new Vector2(4f, -4f);

        Text title = NewText("Name", card, font, e.name, 34, FontStyle.Bold, Color.white);
        RectTransform tr = (RectTransform)title.transform;
        tr.sizeDelta = new Vector2(350f, 54f);
        tr.anchoredPosition = new Vector2(0f, 235f);

        GameObject artBack = NewUI("ArtBack", card);
        RectTransform abr = (RectTransform)artBack.transform;
        abr.sizeDelta = new Vector2(340f, 270f);
        abr.anchoredPosition = new Vector2(0f, 60f);
        Image artBg = artBack.AddComponent<Image>();
        artBg.color = new Color(0f, 0f, 0f, 0.35f);
        artBg.raycastTarget = false;
        if (e.art != null)
        {
            GameObject artObj = NewUI("Art", artBack.transform);
            RectTransform ar = (RectTransform)artObj.transform;
            ar.sizeDelta = new Vector2(330f, 260f);
            Image art = artObj.AddComponent<Image>();
            art.sprite = e.art;
            art.preserveAspect = true;
            art.raycastTarget = false;
        }

        GameObject textBack = NewUI("TextBack", card);
        RectTransform tbr = (RectTransform)textBack.transform;
        tbr.sizeDelta = new Vector2(340f, 170f);
        tbr.anchoredPosition = new Vector2(0f, -170f);
        Image textBg = textBack.AddComponent<Image>();
        textBg.color = new Color(1f, 1f, 0.92f, 0.95f);
        textBg.raycastTarget = false;
        Text body = NewText("Text", textBack.transform, font, e.text, 22, FontStyle.Normal, new Color(0.1f, 0.1f, 0.1f));
        RectTransform br = (RectTransform)body.transform;
        br.sizeDelta = new Vector2(320f, 160f);
        body.alignment = TextAnchor.UpperLeft;
        body.horizontalOverflow = HorizontalWrapMode.Wrap;
        body.resizeTextForBestFit = true;
        body.resizeTextMinSize = 12;
        body.resizeTextMaxSize = 22;
        body.GetComponent<Outline>().enabled = false;

        SoundFX.Play(e.trap ? "card_set" : "spell", 0.9f, 0f);

        // pop in
        for (float t = 0f; t < PopTime; t += Time.unscaledDeltaTime)
        {
            float k = t / PopTime;
            float overshoot = 1f + 0.12f * Mathf.Sin(k * Mathf.PI);
            card.localScale = Vector3.one * Mathf.Lerp(0.3f, 1f, k) * overshoot;
            group.alpha = k;
            dim.color = new Color(0f, 0f, 0f, 0.5f * k);
            yield return null;
        }
        card.localScale = Vector3.one;
        group.alpha = 1f;
        dim.color = new Color(0f, 0f, 0f, 0.5f);

        // hold, with a gentle pulse
        for (float t = 0f; t < HoldTime; t += Time.unscaledDeltaTime)
        {
            card.localScale = Vector3.one * (1f + 0.015f * Mathf.Sin(t * 6f));
            yield return null;
        }

        // fade out
        for (float t = 0f; t < FadeTime; t += Time.unscaledDeltaTime)
        {
            group.alpha = 1f - t / FadeTime;
            yield return null;
        }
        Destroy(root);
    }

    static GameObject NewUI(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    static Text NewText(string name, Transform parent, Font font, string value, int size, FontStyle style, Color color)
    {
        GameObject go = NewUI(name, parent);
        Text t = go.AddComponent<Text>();
        t.font = font;
        t.text = value;
        t.fontSize = size;
        t.fontStyle = style;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        Outline o = go.AddComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 0.85f);
        o.effectDistance = new Vector2(2f, -2f);
        return t;
    }

    static Font AnyUIFont()
    {
        GameObject lp = GameObject.Find("PlayerLPtext");
        Text t = lp != null ? lp.GetComponent<Text>() : null;
        if (t != null && t.font != null) return t.font;
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }
}
