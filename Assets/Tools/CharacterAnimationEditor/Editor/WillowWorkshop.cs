using System.IO;
using Game.EditorGrass;
using UnityEditor;
using UnityEngine;

public sealed class WillowWorkshop : EditorWindow
{
    [SerializeField] private int seed = 73, height = 60, stems = 7, spacing = 5;
    [SerializeField] private bool normals;
    private Texture2D preview;
    private const string Preset = "Assets/Tools/CharacterAnimationEditor/Editor/WillowSettings.json";

    [MenuItem("Tools/Game/Willow Workshop")]
    private static void Open() => GetWindow<WillowWorkshop>("Willow Workshop");

    private void OnEnable()
    {
        if (File.Exists(Preset)) EditorJsonUtility.FromJsonOverwrite(File.ReadAllText(Preset), this);
    }

    private void OnDisable()
    {
        if (preview) DestroyImmediate(preview);
    }

    private void OnGUI()
    {
        seed = EditorGUILayout.IntField("Seed", seed);
        height = EditorGUILayout.IntSlider("Height", height, 42, 60);
        stems = EditorGUILayout.IntSlider("Shoots", stems, 4, 10);
        spacing = EditorGUILayout.IntSlider("Leaf spacing", spacing, 3, 9);
        normals = EditorGUILayout.Toggle("Show normals", normals);
        bool bake = GUILayout.Button("Bake Atlas");
        if (!preview || GUI.changed || bake)
        {
            if (!preview) preview = new Texture2D(WillowAtlasGenerator.SizeX, WillowAtlasGenerator.SizeY,
                TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
            var atlas = new WillowAtlasGenerator(seed, height, stems, spacing);
            if (bake)
            {
                Save("Color", atlas.Color);
                Save("Normal", atlas.Normal);
                File.WriteAllText(Preset, JsonUtility.ToJson(new Settings { seed = seed, height = height, stems = stems, spacing = spacing }, true));
                AssetDatabase.Refresh();
            }
            preview.LoadRawTextureData(normals ? atlas.Normal : atlas.Color);
            preview.Apply();
        }
        GUI.DrawTexture(new Rect(0, 140, position.width, Mathf.Max(1, position.height-140)), preview, ScaleMode.ScaleToFit);
    }

    [System.Serializable]
    private class Settings { public int seed, height, stems, spacing; }

    private void Save(string channel, byte[] pixels)
    {
        preview.LoadRawTextureData(pixels);
        preview.Apply();
        File.WriteAllBytes("Assets/Resources/WillowVariants" + channel + ".png", preview.EncodeToPNG());
    }
}
