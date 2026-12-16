using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria.GameContent;

namespace TerrariaInGameWiki.UI;

/// <summary>A small, static night landscape for the index. One texture per graphics device.</summary>
internal static class WikiHorizon
{
    private const int W = 488, H = 64;
    private static Texture2D? dusk;

    public static void Clear()
    {
        dusk?.Dispose();
        dusk = null;
    }

    public static void Draw(SpriteBatch batch, Rectangle target, int textWidth)
    {
        float alpha=VanillaWikiTheme.SurfaceAlpha;
        if(alpha<=0)return;
        if (dusk is null || dusk.IsDisposed || dusk.GraphicsDevice != batch.GraphicsDevice)
        {
            Clear();
            dusk = Create(batch.GraphicsDevice);
        }
        // Keep the skyline at its native aspect ratio. Crop from the left as the panel narrows.
        int width = Math.Min(target.Width, target.Height * W / H);
        int pixels = Math.Clamp((int)Math.Round(width * (double)H / target.Height), 1, W);
        Color shade = new(21, 32, 71);
        Texture2D px = TextureAssets.MagicPixel.Value;
        if (width < target.Width)
            batch.Draw(px, new Rectangle(target.X, target.Y, target.Width - width, target.Height), shade*alpha);
        batch.Draw(dusk, new Rectangle(target.Right - width, target.Y, width, target.Height),
            new Rectangle(W - pixels, 0, pixels, H), Color.White*alpha);

        int solid = Math.Clamp(textWidth - 14, 0, target.Width);
        int fade = Math.Min(target.Width - solid, 138);
        batch.Draw(px, new Rectangle(target.X, target.Y, solid, target.Height), shade * (.82f*alpha));
        for (int i = 0; i < 24 && fade > 0; i++)
        {
            int start = fade * i / 24, end = fade * (i + 1) / 24;
            if (end > start)
                batch.Draw(px, new Rectangle(target.X + solid + start, target.Y, end - start, target.Height),
                    shade * (.82f * alpha * (1f - (i + .5f) / 24f)));
        }
    }

