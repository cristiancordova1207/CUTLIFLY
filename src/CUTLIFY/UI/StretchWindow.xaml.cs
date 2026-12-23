using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Cutlify.Core;
using Cutlify.Display;
using Cutlify.Settings;

namespace Cutlify.UI
{
    /// <summary>Panel pequeño (atajo Ctrl + ↓): elegir pantalla y resolución estirada (1440×1080…) para jugar.</summary>
    public partial class StretchWindow : Window
    {
        private static AppSettings S => SettingsService.Current;
        private const int ConfirmSeconds = 15;
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private (int W, int H, int Hz) _previous;
        private string _confirmDevice;
        private int _left;
        private bool _loading;

        private string Device => (ScreenCombo.SelectedItem as ComboBoxItem)?.Tag as string;

        public StretchWindow()
        {
            InitializeComponent();
            HotkeyHint.Text = string.IsNullOrEmpty(S.HotkeyStretch) ? "" : "·  " + S.HotkeyStretch.Replace("+", " + ").Replace("Down", "↓").Replace("Up", "↑");

            Header.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            CloseButton.Click += (_, __) => Close();
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) { Close(); e.Handled = true; }
                else if (e.Key == Key.Enter && ConfirmPanel.Visibility != Visibility.Visible) { ApplySelected(); e.Handled = true; }
            };
            Closed += (_, __) => { _timer.Stop(); SettingsService.Save(); }; // cerrar durante la cuenta atrás = mantener

            ScreenCombo.SelectionChanged += (_, __) => { if (!_loading && Device != null) { S.StretchMonitor = Device; LoadModes(); } };
            ModeList.SelectionChanged += (_, __) => { if (!_loading && ModeList.SelectedItem is DisplayMode m) { S.StretchWidth = m.Width; S.StretchHeight = m.Height; } };
            ModeList.MouseDoubleClick += (_, __) => ApplySelected();
            ApplyButton.Click += (_, __) => ApplySelected();
            RestoreButton.Click += (_, __) => { StopConfirm(); if (Device != null) DisplayModes.Restore(Device); Refresh("Resolución normal restaurada."); };
            KeepButton.Click += (_, __) => { StopConfirm(); Refresh("Listo. Para volver a la normal: " + S.HotkeyStretch.Replace("+", " + ").Replace("Down", "↓") + " → Restaurar."); };
            RevertButton.Click += (_, __) => Revert();
            ResetColorsButton.Click += (_, __) => ResetColors();
            _timer.Tick += (_, __) =>
            {
                if (--_left <= 0) Revert();
                else Status($"¿Se ve bien? Si no pulsas «Mantener», se revierte en {_left} s.");
            };

