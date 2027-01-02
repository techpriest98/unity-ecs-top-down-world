using System;

namespace Game.EditorGrass
{
    [Serializable]
    public sealed class GrassSettings
    {
        public int Seed = 42, Height = 37, Spread = 14, Blades = 21, Width = 2, Heads = 5;
        public float Bend = .56f, Dryness = .17f;
        public int[] Palette = { 0x2f2920, 0x434b31, 0x666d41, 0x8c9156, 0xb7ae71, 0xdcc694, 0xac8057 };
    }

    // Bottom-up RGBA32. Each row of the atlas represents one growth stage.
    public sealed class GrassAtlasGenerator
    {
        public const int W = 32, H = 40, SizeX = W * 4, SizeY = H * 4;
        public readonly byte[] Color = new byte[SizeX * SizeY * 4];
        public readonly byte[] Normal = new byte[SizeX * SizeY * 4];
        private readonly GrassSettings settings;
        private readonly int[] pixels = new int[W * H];
        private int tile;

        public GrassAtlasGenerator(GrassSettings input)
        {
            settings = input;
            for (tile = 0; tile < 16; tile++) Draw();
        }

        private void Dot(int x, int y, int shade, double tilt, double elevation = 0)
        {
            if (x < 0 || x >= W || y < 0 || y >= H) return;
            pixels[x + y * W] = 1;
            int i = ((tile / 4 * H + y) * SizeX + tile % 4 * W + x) * 4;
            int rgb = settings.Palette[shade];
            Color[i] = (byte)(rgb >> 16); Color[i+1] = (byte)(rgb >> 8);
            Color[i+2] = (byte)rgb; Color[i+3] = 255;
            // Match terrain RGB axes: screen right, up, toward camera.
            double horizontal = Math.Cos(elevation);
            Normal[i] = (byte)Math.Round(127.5 * (1 + horizontal * Math.Sin(tilt)));
            Normal[i+1] = (byte)Math.Round(127.5 * (1 + Math.Sin(elevation)));
            Normal[i+2] = (byte)Math.Round(127.5 * (1 + horizontal * Math.Cos(tilt)));
            Normal[i+3] = 255;
        }

        private void Draw()
        {
            Array.Clear(pixels, 0, pixels.Length);
            var rng = new Random(unchecked(settings.Seed + tile * 7919));
            double growth = .58 + .13 * (tile / 4) + .03 * rng.NextDouble();
            int count = (int)Math.Round(settings.Blades * growth);
            int heads = (int)Math.Round(settings.Heads * growth * growth);
            for (int i = 0; i < count; i++)
            {
                bool head = i < heads;
                double lean = (2 * rng.NextDouble() - 1) * (head ? .74 : 1);
                double reach = lean * settings.Spread * (.62 + .38 * growth);
                int root = 16 + (int)Math.Round(lean * 4) + rng.Next(-2, 3);
                int height = Math.Max(5, (int)(settings.Height * growth *
                    (head ? .8 + .2 * rng.NextDouble() : .4 + .45 * rng.NextDouble()) *
                    (1 - .32 * Math.Abs(lean))));
                int shade = rng.NextDouble() < settings.Dryness ? 4 : rng.Next(2, 4);
                int previous = root;
                for (int y = 0; y <= height; y++)
                {
                    double t = (double)y / height;
                    double bend = t * (1 - settings.Bend) + t * t * settings.Bend;
                    int x = (int)Math.Round(root + (16 + reach - root) * bend);
                    bool grain = head && y > height - 6;
                    int width = grain ? (y == height ? 1 : 2) : t > .75 ? 1 : settings.Width;
                    int light = grain ? (y % 3 == 0 ? 4 : 5) : y < 4 ? 1 : shade;
                    double elevation = y == height ? 1.48 : grain ? .66 :
                        .06 + t * t * (.2 + .65 * Math.Abs(lean));
                    for (int k = Math.Min(previous,x); k <= Math.Max(previous,x); k++)
                        for (int j = 0; j < width; j++)
                            Dot(k+j,y,j == 0 ? light : grain ? 6 : Math.Max(1,light-1),
                                lean * t * .7 + (width == 1 ? 0 : j == 0 ? -.32 : .32), elevation);
                    previous = x;
                }
            }
            // Outline only the outside of each cluster, never grow the outline itself.
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x;
                if (pixels[i] != 0) continue;
                if ((x > 0 && pixels[i-1] == 1) || (x+1 < W && pixels[i+1] == 1) ||
                    (y > 0 && pixels[i-W] == 1) || (y+1 < H && pixels[i+W] == 1))
                {
                    Dot(x,y,0,0);
                    pixels[i] = 2;
                }
            }
        }
    }
}