    private static Texture2D Create(GraphicsDevice device)
    {
        var rng = new Random(472);
        var art = new Color[W * H];
        void Pixel(int x, int y, Color c)
        {
            if ((uint)x < W && (uint)y < H) art[x + y * W] = c;
        }
        void Rect(int x, int y, int w, int h, Color c)
        {
            for (int j = y; j < y + h; j++)
                for (int i = x; i < x + w; i++) Pixel(i, j, c);
        }
        void Halo(int x, int y, int radius, Color c, float amount)
        {
            for (int v = Math.Max(0,y-radius); v <= Math.Min(H-1,y+radius); v++)
                for (int u = Math.Max(0,x-radius); u <= Math.Min(W-1,x+radius); u++)
                {
                    float d = MathF.Sqrt((u-x)*(u-x)+(v-y)*(v-y))/radius;
                    float f = Math.Max(0, 1-d);
                    art[u+W*v] = Color.Lerp(art[u+W*v], c, f*f*amount);
                }
        }
        // Starlight above the lavender ridge.
        for (int y = 0; y < H; y++)
        {
            Color sky = y <= 30 ? Color.Lerp(new(17,25,66), new(72,84,159), y/30f)
                : Color.Lerp(new(72,84,159), new(255,159,143), Math.Min(1,(y-30)/20f));
            for (int x = 0; x < W; x++)
                Pixel(x,y,Color.Lerp(new(21,32,71), sky, Math.Min(1,x/290f)));
        }
        for (int i = 0; i < 160; i++)
        {
            int x = rng.Next(32,W), y = rng.Next(1,36);
            Color c = Color.Lerp(new(90,126,201),new(255,248,200),(float)rng.NextDouble());
            if (i%16 == 0)
            {
                Halo(x,y,5,c,.45f);
                Rect(x-1,y,3,1,c);
                Rect(x,y-1,1,3,c);
            }
            Pixel(x,y,c);
        }
        Halo(388,18,42,new(108,213,255),.57f);
        Halo(388,18,18,new(234,255,255),.67f);
        for(int x=-9;x<=9;x++) for(int y=-9;y<=9;y++)
        {
            if(x*x+y*y>81)continue;
            int rim=(x-4)*(x-4)+(y+4)*(y+4);
            Pixel(388+x,18+y,rim>68?new(255,247,202):new(166,207,233));
        }
        for(int i=0;i<21;i++)
        {
            int x=rng.Next(208,W), y=rng.Next(23,41);
            Color c=Color.Lerp(art[x+y*W],new(252,178,186),.36f);
            Rect(x,y,rng.Next(9,28),1,c);
            Rect(x+5,y-1,rng.Next(2,13),1,c);
        }

        void Pine(int x,int bottom,int height,Color color)
        {
            Rect(x,bottom-height,1,height,color);
            for(int j=2;j<height-2;j++)
            {
                int half=(int)(j*.24f)+1-j%4/2;
                Rect(x-half,bottom-height+j,2*half+1,1,color);
                if (j%4==0) Pixel(x-half-1,bottom-height+j+1,color);
            }
        }
        for (int layer=0;layer<3;layer++)
        {
            Color c=layer switch{0=>new(74,79,148),1=>new(50,69,132),_=>new(32,52,103)};
            int start=0;
            while(start<W)
            {
                int end=start+rng.Next(18,47);
                int peak=rng.Next(6,16);
                for(int x=start;x<end && x<W;x++)
                {
                    float slope=Math.Abs((x-start)*2f/(end-start)-1);
                    int y=47+layer*6-(int)((1-slope)*peak)+rng.Next(2);
                    Rect(x,y,1,H-y,c);
                    if(layer>0 && rng.Next(5)==0)Pine(x,y+2,rng.Next(4,12),c);
                }
                start=end;
            }
        }
        Color ink=new(15,24,55),leaf=new(23,55,81);
        for(int x=0;x<W;x++)
        {
            int y=54+(int)(Math.Sin(x*.056)*4);
            if(x>=391 && x<457)y=51;
            Rect(x,y,1,H-y,ink);
            Rect(x,y,1,rng.Next(1,3),new(38,97,111));
            if(rng.Next(8)==0 && (x<371 || x>454))Pine(x,y+3,rng.Next(12,30),leaf);
            if(rng.Next(5)==0)Pixel(x,y+rng.Next(3,9),new(44,49,86));
        }
        foreach(int x in new[]{276,287,328,338,354,362,458,472,482})
            Pine(x,59,rng.Next(21,44),ink);

        // Timber cabin with a chimney and two lit windows.
        Rect(406,34,38,18,ink);
        for(int y=37;y<50;y+=2)Rect(408,y,34,1,new(72,52,74));
        Rect(433,21,5,13,ink);
        Rect(432,20,7,2,new(71,56,88));
        for (int j=0;j<14;j++)
        {
            int w=3+j*3/2;
            Rect(424-w,22+j,w*2+1,1,ink);
            if(j>1)Rect(425-w,22+j,w*2-1,1,j%3==0?new(82,54,84):new(151,74,89));
            Pixel(424-w,22+j,new(221,137,121));
        }
        Rect(401,36,47,2,ink);
        Rect(421,40,7,11,ink);
        Rect(422,41,5,10,new(116,65,60));
        Pixel(426,46,new(255,210,109));
        foreach(int x in new[]{411,432})
        {
            Halo(x+3,44,12,new(255,131,32),.55f);
            Rect(x,40,7,7,new(253,176,82));
            Rect(x,40,7,2,new(255,235,146));
            Rect(x+3,40,1,7,new(94,54,61));
            Rect(x,43,7,1,new(94,54,61));
        }
        for(int i=0;i<18;i++)Pixel(397+rng.Next(56),54+rng.Next(9),new(46,54,83));
        var result=new Texture2D(device,W,H,false,SurfaceFormat.Color);
        result.SetData(art);
        return result;
    }
}
