using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Cutlify.Recording;

namespace Cutlify.Download
{
    public class Quality
    {
        public int Height, Width;
        public double Fps;
        public long Size;
        public virtual string Label => Downloader.HeightLabel(Height);
        public virtual string Detail => $"{Width}×{Height}" + (Fps > 0 ? $" · {Math.Round(Fps)} fps" : "");
        public string SizeText => Size > 0 ? "≈ " + Downloader.FormatSize(Size) : "";
    }

    public sealed class MediaInfo
    {
        public string Url, Title, Uploader, Platform, Thumbnail, UploadDate, Description;
        public double Duration;
        public long? Views;
        public long AudioSize;
        public double AudioBitrate;
        public List<Quality> Qualities = new List<Quality>();
        public List<string> Subtitles = new List<string>();
    }

    /// <summary>Descargas como en FLUX: yt-dlp analiza y descarga; ffmpeg une audio y vídeo.</summary>
    public static class Downloader
    {
        public const string Hint = "Falta yt-dlp. Instálalo con «winget install yt-dlp.yt-dlp» (o instala FLUX) y vuelve a intentarlo.";
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        private static string _found;

        /// <summary>yt-dlp: el que trae FLUX primero (siempre al día), luego PATH y winget.</summary>
        public static string Find()
        {
            if (_found != null && File.Exists(_found)) return _found;
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var cands = new List<string> { Path.Combine(local, "Programs", "FLUX", "engines", "yt-dlp.exe"), Path.Combine(local, "Microsoft", "WinGet", "Links", "yt-dlp.exe") };
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                if (dir.Trim().Length > 0) cands.Add(Path.Combine(dir.Trim().Trim('"'), "yt-dlp.exe"));
            try
            {
                foreach (var d in Directory.GetDirectories(Path.Combine(local, "Microsoft", "WinGet", "Packages"), "yt-dlp.yt-dlp*"))
                    cands.Add(Path.Combine(d, "yt-dlp.exe"));
            }
            catch { }
            return _found = cands.FirstOrDefault(File.Exists);
        }

        /// <summary>ffmpeg: el de FLUX o el del sistema.</summary>
        public static string FindFfmpeg()
        {
            var flux = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "FLUX", "engines", "ffmpeg.exe");
            return File.Exists(flux) ? flux : Ffmpeg.Find();
        }

        public static string HeightLabel(int h) => h switch { 4320 => "8K", 2160 => "4K", _ => h + "p" };

        public static string FormatSize(double b)
        {
            string[] u = { "B", "KB", "MB", "GB" };
            int i = 0;
            while (b >= 1024 && i < u.Length - 1) { b /= 1024; i++; }
            return b.ToString(i == 0 ? "0" : "0.0", CultureInfo.InvariantCulture) + " " + u[i];
        }

