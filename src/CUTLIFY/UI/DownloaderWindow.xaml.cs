using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Cutlify.Core;
using Cutlify.Download;
using Cutlify.Notifications;
using Cutlify.Settings;

namespace Cutlify.UI
{
    /// <summary>Panel pequeño de descargas (atajo): pegar enlace → analizar → elegir → descargar. Motor de FLUX (yt-dlp).</summary>
    public partial class DownloaderWindow : Window
    {
        private static AppSettings S => SettingsService.Current;
        private static readonly string[] AudioFmts = { "mp3", "m4a", "opus", "flac", "wav" };
        private MediaInfo _info;
        private string _analyzedUrl;
        private static string _lastUsedUrl; // solo en memoria, nunca en disco
        private CancellationTokenSource _analyzeCts, _downloadCts;
        private List<string> _lastFiles;
        private bool _loading;

        public DownloaderWindow()
        {
            InitializeComponent();
            HotkeyHint.Text = string.IsNullOrEmpty(S.HotkeyDownload) ? "" : "·  " + S.HotkeyDownload.Replace("+", " + ").Replace("Up", "↑");
            AnalyzeButton.Visibility = S.DownloadAutoAnalyze ? Visibility.Collapsed : Visibility.Visible;

            Header.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            CloseButton.Click += (_, __) => Close();
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) { Close(); e.Handled = true; }
                else if (e.Key == Key.Enter && Result.Visibility == Visibility.Visible && !UrlBox.IsKeyboardFocused) { StartDownload(); e.Handled = true; }
            };
            Closed += (_, __) => { _analyzeCts?.Cancel(); SettingsService.Save(); };

