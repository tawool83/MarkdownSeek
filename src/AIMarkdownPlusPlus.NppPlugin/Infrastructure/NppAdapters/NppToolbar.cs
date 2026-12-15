using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Kbg.NppPluginNET.PluginInfrastructure;

namespace AIMarkdownPlusPlus.Infrastructure.NppAdapters
{
    /// <summary>도구 모음 단추의 그림. 모듈 이름으로 고른다.</summary>
    internal enum ToolbarGlyph
    {
        None,
        Preview,
        Search,
        Sample,
    }

    /// <summary>
    /// Notepad++ 도구 모음에 메뉴 명령의 단추를 붙인다. NPPN_TBMODIFICATION 알림 안에서만 붙일 수 있고,
    /// 한 번 붙인 단추는 Notepad++가 꺼질 때까지 뗄 수 없다. 그래서 설정은 다시 시작해야 적용된다.
    /// 그림은 파일 없이 코드로 그린다: 표준 아이콘(색, 16px 알파 비트맵), Fluent 밝은 테마(검정), Fluent 어두운 테마(흰색).
    /// </summary>
    internal static class NppToolbar
    {
        public static ToolbarGlyph GlyphFor(string moduleName)
        {
            switch (moduleName)
            {
                case "viewer": return ToolbarGlyph.Preview;
                case "search": return ToolbarGlyph.Search;
                default: return ToolbarGlyph.None;
            }
        }

        /// <summary>commandIndex 번째 메뉴 명령의 단추를 붙인다.</summary>
        public static void Add(int commandIndex, ToolbarGlyph glyph)
        {
            if (glyph == ToolbarGlyph.None) return;

            var icons = new toolbarIcons
            {
                hToolbarBmp = DrawBitmap(glyph),
                hToolbarIcon = DrawIcon(glyph, Color.FromArgb(32, 32, 32)),
                hToolbarIconDarkMode = DrawIcon(glyph, Color.FromArgb(240, 240, 240)),
            };

            // 핸들은 Notepad++가 쓰는 동안 살아 있어야 하므로 지우지 않는다. 구조체 메모리만 돌려준다.
            IntPtr pointer = Marshal.AllocHGlobal(Marshal.SizeOf(icons));
            try
            {
                Marshal.StructureToPtr(icons, pointer, false);
                Win32.SendMessage(NppSession.Handle, (uint)NppMsg.NPPM_ADDTOOLBARICON_FORDARKMODE,
                    NppSession.CommandId(commandIndex), pointer);
            }
            finally
            {
                Marshal.FreeHGlobal(pointer);
            }
        }

        /// <summary>
        /// 표준 아이콘 세트용 16px 비트맵. Notepad++는 이 비트맵에 마스크 색을 쓰지 않으므로
        /// 알파가 있는 32비트 DIB(미리 곱한 알파)로 만들어 바탕을 투명하게 한다.
        /// </summary>
        internal static IntPtr DrawBitmap(ToolbarGlyph glyph)
        {
            using (var bitmap = new Bitmap(16, 16, PixelFormat.Format32bppPArgb))
            {
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    graphics.Clear(Color.Transparent);
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    Draw(graphics, 16, glyph, StandardColor(glyph));
                }
                return ToAlphaDib(bitmap);
            }
        }

        private static Color StandardColor(ToolbarGlyph glyph)
        {
            switch (glyph)
            {
                case ToolbarGlyph.Preview: return Color.FromArgb(37, 99, 168);
                case ToolbarGlyph.Search: return Color.FromArgb(46, 125, 50);
                default: return Color.FromArgb(196, 98, 16);
            }
        }

        private static IntPtr ToAlphaDib(Bitmap bitmap)
        {
            var header = new BitmapInfoHeader
            {
                Size = Marshal.SizeOf(typeof(BitmapInfoHeader)),
                Width = bitmap.Width,
                Height = -bitmap.Height, // 위에서 아래로
                Planes = 1,
                BitCount = 32,
            };
            IntPtr bits;
            IntPtr dib = CreateDIBSection(IntPtr.Zero, ref header, 0, out bits, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero) return IntPtr.Zero;

            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                var buffer = new byte[data.Stride * bitmap.Height];
                Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);
                Marshal.Copy(buffer, 0, bits, buffer.Length);
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
            return dib;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfoHeader
        {
            public int Size;
            public int Width;
            public int Height;
            public short Planes;
            public short BitCount;
            public int Compression;
            public int SizeImage;
            public int XPelsPerMeter;
            public int YPelsPerMeter;
            public int ClrUsed;
            public int ClrImportant;
        }

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfoHeader header, uint usage,
            out IntPtr bits, IntPtr section, uint offset);

        internal static IntPtr DrawIcon(ToolbarGlyph glyph, Color color)
        {
            using (var bitmap = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            {
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    graphics.Clear(Color.Transparent);
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    Draw(graphics, 32, glyph, color);
                }
                return bitmap.GetHicon();
            }
        }

        /// <summary>16칸 격자에 그리고 size에 맞춰 늘린다.</summary>
        private static void Draw(Graphics graphics, float size, ToolbarGlyph glyph, Color color)
        {
            float u = size / 16f;
            using (var pen = new Pen(color, u * (size > 16 ? 1.5f : 1f)) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                if (glyph == ToolbarGlyph.Preview)
                {
                    // Markdown 표시: 테두리 상자 안에 M과 아래 화살표
                    graphics.DrawRectangle(pen, 0.5f * u, 3f * u, 14.5f * u, 10f * u);
                    graphics.DrawLines(pen, new[]
                    {
                        new PointF(3f * u, 10.5f * u), new PointF(3f * u, 5.5f * u), new PointF(5f * u, 7.5f * u),
                        new PointF(7f * u, 5.5f * u), new PointF(7f * u, 10.5f * u),
                    });
                    graphics.DrawLine(pen, 11f * u, 5.5f * u, 11f * u, 10.5f * u);
                    graphics.DrawLines(pen, new[]
                    {
                        new PointF(9f * u, 8.5f * u), new PointF(11f * u, 10.5f * u), new PointF(13f * u, 8.5f * u),
                    });
                }
                else if (glyph == ToolbarGlyph.Sample)
                {
                    // 접힌 귀퉁이가 있는 문서와 그 안의 "#"(제목 줄)과 글줄
                    graphics.DrawLines(pen, new[]
                    {
                        new PointF(10f * u, 0.5f * u), new PointF(2.5f * u, 0.5f * u), new PointF(2.5f * u, 15.5f * u),
                        new PointF(13.5f * u, 15.5f * u), new PointF(13.5f * u, 4f * u), new PointF(10f * u, 0.5f * u),
                        new PointF(10f * u, 4f * u), new PointF(13.5f * u, 4f * u),
                    });
                    graphics.DrawLine(pen, 5f * u, 6f * u, 8f * u, 6f * u);
                    graphics.DrawLine(pen, 5f * u, 9f * u, 11f * u, 9f * u);
                    graphics.DrawLine(pen, 5f * u, 12f * u, 11f * u, 12f * u);
                }
                else
                {
                    // 돋보기
                    graphics.DrawEllipse(pen, 1.5f * u, 1.5f * u, 9f * u, 9f * u);
                    using (var handle = new Pen(color, pen.Width * 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        graphics.DrawLine(handle, 10f * u, 10f * u, 14f * u, 14f * u);
                    }
                }
            }
        }
    }
}
