using System;

namespace Game.EditorGrass
{
    public sealed class WillowAtlasGenerator
    {
        public const int W = 40, H = 64, SizeX = W * 4, SizeY = H * 4;
        public readonly byte[] Color = new byte[SizeX * SizeY * 4];
        public readonly byte[] Normal = new byte[SizeX * SizeY * 4];
        private static readonly int[] Palette = {
            0x241d19, 0x53352a, 0x885335, 0xbd8350, 0xd5ac73,
            0x263026, 0x424e32, 0x677143, 0x91944f, 0xb4b56b
        };

        private static readonly int[] Bark = { 0x241d19, 0x46352c, 0x654b37, 0x896b4e };

        // A tied sheaf, projected diagonally in the slot and flatter on the ground.
        public static byte[] Bundle(int height)
        {
            byte[] pixels = new byte[32 * height * 4];
            void Paint(int x, int y, int shade)
            {
                if (x < 0 || x >= 32 || y < 0 || y >= height) return;
                int p = (y * 32 + x) * 4, rgb = shade < Bark.Length ? Bark[shade] : Palette[shade];
                pixels[p] = (byte)(rgb >> 16);
                pixels[p+1] = (byte)(rgb >> 8);
                pixels[p+2] = (byte)rgb;
                pixels[p+3] = 255;
            }
            bool flat = height == 16;
            int[] starts = flat ? new[] { 2, 0, 1, 3, 5 } : new[] { 5, 3, 1, 2, 4 };
            int[] ends = flat ? new[] { 26, 30, 31, 29, 27 } : new[] { 27, 30, 29, 28, 26 };
            int[] shades = { 2, 1, 3, 2, 3 };
            for (int rod = -2; rod <= 2; rod++)
            {
                int start = starts[rod+2], end = ends[rod+2];
                for (int x = start; x <= end; x++)
                {
                    double t = (x-16)/14.0;
                    int y = height/2 + (int)Math.Round(t*(flat ? 3 : 11) + rod*(flat ? 1.55 : 2.1) + t*t*(rod*.65-.5));
                    Paint(x,y-1,0);
                    Paint(x,y,x==start || x==end ? 0 : x==start+1 ? 4 : shades[rod+2]);
                    Paint(x,y+1,0);
                }
            }
            int span = flat ? 5 : 6;
            for (int y = -span; y <= span; y++)
            for (int dx = -2; dx <= 2; dx++)
                Paint(16 + dx - (int)Math.Round(y*(flat ? .25 : .65)),height/2+y,
                    Math.Abs(dx)==2 || Math.Abs(y)==span ? 0 : dx==0 ? 6 : y>0 ? 8 : 7);
            return pixels;
        }

        private int tile;
        private void Pixel(int x, int y, int shade, double tilt, double elevation)
        {
            if (x < 0 || x >= W || y < 0 || y >= H) return;
            int i = ((tile / 4 * H + y) * SizeX + tile % 4 * W + x) * 4;
            int rgb = shade < Bark.Length ? Bark[shade] : Palette[shade];
            Color[i] = (byte)(rgb >> 16);
            Color[i+1] = (byte)(rgb >> 8);
            Color[i+2] = (byte)rgb;
            Color[i+3] = Normal[i+3] = 255;
            Normal[i] = (byte)Math.Round(127.5 * (1 + Math.Sin(tilt) * Math.Cos(elevation)));
            Normal[i+1] = (byte)Math.Round(127.5 * (1 + Math.Sin(elevation)));
            Normal[i+2] = (byte)Math.Round(127.5 * (1 + Math.Cos(tilt) * Math.Cos(elevation)));
        }

        public WillowAtlasGenerator(int seed = 73, int height = 60, int stems = 7, int spacing = 5)
        {
            for (tile = 0; tile < 16; tile++)
            {
                var rng = new Random(seed + tile * 7919);
                int count = stems + rng.Next(-1, 2);
                double lean = rng.Next(-3, 4);
                for (int j = 0; j < count; j++)
                {
                    double fan = (j % 2 == 0 ? -1 : 1) * (1 - j / (double)count);
                    int h = (int)(height * (.72 + .09 * (tile / 4)) *
                        (1 - .25 * Math.Abs(fan))) - rng.Next(6);
                    double curve = rng.Next(-2, 3);
                    int side = rng.Next(2) * 2 - 1;
                    int next = h / 3 + rng.Next(5);
                    for (int y = 0; y <= h; y++)
                    {
                        double t = y / (double)h;
                        int x = 20 + (int)Math.Round(fan * (3 + 11*t*t) + lean*t + curve*Math.Sin(t*3.14));
                        Pixel(x-1,y,0,-.8,0);
                        Pixel(x,y,j < 2 ? 1 : y < 5 ? 1 : 2,0,.08);
                        if (t < .65) Pixel(x+1,y,j < 2 ? 2 : 3,.7,.12);
                        if (y < next && y != h) continue;
                        next = y + spacing + rng.Next(-1, 2);
                        side = -side;
                        int length = y == h ? 3 : rng.Next(4,8);
                        int shade = (j < 2 ? 6 : 7) + rng.Next(2);
                        for (int k = 0; k < length; k++)
                        {
                            int u = x + side * k;
                            int v = y + (y == h ? k : (int)Math.Round(k*.92 - .12*k*k));
                            Pixel(u,v-1,5,side*.5,.12);
                            Pixel(u,v,shade,side*.6,.4);
                            if (k > 0 && k < length-1) Pixel(u,v+1,shade+1,side*.4,.95);
                        }
                    }
                }
            }
        }
    }
}
