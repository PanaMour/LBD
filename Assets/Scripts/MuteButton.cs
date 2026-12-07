using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// A "Sound: On / Muted" button in the bottom-right corner of every screen
// (main menu and game), plus the M key. Mutes all game audio at once and is
// remembered between sessions.
public class MuteButton : MonoBehaviour
{
    const string PrefKey = "LBD.Muted";
    static readonly Color Cyan = new Color(0f, 0.85f, 0.92f);

    Text label;

    public static bool Muted { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        Apply(PlayerPrefs.GetInt(PrefKey, 0) == 1);
        SceneManager.sceneLoaded += (scene, mode) => Attach();
        Attach();
    }

    static void Apply(bool muted)
    {
        Muted = muted;
        AudioListener.volume = muted ? 0f : 1f;
    }

    public static void Toggle()
    {
        Apply(!Muted);
        PlayerPrefs.SetInt(PrefKey, Muted ? 1 : 0);
        PlayerPrefs.Save();
        foreach (MuteButton b in FindObjectsOfType<MuteButton>()) b.Refresh();
    }

    // Adds the button to this screen's main overlay canvas.
    static void Attach()
    {
        if (FindObjectOfType<MuteButton>() != null) return;
        Canvas canvas = null;
        foreach (Canvas c in FindObjectsOfType<Canvas>())
        {
            if (!c.isRootCanvas || c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
            if (canvas == null || c.name == "Main Canvas" || c.sortingOrder > canvas.sortingOrder) canvas = c;
        }
        if (canvas == null) return;

        GameObject root = new GameObject("MuteButton", typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline));
        RectTransform rt = (RectTransform)root.transform;
        rt.SetParent(canvas.transform, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0f); // bottom-right corner
        rt.anchoredPosition = new Vector2(-24f, 24f);
        rt.sizeDelta = new Vector2(190f, 50f);

        Image bg = root.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.85f);
        Outline border = root.GetComponent<Outline>();
        border.effectColor = Cyan;
        border.effectDistance = new Vector2(2f, -2f);

        GameObject textObj = new GameObject("Label", typeof(RectTransform));
        RectTransform tr = (RectTransform)textObj.transform;
        tr.SetParent(rt, false);
        tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one;
        tr.offsetMin = tr.offsetMax = Vector2.zero;
        Text t = textObj.AddComponent<Text>();
        t.font = AnyUIFont();
        t.fontSize = 24;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = Cyan;
        t.raycastTarget = false;

        MuteButton mb = root.AddComponent<MuteButton>();
        mb.label = t;
        root.GetComponent<Button>().onClick.AddListener(Toggle);
        mb.Refresh();
    }

    void Refresh()
    {
        if (label != null) label.text = Muted ? "Sound: Muted" : "Sound: On";
    }

    void Update()
    {
        // M toggles too -- unless the player is typing (e.g. the IP address).
        if (!Input.GetKeyDown(KeyCode.M)) return;
        GameObject focused = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        if (focused != null && (focused.GetComponent<InputField>() != null || focused.GetComponent<TMPro.TMP_InputField>() != null)) return;
        Toggle();
    }

    static Font AnyUIFont()
    {
        foreach (Text t in FindObjectsOfType<Text>())
            if (t.font != null) return t.font;
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }
}
