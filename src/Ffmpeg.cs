using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Debug = UnityEngine.Debug;

namespace ScreenRecord
{
    public static class Ffmpeg
    {
        const string DownloadUrl = "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip";

        public static volatile string ExePath;
        public static volatile string Status = "FFmpeg: not checked";
        public static volatile bool Busy;
        public static volatile bool ProbeDone;
        public static float Progress;

        static readonly Dictionary<EncoderChoice, bool> available = new Dictionary<EncoderChoice, bool>();

        public static string BundledExe
        {
            get
            {
                string exeName = Path.DirectorySeparatorChar == '\\' ? "ffmpeg.exe" : "ffmpeg";
                return Path.Combine(Entrypoint.ModFolderPath, "ffmpeg", exeName);
            }
        }

        // Cherche ffmpeg : chemin perso (settings.json) -> dossier du mod -> PATH
        public static void Detect()
        {
            ExePath = null;
            ProbeDone = false;

            List<string> candidates = new List<string>();
            string configuredPath = NormalizeConfiguredPath(Settings.Data.ffmpegPath);
            if (!string.IsNullOrWhiteSpace(configuredPath)) candidates.Add(configuredPath);
            candidates.Add(BundledExe);
            candidates.Add("ffmpeg");

            foreach (string candidate in candidates)
            {
                foreach (string executable in ResolveCandidates(candidate))
                {
                    string runError;
                    if (RunQuick(executable, "-version", out runError))
                    {
                        ExePath = executable;
                        Status = "FFmpeg: OK (" + executable + ")";
                        Task.Run(() => Probe());
                        return;
                    }
                    if (candidate == configuredPath && !string.IsNullOrEmpty(runError))
                        configuredPath = configuredPath + " (" + runError + ")";
                }
            }

            Status = string.IsNullOrWhiteSpace(configuredPath)
                ? "FFmpeg: not found - install FFmpeg or set ffmpegPath in settings.json"
                : "FFmpeg: could not run '" + configuredPath + "'";
        }

