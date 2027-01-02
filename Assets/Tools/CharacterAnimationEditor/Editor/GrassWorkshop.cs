using System.IO;
using Game.EditorGrass;
using Game.Items;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

public sealed class GrassWorkshop : EditorWindow
{
    [SerializeField] private GrassSettings settings = new GrassSettings();
    [SerializeField] private int mode, variant = 12;
    [SerializeField] private float wind = .6f, angle, sun = 35;
    [SerializeField] private bool animate = true, night;
    private GrassAtlasGenerator atlas;
    private Texture2D preview;
    private Color32[] pixels;
    private double tick;
    private float time;
    private Vector2 scroll;
    private const string Folder = "Assets/Resources/GrassVariants";
    private const string Preset = "Assets/Tools/CharacterAnimationEditor/Editor/GrassSettings.json";

    [MenuItem("Tools/Game/Grass Workshop")]
    public static void Open() => GetWindow<GrassWorkshop>("Grass Workshop");

    private void OnEnable()
    {
        minSize = new Vector2(740, 610);
        if (File.Exists(Preset)) JsonUtility.FromJsonOverwrite(File.ReadAllText(Preset), settings);
        atlas = null;
    }

    private void OnDisable() { if (preview) DestroyImmediate(preview); }

    private void Update()
    {
        double now = EditorApplication.timeSinceStartup;
        if (!animate || mode >= 2 || now < tick) return;
        tick = now + .27;
        time += .27f;
        Repaint();
    }

    private void OnGUI()
    {
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.BeginVertical(GUILayout.Width(300));
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.LabelField("Shape", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        settings.Seed = EditorGUILayout.IntField("Seed", settings.Seed);
        if (GUILayout.Button("Randomize Seed")) { settings.Seed = System.Environment.TickCount; atlas = null; }
        settings.Height = EditorGUILayout.IntSlider("Height", settings.Height, 16, 38);
        settings.Spread = EditorGUILayout.IntSlider("Spread", settings.Spread, 4, 14);
        settings.Blades = EditorGUILayout.IntSlider("Blade count", settings.Blades, 6, 36);
        settings.Width = EditorGUILayout.IntSlider("Blade width", settings.Width, 1, 3);
        settings.Bend = EditorGUILayout.Slider("Curvature", settings.Bend, 0, 1);
        settings.Heads = EditorGUILayout.IntSlider("Seed heads", settings.Heads, 0, 10);
        settings.Dryness = EditorGUILayout.Slider("Dryness", settings.Dryness, 0, 1);
        EditorGUILayout.LabelField("Palette", EditorStyles.boldLabel);
        EditorGUILayout.BeginHorizontal();
        for (int i = 0; i < settings.Palette.Length; i++)
        {
            int rgb = settings.Palette[i];
            Color32 color = EditorGUILayout.ColorField(GUIContent.none,
                new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255),
                false, false, false, GUILayout.Width(36));
            settings.Palette[i] = color.r << 16 | color.g << 8 | color.b;
        }
        EditorGUILayout.EndHorizontal();
        if (EditorGUI.EndChangeCheck()) atlas = null;
        if (GUILayout.Button("Reset defaults")) { settings = new GrassSettings(); atlas = null; }
        if (atlas == null) atlas = new GrassAtlasGenerator(settings);
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Preview only", EditorStyles.boldLabel);
        variant = EditorGUILayout.IntSlider("Variant", variant, 0, 15);
        animate = EditorGUILayout.Toggle("Animate", animate);
        wind = EditorGUILayout.Slider("Wind strength", wind, 0, 1);
        angle = EditorGUILayout.Slider("Wind angle", angle, -180, 180);
        sun = EditorGUILayout.Slider("Sun angle", sun, -85, 85);
        night = EditorGUILayout.Toggle("Night", night);
        EditorGUILayout.HelpBox("Bake replaces the grass color and normal atlases and saves the shape settings. The original item sprite stays intact.", MessageType.Info);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            if (GUILayout.Button("Bake Atlas", GUILayout.Height(30))) Bake();
        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
        EditorGUILayout.BeginVertical();
        mode = GUILayout.Toolbar(mode, new[] { "Field", "Single", "Atlas", "Normals" });
        Rect area = GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        if (Event.current.type == EventType.Repaint) DrawPreview(area);
        EditorGUILayout.EndVertical();
        EditorGUILayout.EndHorizontal();
    }

