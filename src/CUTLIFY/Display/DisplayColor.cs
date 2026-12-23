using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Cutlify.Display
{
    /// <summary>Un ajuste de color del driver: valor actual, por defecto y rango.</summary>
    public sealed class ColorRange
    {
        public int Current, Default, Min, Max, Step = 1;
    }

    /// <summary>Colores de una pantalla para jugar: saturación, brillo, contraste y tono con el driver de AMD (ADL, lo mismo que
    /// Adrenalin; se mantiene hasta que lo cambies) y gamma con la rampa de Windows (vale con cualquier GPU; se pierde al reiniciar).</summary>
    // ponytail: saturación solo con AMD (la GPU del autor). NVIDIA sería NvAPI_SetDVCLevel («intensidad digital») si hace falta.
    public static class DisplayColor
    {
        public const int Brightness = 1, Contrast = 2, Saturation = 4, Hue = 8; // ADL_DISPLAY_COLOR_*

        // ── AMD (ADL) ──────────────────────────────────────────────────────────
        private delegate IntPtr AdlMalloc(int size);
        private static readonly AdlMalloc Malloc = size => Marshal.AllocCoTaskMem(size); // vivo mientras viva el proceso (lo guarda ADL)

        [DllImport("atiadlxx.dll")] private static extern int ADL_Main_Control_Create(AdlMalloc cb, int enumConnected);
        [DllImport("atiadlxx.dll")] private static extern int ADL_Adapter_NumberOfAdapters_Get(out int n);
        [DllImport("atiadlxx.dll")] private static extern int ADL_Adapter_AdapterInfo_Get(IntPtr info, int size);
        [DllImport("atiadlxx.dll")] private static extern int ADL_Display_DisplayInfo_Get(int adapter, out int n, out IntPtr info, int force);
        [DllImport("atiadlxx.dll")] private static extern int ADL_Display_Color_Get(int adapter, int display, int type, out int cur, out int def, out int min, out int max, out int step);
        [DllImport("atiadlxx.dll")] private static extern int ADL_Display_Color_Set(int adapter, int display, int type, int value);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct AdapterInfo
        {
            public int iSize, iAdapterIndex;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strUDID;
            public int iBusNumber, iDeviceNumber, iFunctionNumber, iVendorID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strAdapterName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strDisplayName;
            public int iPresent, iExist;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strDriverPath;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strDriverPathExt;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strPNPString;
            public int iOSDisplayIndex;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct DisplayInfo
        {
            public int iLogicalIndex, iPhysicalIndex, iLogicalAdapterIndex, iPhysicalAdapterIndex, iControllerIndex;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strManufacturerName;
            public int iDisplayType, iDisplayOutputType, iDisplayConnector, iDisplayInfoMask, iDisplayInfoValue;
        }

        private static bool? _adl;
        private static readonly Dictionary<string, (int Adapter, int Display, string Name)> Targets = new Dictionary<string, (int, int, string)>(StringComparer.OrdinalIgnoreCase);

        private static bool Adl()
        {
            if (_adl == null)
                try { _adl = ADL_Main_Control_Create(Malloc, 1) == 0; }
                catch { _adl = false; } // sin AMD: no existe atiadlxx.dll
            return _adl == true;
        }

        /// <summary>Adaptador y pantalla de ADL que corresponden a \\.\DISPLAYn (null si no es una pantalla AMD).</summary>
        private static (int Adapter, int Display, string Name)? Target(string device)
        {
            if (!Adl()) return null;
            if (Targets.TryGetValue(device, out var t)) return t;
            if (ADL_Adapter_NumberOfAdapters_Get(out int n) != 0 || n <= 0) return null;
            int size = Marshal.SizeOf<AdapterInfo>();
            var buf = Marshal.AllocHGlobal(size * n);
            try
            {
                for (int i = 0; i < n; i++) Marshal.WriteInt32(buf, i * size, size);
                if (ADL_Adapter_AdapterInfo_Get(buf, size * n) != 0) return null;
                int adapter = -1;
                for (int i = 0; i < n && adapter < 0; i++)
                {
                    var a = Marshal.PtrToStructure<AdapterInfo>(buf + i * size);
                    if (string.Equals(a.strDisplayName, device, StringComparison.OrdinalIgnoreCase)) adapter = a.iAdapterIndex;
                }
                if (adapter < 0) return null;
                int dsize = Marshal.SizeOf<DisplayInfo>();
                for (int i = 0; i < n; i++) // las pantallas pueden colgar de otro índice del mismo chip
                {
                    if (ADL_Display_DisplayInfo_Get(i, out int nd, out var di, 0) != 0 || di == IntPtr.Zero) continue;
                    for (int j = 0; j < nd; j++)
                    {
                        var d = Marshal.PtrToStructure<DisplayInfo>(di + j * dsize);
                        if ((d.iDisplayInfoValue & 3) == 3 && d.iLogicalAdapterIndex == adapter) // conectada y en uso en esa salida
                            return Targets[device] = (adapter, d.iLogicalIndex, d.strDisplayName?.Trim());
                    }
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
            return null;
        }

        /// <summary>Nombre del monitor (G2465F, DELL P2418HZm…) o null.</summary>
        public static string MonitorName(string device) => Target(device)?.Name is { Length: > 0 } n ? n : null;

        /// <summary>Rango y valor del ajuste (Saturation, Brightness…), o null si esta pantalla no lo admite.</summary>
        public static ColorRange Get(string device, int type)
        {
            var t = Target(device);
            if (t == null || ADL_Display_Color_Get(t.Value.Adapter, t.Value.Display, type, out int c, out int d, out int mn, out int mx, out int st) != 0 || mx <= mn) return null;
            return new ColorRange { Current = c, Default = d, Min = mn, Max = mx, Step = Math.Max(1, st) };
        }

        public static bool Set(string device, int type, int value)
        {
            var t = Target(device);
            return t != null && ADL_Display_Color_Set(t.Value.Adapter, t.Value.Display, type, value) == 0;
        }

        // ── Gamma (Windows, cualquier GPU) ─────────────────────────────────────
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateDC(string driver, string device, string output, IntPtr init);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern bool SetDeviceGammaRamp(IntPtr hdc, ushort[] ramp);

        public const double GammaMin = 0.6, GammaMax = 1.6;

        /// <summary>Rampa de 256 × 3 canales. gamma &gt; 1 aclara las sombras; 1 = normal.</summary>
        public static ushort[] Ramp(double gamma)
        {
            var r = new ushort[768];
            for (int i = 0; i < 256; i++)
            {
                var v = (ushort)Math.Round(Math.Min(65535, Math.Pow(i / 255.0, 1 / gamma) * 65535));
                r[i] = r[256 + i] = r[512 + i] = v;
            }
            return r;
        }

        /// <summary>Windows rechaza curvas muy extremas: por eso el rango es 0.6–1.6.</summary>
        public static bool SetGamma(string device, double gamma)
        {
            var dc = CreateDC(null, device, null, IntPtr.Zero);
            if (dc == IntPtr.Zero) return false;
            try { return SetDeviceGammaRamp(dc, Ramp(Math.Max(GammaMin, Math.Min(GammaMax, gamma)))); }
            finally { DeleteDC(dc); }
        }
    }
}
