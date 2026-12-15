using System;
using System.Drawing;
using AIMarkdownPlusPlus.Infrastructure.NppAdapters;
using AIMarkdownPlusPlus.Infrastructure.Settings;
using Xunit;

namespace AIMarkdownPlusPlus.NppPlugin.Tests
{
    public class ToolbarTests
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct BITMAP
        {
            public int Type;
            public int Width;
            public int Height;
            public int WidthBytes;
            public ushort Planes;
            public ushort BitsPixel;
            public IntPtr Bits;
        }

        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern int GetObject(IntPtr handle, int size, ref BITMAP bitmap);

        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr handle);

        [Fact]
        public void Each_panel_module_has_a_toolbar_picture()
        {
            Assert.Equal(ToolbarGlyph.Preview, NppToolbar.GlyphFor("viewer"));
            Assert.Equal(ToolbarGlyph.Search, NppToolbar.GlyphFor("search"));
            Assert.Equal(ToolbarGlyph.None, NppToolbar.GlyphFor("other"));
        }

        [Theory]
        [InlineData("viewer")]
        [InlineData("search")]
        public void The_pictures_are_drawn_without_files(string module)
        {
            ToolbarGlyph glyph = NppToolbar.GlyphFor(module);
            IntPtr bitmap = NppToolbar.DrawBitmap(glyph);
            IntPtr icon = NppToolbar.DrawIcon(glyph, Color.Black);
            Assert.NotEqual(IntPtr.Zero, bitmap);
            Assert.NotEqual(IntPtr.Zero, icon);

            var info = new BITMAP();
            Assert.NotEqual(0, GetObject(bitmap, System.Runtime.InteropServices.Marshal.SizeOf(info), ref info));
            Assert.Equal(16, info.Width);
            Assert.Equal(32, info.BitsPixel); // 알파가 있어 바탕이 투명하다
            DeleteObject(bitmap);
            using (Icon drawn = Icon.FromHandle(icon))
            {
                Assert.Equal(32, drawn.Width);
            }
        }

        [Fact]
        public void The_sample_button_has_its_own_picture()
        {
            IntPtr bitmap = NppToolbar.DrawBitmap(ToolbarGlyph.Sample);
            Assert.NotEqual(IntPtr.Zero, bitmap);
            DeleteObject(bitmap);
            Assert.NotEqual(IntPtr.Zero, NppToolbar.DrawIcon(ToolbarGlyph.Sample, Color.White));
        }

        [Fact]
        public void The_settings_dialog_keeps_the_toolbar_choice()
        {
            var settings = new PluginSettings();
            Assert.True(settings.ToolbarIcons);

            using (var dialog = new SettingsDialog(settings))
            {
                Assert.True(dialog.ToolbarIconsChecked);
                dialog.ToolbarIconsChecked = false;
                dialog.ApplyTo(settings);
            }
            Assert.False(settings.ToolbarIcons);

            using (var dialog = new SettingsDialog(settings))
            {
                Assert.False(dialog.ToolbarIconsChecked);
            }
        }
    }
}
