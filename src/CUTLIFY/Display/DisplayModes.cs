using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Cutlify.Display
{
    /// <summary>Una resolución de la lista: 1440×1080 · 4:3 · 144 Hz.</summary>
    public sealed class DisplayMode
    {
        public int Width, Height, Hz;
        public bool Native, Listed = true;
        public string Label => $"{Width}×{Height}";
        public string Detail => DisplayModes.Aspect(Width, Height) + (Native ? " · nativa" : DisplayModes.IsStretch(Width, Height) ? " · estirada" : "") + (Listed ? "" : " · no listada");
        public string SizeText => Hz > 0 ? Hz + " Hz" : "";
    }

    /// <summary>Cambia la resolución de una pantalla con escalado «estirar» (para jugar estirado). Los cambios son
    /// dinámicos (sin CDS_UPDATEREGISTRY): al reiniciar Windows vuelve la resolución normal pase lo que pase.</summary>
    public static class DisplayModes
    {
        /// <summary>Resoluciones estiradas típicas: se ofrecen aunque el monitor no las anuncie (la GPU puede escalarlas).</summary>
        public static readonly (int W, int H)[] Presets = { (1440, 1080), (1280, 1024), (1280, 960), (1024, 768) };

        public static string Aspect(int w, int h)
        {
            if (w <= 0 || h <= 0) return "";
            double r = (double)w / h;
            var known = new[] { ("5:4", 1.25), ("4:3", 4 / 3.0), ("3:2", 1.5), ("16:10", 1.6), ("16:9", 16 / 9.0), ("21:9", 2.37), ("32:9", 32 / 9.0) };
            var best = known.OrderBy(k => Math.Abs(k.Item2 - r)).First();
            return Math.Abs(best.Item2 - r) < 0.04 ? best.Item1 : r.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ":1";
        }

        /// <summary>Más «cuadrada» que 16:10: en un monitor panorámico se ve estirada.</summary>
        public static bool IsStretch(int w, int h) => h > 0 && (double)w / h < 1.59;

        /// <summary>Lista para el panel: una fila por tamaño (con su máximo de Hz), de la nativa hacia abajo, más los presets.</summary>
        public static List<DisplayMode> BuildList(IEnumerable<(int W, int H, int Hz)> modes, int nativeW, int nativeH)
        {
            var list = modes.Where(m => m.W >= 800 && m.H >= 600 && m.W <= nativeW && m.H <= nativeH)
                .GroupBy(m => (m.W, m.H))
                .Select(g => new DisplayMode { Width = g.Key.W, Height = g.Key.H, Hz = g.Max(m => m.Hz), Native = g.Key.W == nativeW && g.Key.H == nativeH })
                .ToList();
            foreach (var (w, h) in Presets)
                if (w <= nativeW && h <= nativeH && !list.Any(m => m.Width == w && m.Height == h))
                    list.Add(new DisplayMode { Width = w, Height = h, Listed = false });
            return list.OrderByDescending(m => m.Native).ThenByDescending(m => IsStretch(m.Width, m.Height)).ThenByDescending(m => m.Width).ThenByDescending(m => m.Height).ToList();
        }

        // ── Win32 ──────────────────────────────────────────────────────────────
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields;
            public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettingsEx(string device, int mode, ref DEVMODE dm, int flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int ChangeDisplaySettingsEx(string device, ref DEVMODE dm, IntPtr hwnd, int flags, IntPtr param);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int ChangeDisplaySettingsEx(string device, IntPtr dm, IntPtr hwnd, int flags, IntPtr param);

        private const int ENUM_CURRENT = -1, ENUM_REGISTRY = -2;
        private const int DM_PELSWIDTH = 0x80000, DM_PELSHEIGHT = 0x100000, DM_DISPLAYFREQUENCY = 0x400000, DM_DISPLAYFIXEDOUTPUT = 0x20000000;
        private const int DMDFO_STRETCH = 1;

        private static DEVMODE New() => new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };

        /// <summary>Resolución actual de la pantalla (\\.\DISPLAY1…).</summary>
        public static (int W, int H, int Hz) Current(string device)
        {
            var dm = New();
            return EnumDisplaySettingsEx(device, ENUM_CURRENT, ref dm, 0) ? (dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency) : (0, 0, 0);
        }

        /// <summary>La que tiene Windows guardada (la «normal», a la que se vuelve al restaurar).</summary>
        public static (int W, int H, int Hz) Saved(string device)
        {
            var dm = New();
            return EnumDisplaySettingsEx(device, ENUM_REGISTRY, ref dm, 0) ? (dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency) : Current(device);
        }

        public static List<(int W, int H, int Hz)> All(string device)
        {
            var res = new List<(int, int, int)>();
            var dm = New();
            for (int i = 0; EnumDisplaySettingsEx(device, i, ref dm, 0); i++)
                if (dm.dmBitsPerPel >= 32) res.Add((dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency));
            return res;
        }

        /// <summary>Pone la resolución estirada (sin barras negras). Devuelve null si fue bien, o el motivo.</summary>
        public static string Apply(string device, int w, int h, int hz)
        {
            var dm = New();
            if (!EnumDisplaySettingsEx(device, ENUM_CURRENT, ref dm, 0)) return "No se pudo leer la pantalla.";
            dm.dmPelsWidth = w;
            dm.dmPelsHeight = h;
            dm.dmDisplayFixedOutput = DMDFO_STRETCH;
            dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFIXEDOUTPUT;
            if (hz > 0) { dm.dmDisplayFrequency = hz; dm.dmFields |= DM_DISPLAYFREQUENCY; }
            int r = ChangeDisplaySettingsEx(device, ref dm, IntPtr.Zero, 0, IntPtr.Zero);
            if (r != 0 && hz > 0) return Apply(device, w, h, 0); // esa frecuencia no existe a ese tamaño: la que elija Windows
            return r switch
            {
                0 => null,
                1 => "Windows pide reiniciar para este cambio.",
                -2 => $"Tu pantalla no admite {w}×{h}. Créala como resolución personalizada en el panel de NVIDIA / AMD / Intel y vuelve a intentarlo.",
                _ => $"Windows rechazó {w}×{h} (código {r}).",
            };
        }

        /// <summary>Vuelve a la resolución guardada en Windows.</summary>
        public static void Restore(string device) => ChangeDisplaySettingsEx(device, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
    }
}
