using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

public static class IconGen
{
    public static int Main(string[] args)
    {
        if (args.Length < 1)
        {
            Console.Error.WriteLine("Usage: IconGen <repoRoot>");
            return 1;
        }
        string root = args[0];
        string buildDir = Path.Combine(root, "build");
        string assetsDir = Path.Combine(root, "docs", "assets");
        Directory.CreateDirectory(buildDir);
        Directory.CreateDirectory(assetsDir);

        // Windows app icon & docs PNG
        using (Bitmap bmp512 = RenderIcon(512, false))
        {
            bmp512.Save(Path.Combine(assetsDir, "icon.png"), ImageFormat.Png);
            SaveIco(Path.Combine(buildDir, "icon.ico"), false);
            SaveAndroidMipmaps(Path.Combine(root, "android", "studio", "res"), false);
            SaveAndroidMipmaps(Path.Combine(root, "android", "runtime", "res"), false);
        }

        // Setup installer icon
        using (Bitmap setup512 = RenderIcon(512, true))
        {
            setup512.Save(Path.Combine(assetsDir, "setup-icon.png"), ImageFormat.Png);
            SaveIco(Path.Combine(buildDir, "setup.ico"), true);
        }

        Console.WriteLine("Icons generated successfully.");
        return 0;
    }

    private static void SaveAndroidMipmaps(string resDir, bool isSetup)
    {
        var specs = new KeyValuePair<string, int>[]
        {
            new KeyValuePair<string, int>("mipmap-mdpi", 48),
            new KeyValuePair<string, int>("mipmap-hdpi", 72),
            new KeyValuePair<string, int>("mipmap-xhdpi", 96),
            new KeyValuePair<string, int>("mipmap-xxhdpi", 144),
            new KeyValuePair<string, int>("mipmap-xxxhdpi", 192)
        };
        foreach (var sp in specs)
        {
            string dir = Path.Combine(resDir, sp.Key);
            Directory.CreateDirectory(dir);
            using (Bitmap b = RenderIcon(sp.Value, isSetup))
            {
                b.Save(Path.Combine(dir, "ic_launcher.png"), ImageFormat.Png);
            }
        }
    }

    private static void SaveIco(string path, bool isSetup)
    {
        int[] sizes = new int[] { 16, 24, 32, 48, 64, 128, 256 };
        List<byte[]> pngs = new List<byte[]>();
        foreach (int sz in sizes)
        {
            using (Bitmap b = RenderIcon(sz, isSetup))
            using (MemoryStream ms = new MemoryStream())
            {
                b.Save(ms, ImageFormat.Png);
                pngs.Add(ms.ToArray());
            }
        }

        using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
        using (BinaryWriter bw = new BinaryWriter(fs))
        {
            bw.Write((short)0);
            bw.Write((short)1);
            bw.Write((short)sizes.Length);
            int offset = 6 + sizes.Length * 16;
            for (int i = 0; i < sizes.Length; i++)
            {
                int sz = sizes[i];
                bw.Write((byte)(sz >= 256 ? 0 : sz));
                bw.Write((byte)(sz >= 256 ? 0 : sz));
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((short)1);
                bw.Write((short)32);
                bw.Write(pngs[i].Length);
                bw.Write(offset);
                offset += pngs[i].Length;
            }
            for (int i = 0; i < pngs.Count; i++)
            {
                bw.Write(pngs[i]);
            }
        }
    }

