using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;

namespace Smellyriver.TankInspector.Export
{
    /// <summary>Lays out the armour views of a tank (each a transparent-background render) into one labelled picture.</summary>
    internal sealed class ArmourSheet
    {
        public sealed class View
        {
            public string Label;
            public byte[] Pixels;   // BGRA, transparent background
            public int Width, Height;
        }

        public sealed class ColorStop
        {
            public double Offset;
            public Color Color;
        }

        public string Title;
        public string Subtitle;
        public List<View> Views = new List<View>();
        public List<ColorStop> RegularStops = new List<ColorStop>();
        public List<ColorStop> SpacedStops = new List<ColorStop>();
        public double ThinnestArmor, ThickestArmor, ThinnestSpaced, ThickestSpaced;
        /// <summary>Live armour colours (penetration chance) instead of thickness.</summary>
        public bool IsLive;
        public string LiveShellText;

        private static readonly Color Background = Color.FromArgb(0x16, 0x19, 0x1D);

        public void Save(string filename, int columns = 3)
        {
            const int cellWidth = 1000, cellHeight = 640, header = 130, footer = 150, padding = 30, labelHeight = 44;
            var rows = (int)Math.Ceiling(this.Views.Count / (double)columns);
            var width = columns * cellWidth;
            var height = header + rows * cellHeight + footer;

            // crop every view to the tank, then one scale for all views so their sizes compare
            var crops = new List<Tuple<View, byte[], int, int>>();
            foreach (var view in this.Views)
            {
                if (view?.Pixels == null)
                {
                    crops.Add(null);
                    continue;
                }
                PhotoComposer.EnsureTransparentBackground(view.Pixels, view.Width, view.Height);
                if (!PhotoComposer.TryGetContentBounds(view.Pixels, view.Width, view.Height, 4, out var l, out var t, out var r, out var b))
                {
                    crops.Add(null);
                    continue;
                }
                var cw = r - l + 1;
                var ch = b - t + 1;
                crops.Add(Tuple.Create(view, PhotoComposer.Crop(view.Pixels, view.Width, l, t, cw, ch), cw, ch));
            }
            var available = crops.Where(c => c != null).ToList();
            var scale = available.Count == 0
                ? 1.0
                : available.Min(c => Math.Min((cellWidth - 2.0 * padding) / c.Item3, (cellHeight - labelHeight - 2.0 * padding) / c.Item4));
            scale = Math.Min(scale, 1.5);

            using (var sheet = new Bitmap(width, height, PixelFormat.Format32bppArgb))
            using (var g = System.Drawing.Graphics.FromImage(sheet))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Background);

