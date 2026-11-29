using UnityEngine;

// While Honey Snare is active (nobody can move this turn), the labyrinth floor
// is covered in a layer of glossy, slowly oozing honey. It flows in when the
// card is activated and melts away when the turn ends. Purely visual; follows
// the honeySnareActive flag every screen already gets from the server.
public class HoneyGround : MonoBehaviour
{
    const float FadeInTime = 0.6f;
    const float FadeOutTime = 0.8f;
    const float MaxAlpha = 0.55f;

    static HoneyGround instance;

    Material mat;
    Renderer quad;
    float amount; // 0 = no honey, 1 = fully covered

    // Called once per screen (PlayerManager.Start); stays for the match.
    public static void Ensure()
    {
        if (instance != null) return;
        instance = new GameObject("HoneyGround").AddComponent<HoneyGround>();
    }

    static bool HoneyActive()
    {
        foreach (PlayerManager p in FindObjectsOfType<PlayerManager>())
            if (p.honeySnareActive) return true;
        return false;
    }

    void Update()
    {
        bool active = HoneyActive();
        if (active && quad == null && !Build()) return;
        if (quad == null) return;

        amount = Mathf.MoveTowards(amount, active ? 1f : 0f, Time.deltaTime / (active ? FadeInTime : FadeOutTime));
        quad.enabled = amount > 0.001f;
        if (!quad.enabled) return;

        // ooze: the blobs drift slowly in two directions and the layer breathes
        float t = Time.time;
        mat.mainTextureOffset = new Vector2(t * 0.012f, Mathf.Sin(t * 0.3f) * 0.02f);
        float alpha = MaxAlpha * amount * (0.92f + 0.08f * Mathf.Sin(t * 1.7f));
        mat.color = new Color(1f, 0.72f, 0.12f, alpha);
        // spreads out to the edges as it flows in
        sheetRoot.localScale = Vector3.one * Mathf.Lerp(0.9f, 1f, amount);
    }

    // A flat, collider-less sheet over the whole labyrinth.
    bool Build()
    {
        GridBehavior gb = FindObjectOfType<GridBehavior>();
        GridStat first = gb != null ? gb.SquareAt(0, 0) : null;
        GridStat last = gb != null ? gb.SquareAt(gb.columns - 1, gb.rows - 1) : null;
        if (first == null || last == null) return false;

        Bounds board = BoundsOf(first.gameObject);
        board.Encapsulate(BoundsOf(last.gameObject));

        GameObject sheet = new GameObject("HoneySheet");
        sheet.transform.SetParent(transform, false);
        sheet.transform.position = new Vector3(board.center.x, board.max.y + 0.02f, board.center.z);
        sheet.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // facing up

        Mesh mesh = new Mesh();
        mesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) };
        mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
        mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        mesh.RecalculateNormals();
        GameObject child = new GameObject("Mesh");
        child.transform.SetParent(sheet.transform, false);
        child.transform.localScale = new Vector3(board.size.x, board.size.z, 1f);
        child.AddComponent<MeshFilter>().sharedMesh = mesh;
        quad = child.AddComponent<MeshRenderer>();
        quad.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        quad.receiveShadows = false;

        Shader shader = Shader.Find("Sprites/Default");
        mat = new Material(shader);
        mat.mainTexture = MakeHoneyTexture();
        mat.mainTextureScale = new Vector2(board.size.x / 4f, board.size.z / 4f);
        mat.renderQueue = 3000;
        quad.sharedMaterial = mat;
        quad.enabled = false;
        sheetRoot = sheet.transform; // scaled for the flow-in (the child keeps the board's size)
        return true;
    }

    Transform sheetRoot;

    static Bounds BoundsOf(GameObject go)
    {
        Renderer r = go.GetComponentInChildren<Renderer>();
        return r != null ? r.bounds : new Bounds(go.transform.position, Vector3.one);
    }

    // Soft honey blobs: brighter, thicker patches and thinner runs, tiling.
    static Texture2D MakeHoneyTexture()
    {
        const int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Bilinear;
        Color[] px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // tiling noise: sample on a torus so the edges match
                float u = (float)x / size * Mathf.PI * 2f, v = (float)y / size * Mathf.PI * 2f;
                float n = Mathf.PerlinNoise(3f + Mathf.Cos(u) * 1.6f, 7f + Mathf.Sin(u) * 1.6f + Mathf.Cos(v) * 1.6f)
                        * 0.6f + Mathf.PerlinNoise(11f + Mathf.Sin(v) * 3f, 5f + Mathf.Cos(u) * 3f) * 0.4f;
                float thick = Mathf.SmoothStep(0.25f, 0.75f, n);
                float shine = Mathf.Pow(Mathf.Clamp01((n - 0.62f) * 4f), 2f); // glossy highlights on the thick parts
                Color c = Color.Lerp(new Color(0.85f, 0.5f, 0.05f), new Color(1f, 0.85f, 0.35f), thick);
                c = Color.Lerp(c, Color.white, shine * 0.6f);
                c.a = Mathf.Lerp(0.55f, 1f, thick);
                px[y * size + x] = c;
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }
}