    private void DrawPreview(Rect area)
    {
        int w = mode == 0 ? 320 : mode == 1 ? 48 : 128;
        int h = mode >= 2 ? 160 : mode == 0 ? 190 : 48;
        if (!preview || preview.width != w)
        {
            if (preview) DestroyImmediate(preview);
            preview = new Texture2D(w, h, TextureFormat.RGBA32, false) {
                filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
            pixels = new Color32[w*h];
        }
        if (mode >= 2) preview.LoadRawTextureData(mode == 2 ? atlas.Color : atlas.Normal);
        else
        {
            System.Array.Fill(pixels, night ? new Color32(26,30,35,255) : new Color32(82,82,57,255));
            if (mode == 1) DrawPlant(variant, 24, 3, 0, 0);
            else for (int z = 0; z < 8; z++)
                for (int x = 0; x < 10; x++)
                {
                    var cell = new int2(x, z);
                    float2 root = TreeItemPlacement.GrassRoot(cell, (uint)settings.Seed);
                    int stage = Mathf.Clamp(4 - Mathf.Abs(x-5) + (z%2), 0, 3);
                    DrawPlant(stage*4 + ((x+z*3)&3), (int)(root.x*32), 161-(int)(root.y*20), root.x, root.y);
                }
            preview.SetPixels32(pixels);
        }
        preview.Apply(false);
        int scale = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(area.width/w,area.height/h)));
        GUI.DrawTexture(new Rect(Mathf.Round(area.center.x-w*scale*.5f),Mathf.Round(area.center.y-h*scale*.5f),
            w*scale,h*scale), preview);
    }

    private void DrawPlant(int index, int cx, int bottom, float x, float z)
    {
        float dx = Mathf.Cos(angle*Mathf.Deg2Rad), dz = Mathf.Sin(angle*Mathf.Deg2Rad);
        float u = x - dx*time*wind*2.88f, v = z - dz*time*wind*2.88f;
        float gust = Mathf.Sin(u*.35f+v*.19f)*.65f + Mathf.Sin(-u*.16f+v*.41f)*.35f;
        float sway = Mathf.Clamp(wind*(dx*(2+gust)+Mathf.Sin(time*1.25f+x*.32f+z*.22f)*(.45f+.45f*Mathf.Abs(dz))),-3,3);
        float sx = Mathf.Sin(sun*Mathf.Deg2Rad), sy = Mathf.Cos(sun*Mathf.Deg2Rad);
        for (int y=0; y<40; y++)
        for (int i=0; i<32; i++)
        {
            int src = ((index/4*40+y)*128 + index%4*32+i)*4;
            if (atlas.Color[src+3]==0) continue;
            int px = cx-16+i+Mathf.RoundToInt(sway*(y/10)/3f);
            if (px<0 || px>=preview.width || bottom+y>=preview.height) continue;
            float dot = (atlas.Normal[src]/127.5f-1)*sx*.8f + (atlas.Normal[src+1]/127.5f-1)*sy
                + (atlas.Normal[src+2]/127.5f-1)*Mathf.Abs(sx)*.6f;
            float light = night ? .3f : .3f + .7f*sy*Mathf.Clamp(1+.65f*(Mathf.Clamp01(dot)-sy),.4f,1.3f);
            pixels[(bottom+y)*preview.width+px] = new Color32((byte)(atlas.Color[src]*light),
                (byte)(atlas.Color[src+1]*light),(byte)(atlas.Color[src+2]*light),255);
        }
    }

    private void Bake()
    {
        var texture = new Texture2D(128,160,TextureFormat.RGBA32,false,true);
        try
        {
            texture.LoadRawTextureData(atlas.Color);
            texture.Apply();
            File.WriteAllBytes(Folder+"Color.png", texture.EncodeToPNG());
            texture.LoadRawTextureData(atlas.Normal);
            texture.Apply();
            File.WriteAllBytes(Folder+"Normal.png", texture.EncodeToPNG());
            File.WriteAllText(Preset, JsonUtility.ToJson(settings,true));
            AssetDatabase.Refresh();
            ShowNotification(new GUIContent("16 variants baked"));
        }
        finally { DestroyImmediate(texture); }
    }
}
