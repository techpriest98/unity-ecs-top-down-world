using UnityEditor;
using UnityEngine;

internal sealed class RopePaletteImporter : AssetPostprocessor
{
    private void OnPostprocessTexture(Texture2D texture)
    {
        if (assetPath != "Assets/Art/UI/Icons/rope.png" &&
            assetPath != "Assets/Art/UI/Icons/rope_world.png") return;

        var pixels = texture.GetPixels32();
        for (int i = 0; i < pixels.Length; i++)
        {
            var c = pixels[i];
            if (c.a == 0) continue;
            // Only remap the original straw shades. Keep outlines and future edits intact.
            int rgb = ((c.r << 16) | (c.g << 8) | c.b) switch
            {
                0x6B5232 => 0x313021,
                0x795B38 => 0x424131,
                0x7A6A49 => 0x524D39,
                0xA7835C => 0x5A594A,
                0xB7AE71 => 0x636152,
                0xD4B475 => 0x7B7963,
                0xDCC694 => 0x898B79,
                _ => -1
            };
            if (rgb >= 0)
                pixels[i] = new Color32((byte)(rgb >> 16), (byte)((rgb >> 8) & 255), (byte)(rgb & 255), c.a);
        }
        texture.SetPixels32(pixels);
    }
}