    public static Bitmap RenderIcon(int size, bool isSetup)
    {
        Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            float s = size / 512f;
            float pad = 22f * s;
            float rectW = size - pad * 2f;
            float radius = 118f * s;

            // 1. Squircle background (deep midnight emerald slate)
            using (GraphicsPath bgPath = RoundedRect(pad, pad, rectW, rectW, radius))
            {
                using (LinearGradientBrush bgBrush = new LinearGradientBrush(
                    new PointF(0, 0), new PointF(size, size),
                    Color.FromArgb(255, 16, 30, 34),
                    Color.FromArgb(255, 9, 17, 19)))
                {
                    g.FillPath(bgBrush, bgPath);
                }

                // Subtle radial emerald glow behind Android symbol
                using (GraphicsPath glowPath = new GraphicsPath())
                {
                    glowPath.AddEllipse(170f * s, 95f * s, 320f * s, 320f * s);
                    using (PathGradientBrush pgb = new PathGradientBrush(glowPath))
                    {
                        pgb.CenterColor = Color.FromArgb(75, 16, 185, 129);
                        pgb.SurroundColors = new Color[] { Color.FromArgb(0, 16, 185, 129) };
                        g.SetClip(bgPath);
                        g.FillPath(pgb, glowPath);
                        g.ResetClip();
                    }
                }

                // Top specular glass rim
                using (LinearGradientBrush rimBrush = new LinearGradientBrush(
                    new PointF(0, pad), new PointF(0, size - pad),
                    Color.FromArgb(110, 167, 243, 208),
                    Color.FromArgb(24, 255, 255, 255)))
                using (Pen rimPen = new Pen(rimBrush, Math.Max(1.2f, 5f * s)))
                {
                    g.DrawPath(rimPen, bgPath);
                }
            }

            // 2. Left side: Code document card with </> glyph
            float docX = 76f * s;
            float docY = 148f * s;
            float docW = 142f * s;
            float docH = 204f * s;
            float fold = 38f * s;

            using (GraphicsPath docPath = new GraphicsPath())
            {
                float r = 20f * s;
                docPath.AddArc(docX, docY, r * 2, r * 2, 180, 90);
                docPath.AddLine(docX + r, docY, docX + docW - fold, docY);
                docPath.AddLine(docX + docW - fold, docY, docX + docW, docY + fold);
                docPath.AddLine(docX + docW, docY + fold, docX + docW, docY + docH - r);
                docPath.AddArc(docX + docW - r * 2, docY + docH - r * 2, r * 2, r * 2, 0, 90);
                docPath.AddArc(docX, docY + docH - r * 2, r * 2, r * 2, 90, 90);
                docPath.CloseFigure();

                using (LinearGradientBrush docBrush = new LinearGradientBrush(
                    new PointF(docX, docY), new PointF(docX + docW, docY + docH),
                    Color.FromArgb(255, 244, 249, 252),
                    Color.FromArgb(255, 209, 224, 232)))
                {
                    g.FillPath(docBrush, docPath);
                }
            }

            // Document folded corner
            using (GraphicsPath foldPath = new GraphicsPath())
            {
                foldPath.AddPolygon(new PointF[]
                {
                    new PointF(docX + docW - fold, docY),
                    new PointF(docX + docW, docY + fold),
                    new PointF(docX + docW - fold, docY + fold)
                });
                using (SolidBrush foldBrush = new SolidBrush(Color.FromArgb(255, 160, 186, 198)))
                {
                    g.FillPath(foldBrush, foldPath);
                }
            }

            // </> vector strokes inside document
            float cx = docX + docW * 0.5f;
            float cy = docY + docH * 0.57f;
            using (Pen codePen = new Pen(Color.FromArgb(255, 17, 46, 48), Math.Max(1.8f, 12f * s)))
            {
                codePen.StartCap = LineCap.Round;
                codePen.EndCap = LineCap.Round;
                codePen.LineJoin = LineJoin.Round;
                // <
                g.DrawLines(codePen, new PointF[]
                {
                    new PointF(cx - 26f * s, cy - 22f * s),
                    new PointF(cx - 46f * s, cy),
                    new PointF(cx - 26f * s, cy + 22f * s)
                });
                // >
                g.DrawLines(codePen, new PointF[]
                {
                    new PointF(cx + 26f * s, cy - 22f * s),
                    new PointF(cx + 46f * s, cy),
                    new PointF(cx + 26f * s, cy + 22f * s)
                });
                // /
                g.DrawLine(codePen, cx + 8f * s, cy - 28f * s, cx - 8f * s, cy + 28f * s);
            }

            // 3. Center transition arrow (teal -> bright emerald)
            float ax = 230f * s;
            float ay = 256f * s;
            using (GraphicsPath arr = new GraphicsPath())
            {
                arr.AddPolygon(new PointF[]
                {
                    new PointF(ax, ay - 15f * s),
                    new PointF(ax + 34f * s, ay - 15f * s),
                    new PointF(ax + 34f * s, ay - 33f * s),
                    new PointF(ax + 70f * s, ay),
                    new PointF(ax + 34f * s, ay + 33f * s),
                    new PointF(ax + 34f * s, ay + 15f * s),
                    new PointF(ax, ay + 15f * s)
                });
                using (LinearGradientBrush arrBrush = new LinearGradientBrush(
                    new PointF(ax, ay), new PointF(ax + 72f * s, ay),
                    Color.FromArgb(255, 56, 189, 248),
                    Color.FromArgb(255, 16, 185, 129)))
                {
                    g.FillPath(arrBrush, arr);
                }
            }

            // 4. Right side: Sleek Android robot + package shield
            float rx = 376f * s;
            float headY = 236f * s;
            float headR = 54f * s;

            // Antennae
            using (Pen antPen = new Pen(Color.FromArgb(255, 52, 211, 153), Math.Max(1.6f, 10f * s)))
            {
                antPen.StartCap = LineCap.Round;
                antPen.EndCap = LineCap.Round;
                g.DrawLine(antPen, rx - 24f * s, headY - 40f * s, rx - 40f * s, headY - 68f * s);
                g.DrawLine(antPen, rx + 24f * s, headY - 40f * s, rx + 40f * s, headY - 68f * s);
            }

            // Head dome
            using (GraphicsPath headPath = new GraphicsPath())
            {
                headPath.AddPie(rx - headR, headY - headR, headR * 2f, headR * 2f, 180, 180);
                headPath.CloseFigure();
                using (LinearGradientBrush headBrush = new LinearGradientBrush(
                    new PointF(rx - headR, headY - headR), new PointF(rx + headR, headY + 20f * s),
                    Color.FromArgb(255, 110, 231, 183),
                    Color.FromArgb(255, 16, 185, 129)))
                {
                    g.FillPath(headBrush, headPath);
                }
            }

            // Eyes
            using (SolidBrush eyeBrush = new SolidBrush(Color.FromArgb(255, 9, 22, 20)))
            {
                float er = 7.5f * s;
                g.FillEllipse(eyeBrush, rx - 24f * s - er, headY - 22f * s - er, er * 2f, er * 2f);
                g.FillEllipse(eyeBrush, rx + 24f * s - er, headY - 22f * s - er, er * 2f, er * 2f);
            }

            // Lower stylized isometric package/body cube
            using (GraphicsPath bodyPath = new GraphicsPath())
            {
                bodyPath.AddPolygon(new PointF[]
                {
                    new PointF(rx - 56f * s, headY + 12f * s),
                    new PointF(rx, headY + 34f * s),
                    new PointF(rx + 56f * s, headY + 12f * s),
                    new PointF(rx + 56f * s, headY + 102f * s),
                    new PointF(rx, headY + 128f * s),
                    new PointF(rx - 56f * s, headY + 102f * s)
                });
                using (LinearGradientBrush bodyBrush = new LinearGradientBrush(
                    new PointF(rx - 56f * s, headY + 12f * s), new PointF(rx + 56f * s, headY + 128f * s),
                    Color.FromArgb(255, 52, 211, 153),
                    Color.FromArgb(255, 5, 150, 105)))
                {
                    g.FillPath(bodyBrush, bodyPath);
                }
            }

            // Subtle right-side shading on package cube
            using (GraphicsPath shadePath = new GraphicsPath())
            {
                shadePath.AddPolygon(new PointF[]
                {
                    new PointF(rx, headY + 34f * s),
                    new PointF(rx + 56f * s, headY + 12f * s),
                    new PointF(rx + 56f * s, headY + 102f * s),
                    new PointF(rx, headY + 128f * s)
                });
                using (SolidBrush shadeBrush = new SolidBrush(Color.FromArgb(55, 0, 0, 0)))
                {
                    g.FillPath(shadeBrush, shadePath);
                }
            }

            // Optional Setup installer badge (bottom-right crisp emerald circle with down arrow)
            if (isSetup)
            {
                float bx = 392f * s;
                float by = 396f * s;
                float br = 86f * s;
                using (SolidBrush badgeBg = new SolidBrush(Color.FromArgb(255, 16, 185, 129)))
                {
                    g.FillEllipse(badgeBg, bx - br, by - br, br * 2f, br * 2f);
                }
                using (Pen badgeRim = new Pen(Color.FromArgb(255, 11, 17, 16), Math.Max(1.5f, 12f * s)))
                {
                    g.DrawEllipse(badgeRim, bx - br, by - br, br * 2f, br * 2f);
                }
                using (Pen dlPen = new Pen(Color.FromArgb(255, 4, 34, 22), Math.Max(2f, 16f * s)))
                {
                    dlPen.StartCap = LineCap.Round;
                    dlPen.EndCap = LineCap.Round;
                    dlPen.LineJoin = LineJoin.Round;
                    g.DrawLine(dlPen, bx, by - 36f * s, bx, by + 26f * s);
                    g.DrawLines(dlPen, new PointF[]
                    {
                        new PointF(bx - 28f * s, by + 2f * s),
                        new PointF(bx, by + 32f * s),
                        new PointF(bx + 28f * s, by + 2f * s)
                    });
                }
            }
        }
        return bmp;
    }

    private static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
    {
        GraphicsPath p = new GraphicsPath();
        float d = r * 2f;
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