                using (var titleFont = new Font("Segoe UI", 34, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var subFont = new Font("Segoe UI", 18, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var labelFont = new Font("Segoe UI", 20, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var white = new SolidBrush(Color.FromArgb(0xF0, 0xF2, 0xF4)))
                using (var grey = new SolidBrush(Color.FromArgb(0x9A, 0xA0, 0xA8)))
                using (var accent = new SolidBrush(Color.FromArgb(0xE0, 0x66, 0x2A)))
                using (var cellBrush = new SolidBrush(Color.FromArgb(0x1E, 0x22, 0x27)))
                using (var linePen = new Pen(Color.FromArgb(0x5A, 0x3A, 0x28), 2))
                {
                    g.DrawString(this.Title ?? "", titleFont, white, padding, 28);
                    g.DrawString(this.Subtitle ?? "", subFont, grey, padding + 2, 80);
                    var credit = "Tank Inspector";
                    var creditSize = g.MeasureString(credit, labelFont);
                    g.DrawString(credit, labelFont, accent, width - padding - creditSize.Width, 44);
                    g.DrawLine(linePen, padding, header - 12, width - padding, header - 12);

                    for (var i = 0; i < crops.Count; ++i)
                    {
                        var cx = (i % columns) * cellWidth;
                        var cy = header + (i / columns) * cellHeight;
                        g.FillRectangle(cellBrush, cx + 10, cy + 6, cellWidth - 20, cellHeight - 16);
                        g.DrawString(this.Views[i]?.Label ?? "", labelFont, white, cx + 26, cy + 16);

                        var crop = crops[i];
                        if (crop == null)
                            continue;
                        using (var image = ToBitmap(crop.Item2, crop.Item3, crop.Item4))
                        {
                            var w = (float)(crop.Item3 * scale);
                            var h = (float)(crop.Item4 * scale);
                            var x = cx + (cellWidth - w) / 2f;
                            var y = cy + labelHeight + (cellHeight - labelHeight - h) / 2f;
                            g.DrawImage(image, x, y, w, h);
                        }
                    }

                    this.DrawLegend(g, padding, header + rows * cellHeight + 20, width - 2 * padding, subFont, labelFont, white, grey);
                }

                sheet.Save(filename, ImageFormat.Png);
            }
        }

        private void DrawLegend(System.Drawing.Graphics g, int x, int y, int width, Font font, Font bold, Brush white, Brush grey)
        {
            if (this.IsLive)
            {
                g.DrawString("Live armour" + (string.IsNullOrEmpty(this.LiveShellText) ? "" : ": " + this.LiveShellText), bold, white, x, y);
                var items = new[]
                {
                    Tuple.Create(Color.FromArgb(0x0D, 0xB8, 0x1F), "Pens"),
                    Tuple.Create(Color.FromArgb(0xF2, 0xD8, 0x1C), "50/50"),
                    Tuple.Create(Color.FromArgb(0xE0, 0x1E, 0x1E), "No pen"),
                    Tuple.Create(Color.FromArgb(0xEB, 0x1F, 0xD9), "Ricochet"),
                    Tuple.Create(Color.FromArgb(0x00, 0xB3, 0xFF), "Spaced armour / tracks"),
                };
                var px = x;
                foreach (var item in items)
                {
                    using (var b = new SolidBrush(item.Item1))
                        g.FillRectangle(b, px, y + 44, 26, 26);
                    g.DrawString(item.Item2, font, white, px + 34, y + 45);
                    px += 60 + (int)g.MeasureString(item.Item2, font).Width;
                }
                g.DrawString("Penetration chance from the angle shown in each view.", font, grey, x, y + 86);
                return;
            }

            var barWidth = Math.Min(900, width / 2 - 80);
            this.DrawBar(g, x, y, barWidth, "Armour", this.RegularStops, this.ThinnestArmor, this.ThickestArmor, font, bold, white, grey);
            if (this.ThickestSpaced > 0)
                this.DrawBar(g, x + width / 2, y, barWidth, "Spaced armour", this.SpacedStops, this.ThinnestSpaced, this.ThickestSpaced, font, bold, white, grey);
        }

        private void DrawBar(System.Drawing.Graphics g, int x, int y, int width, string label, List<ColorStop> stops, double min, double max,
                             Font font, Font bold, Brush white, Brush grey)
        {
            g.DrawString(label, bold, white, x, y);
            var rect = new Rectangle(x, y + 44, width, 30);
            if (stops != null && stops.Count >= 2)
            {
                using (var brush = new LinearGradientBrush(rect, Color.Black, Color.Black, LinearGradientMode.Horizontal))
                {
                    var colors = new List<Color>();
                    var positions = new List<float>();
                    foreach (var stop in stops.OrderBy(st => st.Offset))
                    {
                        var position = (float)Math.Max(0, Math.Min(1, stop.Offset));
                        if (positions.Count > 0 && position <= positions[positions.Count - 1])
                            continue;   // GDI+ wants strictly increasing positions
                        if (positions.Count == 0 && position > 0)
                        {
                            colors.Add(stop.Color);
                            positions.Add(0f);
                        }
                        colors.Add(stop.Color);
                        positions.Add(position);
                    }
                    if (positions[positions.Count - 1] < 1f)
                    {
                        colors.Add(colors[colors.Count - 1]);
                        positions.Add(1f);
                    }
                    var blend = new ColorBlend(colors.Count) { Colors = colors.ToArray(), Positions = positions.ToArray() };
                    brush.InterpolationColors = blend;
                    g.FillRectangle(brush, rect);
                }
            }
            using (var border = new Pen(Color.FromArgb(0x4A, 0x50, 0x58)))
                g.DrawRectangle(border, rect);
            g.DrawString($"{min:0} mm", font, grey, x, y + 80);
            var maxText = $"{max:0} mm";
            g.DrawString(maxText, font, grey, x + width - g.MeasureString(maxText, font).Width, y + 80);
        }

        private static Bitmap ToBitmap(byte[] bgra, int width, int height)
        {
            var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            for (var y = 0; y < height; ++y)
                Marshal.Copy(bgra, y * width * 4, data.Scan0 + y * data.Stride, width * 4);
            bitmap.UnlockBits(data);
            return bitmap;
        }
    }
}