        static string NormalizeConfiguredPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            path = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            if (path == "~") return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (path.StartsWith("~/", StringComparison.Ordinal))
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path.Substring(2));
            return path;
        }

        static IEnumerable<string> ResolveCandidates(string candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate)) yield break;

            if (Path.IsPathRooted(candidate) || candidate.IndexOf(Path.DirectorySeparatorChar) >= 0
                || candidate.IndexOf(Path.AltDirectorySeparatorChar) >= 0)
            {
                if (File.Exists(candidate)) yield return candidate;
                yield break;
            }

            string path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            string[] directories = path.Split(Path.PathSeparator);
            foreach (string directory in directories)
            {
                if (string.IsNullOrWhiteSpace(directory)) continue;

                string fullPath = Path.Combine(directory.Trim(), candidate);
                if (File.Exists(fullPath)) yield return fullPath;

                if (Path.DirectorySeparatorChar == '\\' && string.IsNullOrEmpty(Path.GetExtension(candidate)))
                {
                    string extensions = Environment.GetEnvironmentVariable("PATHEXT") ?? ".COM;.EXE;.BAT;.CMD";
                    foreach (string extension in extensions.Split(';'))
                    {
                        if (string.IsNullOrWhiteSpace(extension)) continue;
                        string withExtension = fullPath + extension;
                        if (File.Exists(withExtension)) yield return withExtension;
                    }
                }
            }
        }

        static bool RunQuick(string exe, string args)
        {
            string error;
            return RunQuick(exe, args, out error);
        }

        static bool RunQuick(string exe, string args, out string error)
        {
            error = null;
            StringBuilder output = new StringBuilder();
            StringBuilder stderr = new StringBuilder();
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = args,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (Process p = Process.Start(psi))
                {
                    p.OutputDataReceived += (s, e) =>
                    {
                        if (e.Data != null) lock (output) output.AppendLine(e.Data);
                    };
                    p.ErrorDataReceived += (s, e) =>
                    {
                        if (e.Data != null) lock (stderr) stderr.AppendLine(e.Data);
                    };
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(15000))
                    {
                        try { p.Kill(); } catch { }
                        error = "timed out";
                        return false;
                    }
                    p.WaitForExit();
                    if (p.ExitCode == 0) return true;

                    string detail;
                    lock (stderr) detail = stderr.ToString().Trim();
                    if (string.IsNullOrEmpty(detail))
                    {
                        lock (output) detail = output.ToString().Trim();
                    }
                    if (detail.Length > 300) detail = detail.Substring(0, 300);
                    error = "exit code " + p.ExitCode
                        + (string.IsNullOrEmpty(detail) ? string.Empty : ": " + detail);
                    return false;
                }
            }
            catch (Exception e)
            {
                error = e.GetType().Name + ": " + e.Message;
                return false;
            }
        }

        // Teste réellement chaque encodeur (liste != fonctionne : un GPU absent fait échouer l'encodage)
        static void Probe()
        {
            Dictionary<EncoderChoice, bool> res = new Dictionary<EncoderChoice, bool>();
            EncoderChoice[] all = { EncoderChoice.X264, EncoderChoice.Nvenc, EncoderChoice.Qsv, EncoderChoice.Amf };
            foreach (EncoderChoice e in all)
            {
                string enc = Name(e);
                string speedOptions = e == EncoderChoice.Nvenc ? "-preset p1"
                    : (e == EncoderChoice.Qsv ? "-preset veryfast"
                    : (e == EncoderChoice.Amf ? "-quality speed" : "-preset ultrafast"));
                res[e] = RunQuick(ExePath,
                    "-hide_banner -loglevel error -f lavfi -i color=c=black:s=256x256:r=30 -frames:v 5 -vf format="
                    + PixFmt(enc) + " -c:v " + enc + " " + speedOptions + " -f null -");
            }
            lock (available)
            {
                available.Clear();
                foreach (KeyValuePair<EncoderChoice, bool> kv in res) available[kv.Key] = kv.Value;
            }
            ProbeDone = true;
        }

        public static string Name(EncoderChoice e)
        {
            switch (e)
            {
                case EncoderChoice.Nvenc: return "h264_nvenc";
                case EncoderChoice.Qsv: return "h264_qsv";
                case EncoderChoice.Amf: return "h264_amf";
                default: return "libx264";
            }
        }

        static string PixFmt(string enc)
        {
            return enc == "h264_qsv" ? "nv12" : "yuv420p";
        }

        public static bool IsAvailable(EncoderChoice e)
        {
            if (e == EncoderChoice.X264) return true;
            lock (available)
            {
                bool v;
                return available.TryGetValue(e, out v) && v;
            }
        }

        public static EncoderChoice Resolve(int choice)
        {
            EncoderChoice c = (EncoderChoice)choice;
            if (c == EncoderChoice.Auto)
            {
                if (IsAvailable(EncoderChoice.Nvenc)) return EncoderChoice.Nvenc;
                if (IsAvailable(EncoderChoice.Qsv)) return EncoderChoice.Qsv;
                if (IsAvailable(EncoderChoice.Amf)) return EncoderChoice.Amf;
                return EncoderChoice.X264;
            }
            // Choix explicite : repli sur x264 si le test a eu lieu et que l'encodeur ne marche pas
            return (!ProbeDone || IsAvailable(c)) ? c : EncoderChoice.X264;
        }

        // Frames brutes RGBA sur stdin -> mkv. Le framerate d'entrée fixe les timestamps :
        // peu importe la vitesse réelle du jeu, la vidéo est à fps constant.
        public static string BuildArgs(EncoderChoice encoder, int w, int h, int fps, QualityLevel q,
            EncoderPreset preset, int bitrateMbps, bool flip, string outFile)
        {
            string enc = Name(encoder);
            string vf = (flip ? "vflip," : "") + "format=" + PixFmt(enc);
            string codec;
            preset = (EncoderPreset)Math.Max(0, Math.Min(2, (int)preset));

            if (encoder == EncoderChoice.X264)
            {
                int crf = q == QualityLevel.Low ? 26 : (q == QualityLevel.Medium ? 21 : 17);
                string x264Preset = preset == EncoderPreset.Fastest ? "ultrafast"
                    : (preset == EncoderPreset.Balanced ? "superfast" : "veryfast");
                codec = "-c:v libx264 -preset " + x264Preset;
                if (bitrateMbps > 0)
                {
                    long bitrate = bitrateMbps * 1000000L;
                    codec += " -b:v " + bitrate + " -maxrate " + bitrate + " -bufsize " + (bitrate * 2);
                }
                else
                {
                    codec += " -crf " + crf;
                }
            }
            else
            {
                double bpp = q == QualityLevel.Low ? 0.05 : (q == QualityLevel.Medium ? 0.09 : 0.14);
                long bitrate = bitrateMbps > 0
                    ? bitrateMbps * 1000000L
                    : (long)(w * (double)h * fps * bpp);
                if (encoder == EncoderChoice.Nvenc)
                {
                    string nvencPreset = preset == EncoderPreset.Fastest ? "p1"
                        : (preset == EncoderPreset.Balanced ? "p4" : "p7");
                    codec = "-c:v " + enc + " -preset " + nvencPreset + " -b:v " + bitrate;
                }
                else if (encoder == EncoderChoice.Qsv)
                {
                    string qsvPreset = preset == EncoderPreset.Fastest ? "veryfast"
                        : (preset == EncoderPreset.Balanced ? "medium" : "slow");
                    codec = "-c:v " + enc + " -preset " + qsvPreset + " -b:v " + bitrate;
                }
                else
                {
                    string amfQuality = preset == EncoderPreset.Fastest ? "speed"
                        : (preset == EncoderPreset.Balanced ? "balanced" : "quality");
                    codec = "-c:v " + enc + " -quality " + amfQuality + " -b:v " + bitrate;
                }
            }

            return "-y -hide_banner -loglevel warning"
                 + " -f rawvideo -pixel_format rgba -video_size " + w + "x" + h + " -framerate " + fps
                 + " -i pipe:0 -vf " + vf + " " + codec + " \"" + outFile + "\"";
        }

        // ---- Téléchargement automatique (Windows) ----
        public static async Task DownloadAsync()
        {
            if (Busy) return;
            if (Path.DirectorySeparatorChar != '\\')
            {
                Status = "FFmpeg: install it with your system package manager or set ffmpegPath in settings.json";
                return;
            }

            Busy = true;
            Progress = 0f;
            try
            {
                string dir = Path.Combine(Entrypoint.ModFolderPath, "ffmpeg");
                Directory.CreateDirectory(dir);
                string zip = Path.Combine(dir, "ffmpeg.zip");

                Status = "FFmpeg: downloading...";
                using (HttpClient http = new HttpClient())
                using (HttpResponseMessage resp = await http.GetAsync(DownloadUrl, HttpCompletionOption.ResponseHeadersRead))
                {
                    resp.EnsureSuccessStatusCode();
                    long total = resp.Content.Headers.ContentLength ?? 0;
                    using (Stream s = await resp.Content.ReadAsStreamAsync())
                    using (FileStream f = File.Create(zip))
                    {
                        byte[] buf = new byte[81920];
                        long read = 0;
                        int n;
                        while ((n = await s.ReadAsync(buf, 0, buf.Length)) > 0)
                        {
                            await f.WriteAsync(buf, 0, n);
                            read += n;
                            if (total > 0)
                            {
                                Progress = (float)read / total;
                                Status = "FFmpeg: downloading " + (int)(Progress * 100f) + "%";
                            }
                        }
                    }
                }

                Status = "FFmpeg: extracting...";
                using (FileStream fs = File.OpenRead(zip))
                using (ZipArchive za = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry entry = null;
                    foreach (ZipArchiveEntry e in za.Entries)
                    {
                        if (e.FullName.EndsWith("/bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase)) { entry = e; break; }
                    }
                    if (entry == null) throw new Exception("ffmpeg.exe not found in the archive");
                    using (Stream es = entry.Open())
                    using (FileStream outFs = File.Create(BundledExe))
                    {
                        es.CopyTo(outFs);
                    }
                }
                File.Delete(zip);

                Busy = false;
                Detect();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ScreenRecord] FFmpeg download failed: " + e);
                Status = "FFmpeg: download failed (" + e.Message + ") - see README";
            }
            finally
            {
                Busy = false;
            }
        }
    }
}