            LoadScreens();
        }

        /// <summary>Pantallas: la recordada o, si no hay, la que tiene el cursor.</summary>
        private void LoadScreens()
        {
            _loading = true;
            var keep = Device ?? S.StretchMonitor;
            ScreenCombo.Items.Clear();
            var screens = System.Windows.Forms.Screen.AllScreens.OrderBy(x => x.DeviceName).ToList();
            foreach (var scr in screens)
            {
                var cur = DisplayModes.Current(scr.DeviceName);
                var n = System.Text.RegularExpressions.Regex.Match(scr.DeviceName, @"\d+$").Value;
                var name = DisplayColor.MonitorName(scr.DeviceName);
                ScreenCombo.Items.Add(new ComboBoxItem { Content = $"Pantalla {n}" + (name != null ? "  ·  " + name : "") + $"  ·  {cur.W}×{cur.H}" + (scr.Primary ? " (principal)" : ""), Tag = scr.DeviceName });
            }
            keep = screens.Any(x => x.DeviceName == keep) ? keep : System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).DeviceName;
            MainWindow.SelectByTag(ScreenCombo, keep);
            if (ScreenCombo.SelectedIndex < 0 && ScreenCombo.Items.Count > 0) ScreenCombo.SelectedIndex = 0;
            _loading = false;
            LoadModes();
        }

        private void LoadModes()
        {
            if (Device == null) return;
            _loading = true;
            var all = DisplayModes.All(Device);
            var saved = DisplayModes.Saved(Device);
            var native = all.Count > 0 ? all.OrderByDescending(m => (long)m.W * m.H).First() : saved;
            var list = DisplayModes.BuildList(all, native.W, native.H);
            ModeList.ItemsSource = list;
            ModeList.SelectedItem = list.FirstOrDefault(m => m.Width == S.StretchWidth && m.Height == S.StretchHeight)
                                    ?? list.FirstOrDefault(m => DisplayModes.IsStretch(m.Width, m.Height)) ?? list.FirstOrDefault();
            if (ModeList.SelectedItem != null) ModeList.ScrollIntoView(ModeList.SelectedItem);
            _loading = false;

            LoadColors();
            var cur = DisplayModes.Current(Device);
            Status(cur.W != saved.W || cur.H != saved.H ? $"Ahora: {cur.W}×{cur.H} (normal: {saved.W}×{saved.H})." : null);
        }

        private void ApplySelected()
        {
            if (Device == null || !(ModeList.SelectedItem is DisplayMode m)) return;
            StopConfirm();
            var prev = DisplayModes.Current(Device);
            var err = DisplayModes.Apply(Device, m.Width, m.Height, m.Hz);
            if (err != null) { Status(err, true); return; }
            _previous = prev;
            _confirmDevice = Device;
            Refresh(null);
            _left = ConfirmSeconds;
            ConfirmPanel.Visibility = Visibility.Visible;
            Status($"¿Se ve bien? Si no pulsas «Mantener», se revierte en {_left} s.");
            _timer.Start();
            Activate();
        }

        private void Revert()
        {
            if (_confirmDevice == null) return;
            var dev = _confirmDevice;
            StopConfirm();
            var saved = DisplayModes.Saved(dev);
            if (_previous.W == saved.W && _previous.H == saved.H) DisplayModes.Restore(dev);
            else DisplayModes.Apply(dev, _previous.W, _previous.H, _previous.Hz);
            Refresh("Revertido a la resolución anterior.");
        }

        // ── Colores ──────────────────────────────────────────────────────────
        private static readonly (string Name, int Type)[] DriverColors =
            { ("Saturación", DisplayColor.Saturation), ("Brillo", DisplayColor.Brightness), ("Contraste", DisplayColor.Contrast), ("Tono", DisplayColor.Hue) };

        private static double GammaOf(string dev) => S.ColorGamma.TryGetValue(dev, out var g) ? g : 1.0;

        /// <summary>Gamma guardado de cada pantalla: Windows lo borra al cambiar de resolución o al reiniciar.</summary>
        public static void ReapplyGamma()
        {
            foreach (var kv in S.ColorGamma)
                if (Math.Abs(kv.Value - 1) > 0.001) DisplayColor.SetGamma(kv.Key, kv.Value);
        }

        private void LoadColors()
        {
            ColorRows.Children.Clear();
            var dev = Device;
            if (dev == null) return;
            bool any = false;
            foreach (var (name, type) in DriverColors)
            {
                var r = DisplayColor.Get(dev, type);
                if (r == null) continue;
                any = true;
                AddColorRow(name, r.Min, r.Max, r.Current, r.Step, v => v.ToString("0"), v => DisplayColor.Set(dev, type, (int)Math.Round(v)));
            }
            AddColorRow("Gamma", DisplayColor.GammaMin, DisplayColor.GammaMax, GammaOf(dev), 0.05, v => v.ToString("0.00"), v =>
            {
                S.ColorGamma[dev] = Math.Round(v, 2);
                DisplayColor.SetGamma(dev, v);
            });
            ColorNote.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>Fila: nombre · deslizador · valor. Se aplica mientras arrastras.</summary>
        private void AddColorRow(string name, double min, double max, double value, double step, Func<double, string> format, Action<double> apply)
        {
            var g = new Grid { Margin = new Thickness(2, 1, 0, 1) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(78) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            var label = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center };
            var slider = new Slider { Minimum = min, Maximum = max, Value = value, SmallChange = step, LargeChange = step * 10, TickFrequency = step,
                                      IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center, IsMoveToPointEnabled = true };
            System.Windows.Automation.AutomationProperties.SetName(slider, name);
            var text = new TextBlock { Text = format(value), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            text.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            slider.ValueChanged += (_, e) => { text.Text = format(e.NewValue); apply(e.NewValue); };
            Grid.SetColumn(slider, 1);
            Grid.SetColumn(text, 2);
            g.Children.Add(label); g.Children.Add(slider); g.Children.Add(text);
            ColorRows.Children.Add(g);
        }

        private void ResetColors()
        {
            var dev = Device;
            if (dev == null) return;
            foreach (var (_, type) in DriverColors)
                if (DisplayColor.Get(dev, type) is ColorRange r) DisplayColor.Set(dev, type, r.Default);
            S.ColorGamma.Remove(dev);
            DisplayColor.SetGamma(dev, 1.0);
            LoadColors();
            Status("Colores normales en esta pantalla.");
        }

        private void StopConfirm()
        {
            _timer.Stop();
            _confirmDevice = null;
            ConfirmPanel.Visibility = Visibility.Collapsed;
        }

        /// <summary>Tras un cambio: la etiqueta de la pantalla muestra la resolución nueva.</summary>
        private void Refresh(string status)
        {
            ReapplyGamma(); // el cambio de resolución borra la rampa gamma
            LoadScreens();
            if (status != null) Status(status);
        }

        private void Status(string text, bool error = false)
        {
            StatusText.Text = text ?? "";
            StatusText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
            StatusText.SetResourceReference(TextBlock.ForegroundProperty, error ? "Danger" : "TextSecondary");
        }

        /// <summary>Centrado en la pantalla del cursor (en píxeles reales: vale con monitores de distinta escala).</summary>
        public void Place()
        {
            var wa = System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;
            double k = Native.DpiScaleAt(wa.Left + wa.Width / 2, wa.Top + wa.Height / 2);
            int w = (int)(Width * k), h = (int)(Math.Max(ActualHeight, 480) * k);
            Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle(), IntPtr.Zero,
                wa.Left + (wa.Width - w) / 2, wa.Top + Math.Max(0, (wa.Height - h) / 2), 0, 0, 0x0001 | 0x0004 | 0x0010); // NOSIZE | NOZORDER | NOACTIVATE
        }
    }
}