        public static bool LooksLikeUrl(string s) =>
            Uri.TryCreate((s ?? "").Trim(), UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https") && u.Host.Contains('.');

        public static string PlatformName(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return "Web";
            var host = u.Host.ToLowerInvariant();
            var map = new (string host, string name)[] {
                ("youtube.com","YouTube"),("youtu.be","YouTube"),("instagram.com","Instagram"),("tiktok.com","TikTok"),("facebook.com","Facebook"),
                ("fb.watch","Facebook"),("x.com","X"),("twitter.com","X"),("twitch.tv","Twitch"),("vimeo.com","Vimeo"),("soundcloud.com","SoundCloud"),
                ("reddit.com","Reddit"),("redd.it","Reddit"),("dailymotion.com","Dailymotion"),("kick.com","Kick"),("pinterest.com","Pinterest") };
            foreach (var (h, n) in map) if (host == h || host.EndsWith("." + h)) return n;
            return host.StartsWith("www.") ? host.Substring(4) : host;
        }

        public static async Task<MediaInfo> Analyze(string url, CancellationToken ct)
        {
            var yt = Find() ?? throw new FileNotFoundException(Hint);
            var json = await Run(yt, new[] { "--ignore-config", "--no-warnings", "-J", "--no-playlist", "--", url.Trim() }, null, ct);
            return Parse(json, url.Trim());
        }

        /// <summary>Convierte el JSON de «yt-dlp -J» en calidades por altura (tamaño de vídeo + mejor audio), igual que FLUX.</summary>
        internal static MediaInfo Parse(string json, string url)
        {
            using var doc = JsonDocument.Parse(json);
            var j = doc.RootElement;
            if (Str(j, "_type") == "playlist" && j.TryGetProperty("entries", out var ents) && ents.ValueKind == JsonValueKind.Array && ents.GetArrayLength() > 0)
                j = ents[0];

            var info = new MediaInfo
            {
                Url = url, Platform = PlatformName(url), Title = Str(j, "title") ?? "Sin título",
                Uploader = Str(j, "uploader") ?? Str(j, "channel"), Thumbnail = BestThumb(j), UploadDate = Str(j, "upload_date"),
                Description = Str(j, "description"), Duration = Num(j, "duration"), Views = j.TryGetProperty("view_count", out var vc) && vc.ValueKind == JsonValueKind.Number ? vc.GetInt64() : (long?)null,
            };
            var fmts = j.TryGetProperty("formats", out var f) && f.ValueKind == JsonValueKind.Array ? f.EnumerateArray().ToList() : new List<JsonElement>();
            var audio = fmts.Where(x => Str(x, "vcodec") == "none" && Str(x, "acodec") is string a && a != "none")
                            .OrderByDescending(x => Num(x, "abr")).FirstOrDefault();
            if (audio.ValueKind == JsonValueKind.Object) { info.AudioSize = Size(audio); info.AudioBitrate = Num(audio, "abr"); }

            var byH = new Dictionary<int, Quality>();
            foreach (var x in fmts)
            {
                int h = (int)Num(x, "height");
                if (h <= 0 || Str(x, "vcodec") == "none") continue;
                long size = Size(x) + (Str(x, "acodec") == "none" ? info.AudioSize : 0);
                if (!byH.TryGetValue(h, out var prev) || size > prev.Size)
                    byH[h] = new Quality { Height = h, Width = (int)Num(x, "width"), Fps = Num(x, "fps"), Size = size };
            }
            info.Qualities = byH.Values.OrderByDescending(q => q.Height).ToList();
            if (j.TryGetProperty("subtitles", out var subs) && subs.ValueKind == JsonValueKind.Object)
                info.Subtitles = subs.EnumerateObject().Select(p => p.Name).Where(n => n != "live_chat").ToList();
            return info;
        }

        private static string BestThumb(JsonElement j)
        {
            if (Str(j, "thumbnail") is string t) return t; // yt-dlp ya elige la mejor
            return j.TryGetProperty("thumbnails", out var ts) && ts.ValueKind == JsonValueKind.Array
                ? ts.EnumerateArray().Select(x => Str(x, "url")).LastOrDefault(u => u != null) : null;
        }

        private static string Str(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        private static double Num(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
        private static long Size(JsonElement e) => (long)Math.Max(Num(e, "filesize"), Num(e, "filesize_approx"));

        public sealed class Options
        {
            public string Mode = "video";     // video | audio
            public int Height;                // 0 = máxima
            public string Container = "mp4";  // mp4 | mkv | webm
            public string AudioFormat = "mp3"; // mp3 | m4a | opus | flac | wav
            public string SubLang;            // null = sin subtítulos
            public bool Metadata;
        }

        /// <summary>Descarga y devuelve los archivos creados. progress(0..1 o NaN, etapa).</summary>
        public static async Task<List<string>> Download(string url, string folder, Options o, Action<double, string> progress, CancellationToken ct)
        {
            var yt = Find() ?? throw new FileNotFoundException(Hint);
            Directory.CreateDirectory(folder);
            var before = new HashSet<string>(Directory.GetFiles(folder), StringComparer.OrdinalIgnoreCase);
            var args = new List<string> { "--ignore-config", "--no-warnings", "--newline", "--no-colors", "--no-mtime", "--windows-filenames", "--no-playlist",
                "-N", "8", "-P", folder, "-o", "%(title).120B [%(id)s].%(ext)s",
                "--progress-template", "download:CUTP %(progress._percent_str)s|%(progress._speed_str)s|%(progress._eta_str)s" };
            var ff = FindFfmpeg();
            if (ff != null) args.AddRange(new[] { "--ffmpeg-location", Path.GetDirectoryName(ff) });
            if (o.Mode == "audio")
                args.AddRange(new[] { "-f", "ba/b", "-x", "--audio-format", o.AudioFormat, "--audio-quality", "0" });
            else
            {
                var h = o.Height;
                args.AddRange(new[] { "-f", h > 0 ? $"bv*[height<={h}]+ba/b[height<={h}]/b" : "bv*+ba/b", "--merge-output-format", o.Container });
                if (o.Container == "mp4") args.AddRange(new[] { "-S", "vcodec:h264,ext:mp4:m4a" });
            }
            if (!string.IsNullOrEmpty(o.SubLang)) args.AddRange(new[] { "--write-subs", "--sub-langs", Regex.Replace(o.SubLang, @"[^\w,-]", ""), "--convert-subs", "srt" });
            if (o.Metadata) args.AddRange(new[] { "--embed-metadata", "--embed-thumbnail" });
            args.Add("--"); args.Add(url.Trim());

            int part = 1; double last = 0;
            await Run(yt, args, line =>
            {
                var m = Regex.Match(line.Trim(), @"^CUTP\s+([\d.]+)%\|([^|]*)\|(.*)$");
                if (m.Success)
                {
                    var pct = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) / 100;
                    if (pct + 0.2 < last) part++; // vídeo terminado, empieza el audio
                    last = pct;
                    var speed = Clean(m.Groups[2].Value); var eta = Clean(m.Groups[3].Value);
                    progress(pct, string.Join(" · ", new[] { part > 1 ? "Descargando audio" : "Descargando", speed, eta != null ? "quedan " + eta : null }.Where(s => s != null)));
                }
                else if (line.StartsWith("[Merger]")) progress(double.NaN, "Uniendo audio y vídeo…");
                else if (line.StartsWith("[ExtractAudio]")) progress(double.NaN, "Convirtiendo audio…");
                else if (line.StartsWith("[EmbedThumbnail]") || line.StartsWith("[Metadata]")) progress(double.NaN, "Añadiendo metadatos…");
            }, ct);

            var made = Directory.GetFiles(folder).Where(p => !before.Contains(p) && !Regex.IsMatch(p, @"\.(part|ytdl|temp|webp)$", RegexOptions.IgnoreCase))
                                .OrderByDescending(File.GetLastWriteTimeUtc).ToList();
            if (made.Count == 0) throw new InvalidOperationException("yt-dlp terminó sin crear archivos (¿ya existía en la carpeta?).");
            return made;
        }

        public static async Task<string> DownloadThumbnail(MediaInfo info, string folder, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(info.Thumbnail)) throw new InvalidOperationException("Este contenido no tiene miniatura.");
            var bytes = await Http.GetByteArrayAsync(info.Thumbnail, ct);
            string ext = bytes.Length > 12 && bytes[0] == 0x89 ? ".png" : ".jpg";
            if (bytes.Length > 12 && Encoding.ASCII.GetString(bytes, 8, 4) == "WEBP")
            {
                // WebP → JPG para que Premiere y cualquier programa la abran (códec WebP de Windows).
                try { bytes = ToJpeg(bytes); }
                catch { ext = ".webp"; }
            }
            var name = string.Join("_", (info.Title ?? "miniatura").Split(Path.GetInvalidFileNameChars()));
            if (name.Length > 120) name = name.Substring(0, 120);
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, name + " (miniatura)" + ext);
            for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{name} (miniatura {i}){ext}");
            await File.WriteAllBytesAsync(path, bytes, ct);
            return path;
        }