            UrlBox.TextChanged += (_, __) =>
            {
                UrlPlaceholder.Visibility = UrlBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                var url = UrlBox.Text.Trim();
                var ok = Downloader.LooksLikeUrl(url);
                PlatformChip.Visibility = ok ? Visibility.Visible : Visibility.Collapsed;
                if (ok) PlatformText.Text = "● " + Downloader.PlatformName(url);
                if (ok && S.DownloadAutoAnalyze && url != _analyzedUrl) Analyze();
            };
            UrlBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Analyze(); e.Handled = true; } };
            AnalyzeButton.Click += (_, __) => Analyze();

            // Opciones recordadas
            _loading = true;
            foreach (var f in AudioFmts)
            {
                var rb = new RadioButton { Content = f.ToUpperInvariant(), GroupName = "afmt", Tag = f, Padding = new Thickness(4, 5, 4, 5), Margin = new Thickness(0, 0, 3, 0) };
                rb.SetResourceReference(StyleProperty, "SegmentToggle");
                rb.IsChecked = f == S.DownloadAudioFormat;
                rb.Checked += (_, __) => { S.DownloadAudioFormat = f; UpdateAudioInfo(); };
                AudioFormats.Children.Add(rb);
            }
            MainWindow.SelectByTag(ContainerCombo, S.DownloadContainer);
            if (ContainerCombo.SelectedIndex < 0) ContainerCombo.SelectedIndex = 0;
            MetaSwitch.IsChecked = S.DownloadMetadata;
            (S.DownloadMode == "audio" ? TabAudio : S.DownloadMode == "thumbnail" ? TabThumb : TabVideo).IsChecked = true;
            _loading = false;
            ShowTab();

            TabVideo.Checked += (_, __) => ShowTab();
            TabAudio.Checked += (_, __) => ShowTab();
            TabThumb.Checked += (_, __) => ShowTab();
            ContainerCombo.SelectionChanged += (_, __) => { if (!_loading && ContainerCombo.SelectedItem is ComboBoxItem it) S.DownloadContainer = (string)it.Tag; };
            MetaSwitch.Click += (_, __) => S.DownloadMetadata = MetaSwitch.IsChecked == true;
            QualityList.SelectionChanged += (_, __) => { if (!_loading && QualityList.SelectedItem is Quality q) S.DownloadHeight = q.Height; };
            QualityList.MouseDoubleClick += (_, __) => StartDownload();

            FolderText.Text = AppPaths.DownloadsFolder;
            FolderButton.Click += (_, __) => PickFolder();
            OpenFolderButton.Click += (_, __) => AppController.OpenFolder(AppPaths.DownloadsFolder);
            DownloadButton.Click += (_, __) => StartDownload();
            CancelButton.Click += (_, __) => _downloadCts?.Cancel();
            ShowFileButton.Click += (_, __) => { if (_lastFiles?.Count > 0) AppController.OpenLocationPath(_lastFiles[0]); };
        }

        /// <summary>Al abrir con el atajo: si el portapapeles tiene un enlace, se pega solo.</summary>
        public void PrepareFromClipboard()
        {
            Activate();
            UrlBox.Focus();
            string clip = null;
            try { if (System.Windows.Clipboard.ContainsText()) clip = System.Windows.Clipboard.GetText().Trim(); } catch { }
            // Solo un enlace recién copiado: el que ya se usó no vuelve a aparecer al abrir el panel.
            if (_downloadCts == null && Downloader.LooksLikeUrl(clip) && clip != _lastUsedUrl && clip != UrlBox.Text.Trim()) UrlBox.Text = clip;
            UrlBox.SelectAll();
        }

        /// <summary>Pantallas para el ajuste de posición: «Pantalla 2 · 1920×1080 (principal)».</summary>
        public static string ScreenLabel(System.Windows.Forms.Screen s)
        {
            var n = System.Text.RegularExpressions.Regex.Match(s.DeviceName, @"\d+$").Value;
            return $"Centro de la pantalla {n}  ·  {s.Bounds.Width}×{s.Bounds.Height}" + (s.Primary ? " (principal)" : "");
        }

        /// <summary>Junto al cursor o centrado en la pantalla elegida (Configuración → Atajos). En píxeles reales: vale con monitores de distinta escala.</summary>
        public void Place()
        {
            var cursor = System.Windows.Forms.Cursor.Position;
            var screens = System.Windows.Forms.Screen.AllScreens;
            var scr = S.DownloadPosition == "Cursor" ? null : screens.FirstOrDefault(x => x.DeviceName == S.DownloadPosition);
            var onCursor = scr == null;
            scr ??= System.Windows.Forms.Screen.FromPoint(cursor);
            var wa = scr.WorkingArea;
            double k = Native.DpiScaleAt(wa.Left + wa.Width / 2, wa.Top + wa.Height / 2);
            int w = (int)(Width * k), h = (int)(640 * k); // alto con el resultado desplegado
            int x = onCursor ? cursor.X - w / 2 : wa.Left + (wa.Width - w) / 2;
            int y = onCursor ? cursor.Y - (int)(40 * k) : wa.Top + (wa.Height - h) / 2;
            x = Math.Max(wa.Left, Math.Min(x, wa.Right - w));
            y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - h));
            Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle(), IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010); // NOSIZE | NOZORDER | NOACTIVATE
        }

        private void Status(string text, bool error = false)
        {
            StatusText.Text = text ?? "";
            StatusText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
            if (error) StatusText.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
            else StatusText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        }

        private async void Analyze()
        {
            var url = UrlBox.Text.Trim();
            if (!Downloader.LooksLikeUrl(url)) { Status("Eso no parece un enlace.", true); return; }
            if (_downloadCts != null) return;
            _analyzeCts?.Cancel();
            var cts = _analyzeCts = new CancellationTokenSource();
            _analyzedUrl = _lastUsedUrl = url;
            Result.Visibility = Visibility.Collapsed;
            ShowFileButton.Visibility = Visibility.Collapsed;
            Status("Analizando…");
            AnalyzeButton.IsEnabled = false;
            try
            {
                var info = await Downloader.Analyze(url, cts.Token);
                if (cts.IsCancellationRequested) return;
                Show(info);
                Status(null);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (cts.IsCancellationRequested) return;
                Logger.Warn("Descargas", "No se pudo analizar " + url, ex);
                Status(ex.Message, true);
                _analyzedUrl = null;
            }
            finally { if (_analyzeCts == cts) AnalyzeButton.IsEnabled = true; }
        }

        private void Show(MediaInfo info)
        {
            _info = info;
            _loading = true;
            TitleText.Text = info.Title;
            TitleText.ToolTip = info.Title;
            DurationText.Text = info.Duration > 0 ? FormatDuration(info.Duration) : "";
            DurationText.Parent.SetValue(VisibilityProperty, info.Duration > 0 ? Visibility.Visible : Visibility.Collapsed);
            MetaText.Text = string.Join("  ·  ", new[] { info.Platform, info.Uploader }.Where(s => !string.IsNullOrEmpty(s)));
            MetaText2.Text = string.Join("  ·  ", new[] {
                info.Views is long v ? v.ToString("N0", CultureInfo.GetCultureInfo("es-ES")) + " vistas" : null,
                FormatDate(info.UploadDate) }.Where(s => s != null));
            Thumb.Source = null;
            if (!string.IsNullOrEmpty(info.Thumbnail))
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit(); bmp.UriSource = new Uri(info.Thumbnail); bmp.DecodePixelWidth = 256; bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.EndInit();
                    Thumb.Source = bmp;
                }
                catch { }
            }

            var items = new List<Quality> { new BestQuality(info.Qualities.FirstOrDefault()) };
            items.AddRange(info.Qualities);
            QualityList.ItemsSource = items;
            QualityList.SelectedItem = items.Skip(1).FirstOrDefault(q => q.Height == S.DownloadHeight)
                                       ?? (S.DownloadHeight == 0 ? items[0] : items.Skip(1).FirstOrDefault(q => q.Height <= S.DownloadHeight) ?? items[0]);

            SubsCombo.Items.Clear();
            SubsCombo.Items.Add(new ComboBoxItem { Content = info.Subtitles.Count > 0 ? "Sin subtítulos" : "No tiene subtítulos", Tag = null });
            foreach (var l in info.Subtitles.Take(60)) SubsCombo.Items.Add(new ComboBoxItem { Content = "Subtítulos: " + l, Tag = l });
            SubsCombo.SelectedIndex = 0;
            SubsCombo.IsEnabled = info.Subtitles.Count > 0;

            TabVideo.IsEnabled = info.Qualities.Count > 0;
            TabThumb.IsEnabled = !string.IsNullOrEmpty(info.Thumbnail);
            if (!TabVideo.IsEnabled && TabVideo.IsChecked == true) TabAudio.IsChecked = true;
            if (!TabThumb.IsEnabled && TabThumb.IsChecked == true) TabVideo.IsChecked = true;
            ThumbInfo.Text = TabThumb.IsEnabled ? "Se guarda la miniatura a la máxima resolución disponible, en JPG." : "Este contenido no tiene miniatura.";
            _loading = false;
            UpdateAudioInfo();
            ShowTab();
            Result.Visibility = Visibility.Visible;
            DownloadButton.Focus();
        }

        /// <summary>Fila «Máxima»: la mejor calidad disponible.</summary>
        private sealed class BestQuality : Quality
        {
            public BestQuality(Quality top) { Height = 0; Width = top?.Width ?? 0; Fps = top?.Fps ?? 0; Size = top?.Size ?? 0; }
            public override string Label => "Máxima";
            public override string Detail => "La mejor disponible";
        }

        private void ShowTab()
        {
            string mode = TabAudio.IsChecked == true ? "audio" : TabThumb.IsChecked == true ? "thumbnail" : "video";
            if (!_loading) S.DownloadMode = mode;
            VideoPanel.Visibility = mode == "video" ? Visibility.Visible : Visibility.Collapsed;
            AudioPanel.Visibility = mode == "audio" ? Visibility.Visible : Visibility.Collapsed;
            ThumbPanel.Visibility = mode == "thumbnail" ? Visibility.Visible : Visibility.Collapsed;
            MetaSwitch.Visibility = mode == "thumbnail" ? Visibility.Collapsed : Visibility.Visible;
            DownloadLabel.Text = mode == "thumbnail" ? "Descargar miniatura" : mode == "audio" ? "Descargar audio" : "Descargar vídeo";
        }

        private void UpdateAudioInfo()
        {
            if (_info == null) return;
            var f = S.DownloadAudioFormat.ToUpperInvariant();
            var parts = new List<string> { f };
            if (_info.AudioBitrate > 0) parts.Add($"origen {Math.Round(_info.AudioBitrate)} kbps");
            if (_info.AudioSize > 0 && (f == "M4A" || f == "OPUS")) parts.Add("≈ " + Downloader.FormatSize(_info.AudioSize));
            parts.Add(f == "MP3" ? "compatible con todo" : f == "WAV" ? "sin compresión, para editar" : f == "FLAC" ? "sin pérdida" : "sin reconvertir");
            AudioInfo.Text = string.Join("  ·  ", parts);
        }

        private void PickFolder()
        {
            using var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = "Carpeta de descargas", UseDescriptionForTitle = true, SelectedPath = AppPaths.DownloadsFolder };
            Topmost = false;
            try
            {
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    S.DownloadFolder = dlg.SelectedPath;
                    SettingsService.Save();
                    FolderText.Text = AppPaths.DownloadsFolder;
                }
            }
            finally { Topmost = true; }
        }

        private async void StartDownload()
        {
            if (_info == null || _downloadCts != null) return;
            var info = _info;
            var folder = AppPaths.DownloadsFolder;
            var cts = _downloadCts = new CancellationTokenSource();
            DownloadButton.Visibility = Visibility.Hidden;
            ProgressPanel.Visibility = Visibility.Visible;
            ShowFileButton.Visibility = Visibility.Collapsed;
            Progress.IsIndeterminate = true;
            ProgressText.Text = "Empezando…";
            SettingsService.Save();
            try
            {
                List<string> files;
                if (TabThumb.IsChecked == true)
                    files = new List<string> { await Downloader.DownloadThumbnail(info, folder, cts.Token) };
                else
                {
                    var o = new Downloader.Options
                    {
                        Mode = TabAudio.IsChecked == true ? "audio" : "video",
                        Height = QualityList.SelectedItem is Quality q ? q.Height : 0,
                        Container = S.DownloadContainer, AudioFormat = S.DownloadAudioFormat,
                        SubLang = (SubsCombo.SelectedItem as ComboBoxItem)?.Tag as string, Metadata = S.DownloadMetadata,
                    };
                    files = await Downloader.Download(info.Url, folder, o, (pct, stage) => Dispatcher.BeginInvoke(new Action(() =>
                    {
                        Progress.IsIndeterminate = double.IsNaN(pct);
                        if (!double.IsNaN(pct)) Progress.Value = pct;
                        ProgressText.Text = double.IsNaN(pct) ? stage : $"{pct * 100:0}%  ·  {stage}";
                    })), cts.Token);
                }
                _lastFiles = files;
                var name = System.IO.Path.GetFileName(files[0]);
                Status("Listo: " + name);
                ShowFileButton.Visibility = Visibility.Visible;
                ToastWindow.ShowToast("Descarga terminada", name, null, null, () => AppController.OpenLocationPath(files[0]));
            }
            catch (OperationCanceledException) { Status("Descarga cancelada."); }
            catch (Exception ex)
            {
                Logger.Warn("Descargas", "Falló la descarga de " + info.Url, ex);
                Status(ex.Message, true);
            }
            finally
            {
                _downloadCts = null;
                ProgressPanel.Visibility = Visibility.Collapsed;
                DownloadButton.Visibility = Visibility.Visible;
            }
        }

        private static string FormatDuration(double s)
        {
            var t = TimeSpan.FromSeconds(Math.Round(s));
            return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
        }

        private static string FormatDate(string yyyymmdd) =>
            DateTime.TryParseExact(yyyymmdd ?? "", "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("dd/MM/yyyy") : null;
    }
}
