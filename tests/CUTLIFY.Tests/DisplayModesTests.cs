using System.Linq;
using Cutlify.Display;
using Xunit;

namespace Cutlify.Tests
{
    public class DisplayModesTests
    {
        [Fact]
        public void BuildList_NativeFirst_StretchedNext_AddsMissingPresets()
        {
            var modes = new[] { (1920, 1080, 60), (1920, 1080, 144), (1280, 1024, 75), (1600, 900, 60), (640, 480, 60), (2560, 1440, 60) };
            var l = DisplayModes.BuildList(modes, 1920, 1080);
            Assert.Equal("1920×1080", l[0].Label);
            Assert.True(l[0].Native);
            Assert.Equal(144, l[0].Hz);                                  // máximo de Hz por tamaño
            Assert.DoesNotContain(l, m => m.Width == 640 || m.Width == 2560); // ni minúsculas ni mayores que la nativa
            var p = l.Single(m => m.Width == 1440 && m.Height == 1080);
            Assert.False(p.Listed);                                      // preset que el monitor no anuncia
            Assert.True(l.IndexOf(p) < l.FindIndex(m => m.Width == 1600)); // estiradas antes que las panorámicas
            Assert.True(l.Single(m => m.Width == 1280 && m.Height == 1024).Listed);
        }

        [Fact]
        public void GammaRamp_IdentityAtOne_BrighterAboveOne()
        {
            var id = DisplayColor.Ramp(1.0);
            Assert.Equal(0, id[0]);
            Assert.Equal(65535, id[255]);
            Assert.Equal(128 * 257, id[128]);           // 1.0 = sin cambio
            Assert.Equal(id[128], id[256 + 128]);       // mismos 3 canales
            Assert.True(DisplayColor.Ramp(1.4)[64] > id[64]); // > 1 aclara las sombras
            Assert.True(DisplayColor.Ramp(0.7)[64] < id[64]);
        }

        [Theory]
        [InlineData(1440, 1080, "4:3")]
        [InlineData(1280, 1024, "5:4")]
        [InlineData(1920, 1080, "16:9")]
        [InlineData(1366, 768, "16:9")]
        [InlineData(1680, 1050, "16:10")]
        [InlineData(3440, 1440, "21:9")]
        public void Aspect(int w, int h, string expected) => Assert.Equal(expected, DisplayModes.Aspect(w, h));
    }
}