        private static byte[] ToJpeg(byte[] data)
        {
            using var src = new MemoryStream(data);
            var frame = System.Windows.Media.Imaging.BitmapDecoder.Create(src, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
            var enc = new System.Windows.Media.Imaging.JpegBitmapEncoder { QualityLevel = 95 };
            enc.Frames.Add(frame);
            using var dst = new MemoryStream();
            enc.Save(dst);
            return dst.ToArray();
        }

        private static string Clean(string s) { s = s.Trim(); return s.Length == 0 || Regex.IsMatch(s, "N/?A|Unknown", RegexOptions.IgnoreCase) ? null : s; }

        private static async Task<string> Run(string exe, IEnumerable<string> args, Action<string> onLine, CancellationToken ct)
        {
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            psi.Environment["PYTHONIOENCODING"] = "utf-8";
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = new Process { StartInfo = psi };
            var outSb = new StringBuilder(); var err = new StringBuilder();
            p.OutputDataReceived += (_, e) => { if (e.Data == null) return; if (onLine != null) onLine(e.Data); else outSb.AppendLine(e.Data); };
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (err) err.AppendLine(e.Data); };
            p.Start();
            p.BeginOutputReadLine(); p.BeginErrorReadLine();
            using (ct.Register(() => { try { p.Kill(true); } catch { } }))
                await p.WaitForExitAsync();
            ct.ThrowIfCancellationRequested();
            if (p.ExitCode != 0)
            {
                var msg = err.ToString().Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("ERROR")).LastOrDefault()
                          ?? err.ToString().Trim().Split('\n').LastOrDefault() ?? "yt-dlp falló";
                throw new InvalidOperationException(msg.Replace("ERROR: ", ""));
            }
            return outSb.ToString();
        }
    }
}
