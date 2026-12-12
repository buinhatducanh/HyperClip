using System;
using System.IO;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Net;
using System.Threading;

namespace FfmpegWrapper {
    class Program {
        static void Log(string msg) {
            try {
                string dataDir = Environment.GetEnvironmentVariable("HYPERCLIP_DATA_DIR");
                if (string.IsNullOrEmpty(dataDir)) {
                    dataDir = @"D:\HyperClip\HyperClip-TestCustomer-20260616-224538\HyperClip-Data";
                }
                string logFile = Path.Combine(dataDir, @"logs\wrapper.log");
                File.AppendAllText(logFile, string.Format("[{0:yyyy-MM-dd HH:mm:ss}] [ffmpeg_wrapper] {1}\r\n", DateTime.Now, msg));
            } catch {}
        }

        static double ReadMp4MvhdDuration(string filePath) {
            try {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                    long fileLen = fs.Length;
                    if (fileLen < 64) return 0;
                    byte[] hdr = new byte[16];
                    long pos = 0;
                    while (pos + 8 <= fileLen) {
                        fs.Seek(pos, SeekOrigin.Begin);
                        if (fs.Read(hdr, 0, 8) < 8) break;
                        uint size32 = (uint)((hdr[0] << 24) | (hdr[1] << 16) | (hdr[2] << 8) | hdr[3]);
                        long boxSize = size32;
                        int headerBytes = 8;
                        if (boxSize == 1) {
                            if (pos + 16 > fileLen || fs.Read(hdr, 8, 8) < 8) break;
                            ulong size64 = ((ulong)hdr[8] << 56) | ((ulong)hdr[9] << 48) | ((ulong)hdr[10] << 40) | ((ulong)hdr[11] << 32)
                                         | ((ulong)hdr[12] << 24) | ((ulong)hdr[13] << 16) | ((ulong)hdr[14] << 8) | hdr[15];
                            boxSize = (long)size64;
                            headerBytes = 16;
                        } else if (boxSize == 0) {
                            boxSize = fileLen - pos;
                        }
                        if (boxSize < headerBytes || pos + boxSize > fileLen) break;
                        if (hdr[4] == 'm' && hdr[5] == 'o' && hdr[6] == 'o' && hdr[7] == 'v') {
                            long subPos = pos + headerBytes;
                            long moovEnd = pos + boxSize;
                            while (subPos + 8 <= moovEnd) {
                                fs.Seek(subPos, SeekOrigin.Begin);
                                if (fs.Read(hdr, 0, 8) < 8) break;
                                uint subSize = (uint)((hdr[0] << 24) | (hdr[1] << 16) | (hdr[2] << 8) | hdr[3]);
                                if (subSize < 8 || subPos + subSize > moovEnd) break;
                                if (hdr[4] == 'm' && hdr[5] == 'v' && hdr[6] == 'h' && hdr[7] == 'd') {
                                    byte[] mvhd = new byte[32];
                                    fs.Seek(subPos + 8, SeekOrigin.Begin);
                                    int r = fs.Read(mvhd, 0, Math.Min(32, (int)subSize - 8));
                                    if (r >= 20 && mvhd[0] == 0) {
                                        uint ts = (uint)((mvhd[12] << 24) | (mvhd[13] << 16) | (mvhd[14] << 8) | mvhd[15]);
                                        uint dur = (uint)((mvhd[16] << 24) | (mvhd[17] << 16) | (mvhd[18] << 8) | mvhd[19]);
                                        if (ts > 0) return (double)dur / ts;
                                    } else if (r >= 32 && mvhd[0] == 1) {
                                        uint ts = (uint)((mvhd[20] << 24) | (mvhd[21] << 16) | (mvhd[22] << 8) | mvhd[23]);
                                        ulong dur = ((ulong)mvhd[24] << 56) | ((ulong)mvhd[25] << 48) | ((ulong)mvhd[26] << 40) | ((ulong)mvhd[27] << 32)
                                                  | ((ulong)mvhd[28] << 24) | ((ulong)mvhd[29] << 16) | ((ulong)mvhd[30] << 8) | mvhd[31];
                                        if (ts > 0) return (double)dur / ts;
                                    }
                                    return 0;
                                }
                                subPos += subSize;
                            }
                            return 0;
                        }
                        pos += boxSize;
                    }
                }
            } catch {}
            return 0;
        }

        static double GetMediaDuration(string filePath, string ffmpegPath) {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return 0;
            if (filePath.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) || filePath.EndsWith(".m4a", StringComparison.OrdinalIgnoreCase) || filePath.EndsWith(".mov", StringComparison.OrdinalIgnoreCase)) {
                double fastDur = ReadMp4MvhdDuration(filePath);
                if (fastDur > 0.1) return fastDur;
            }
            try {
                ProcessStartInfo psi = new ProcessStartInfo {
                    FileName = ffmpegPath,
                    Arguments = string.Format("-i \"{0}\"", filePath),
                    UseShellExecute = false,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (Process p = Process.Start(psi)) {
                    string err = p.StandardError.ReadToEnd();
                    p.WaitForExit(3000);
                    Match m = Regex.Match(err, @"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)");
                    if (m.Success) {
                        int hours = int.Parse(m.Groups[1].Value);
                        int mins = int.Parse(m.Groups[2].Value);
                        double secs = double.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture);
                        return hours * 3600.0 + mins * 60.0 + secs;
                    }
                }
            } catch {}
            return 0;
        }

        static string ResolveThumbnail(string inputVideoPath, string outputPath, string allArgs, string dataDir) {
            string vid = null;
            if (!string.IsNullOrEmpty(inputVideoPath)) {
                Match m = Regex.Match(Path.GetFileName(inputVideoPath), @"([a-zA-Z0-9_-]{11})");
                if (m.Success) vid = m.Groups[1].Value;
            }
            if (string.IsNullOrEmpty(vid) && !string.IsNullOrEmpty(outputPath)) {
                Match m = Regex.Match(Path.GetFileName(outputPath), @"([a-zA-Z0-9_-]{11})");
                if (m.Success) vid = m.Groups[1].Value;
            }
            if (string.IsNullOrEmpty(vid) && !string.IsNullOrEmpty(allArgs)) {
                Match m = Regex.Match(allArgs, @"([a-zA-Z0-9_-]{11})");
                if (m.Success) vid = m.Groups[1].Value;
            }
            if (string.IsNullOrEmpty(vid)) return null;

            // 1a. Fast direct lookups first (avoid slow SearchOption.AllDirectories across large archives)
            string effectiveDataDir = dataDir ?? @"D:\HyperClip\HyperClip-TestCustomer-20260616-224538\HyperClip-Data";
            string channelsDir = Path.Combine(effectiveDataDir, @"media\channels");
            if (Directory.Exists(channelsDir)) {
                try {
                    foreach (string chDir in Directory.GetDirectories(channelsDir)) {
                        string thumbDir = Path.Combine(chDir, "thumbnails");
                        if (!Directory.Exists(thumbDir)) continue;
                        foreach (string ext in new string[] { ".jpg", ".png", ".webp" }) {
                            string cand = Path.Combine(thumbDir, vid + ext);
                            if (File.Exists(cand)) return cand;
                        }
                    }
                } catch {}
            }

            // 1b. Search in HyperClip media cache and download folders (fast top-level check, then fallback AllDirectories)
            string[] searchRoots = new string[] {
                Path.Combine(effectiveDataDir, "media"),
                @"D:\HyperClip\HyperClip-Data\media",
                @"D:\HyperClip\HyperClipB-Data\media",
                @"D:\CapCutをダウンロード",
                @"D:\CapCutで編集しました"
            };
            foreach (string mr in searchRoots) {
                if (!Directory.Exists(mr)) continue;
                try {
                    foreach (string ext in new string[] { ".jpg", ".png", ".webp" }) {
                        string directCand = Path.Combine(mr, vid + ext);
                        if (File.Exists(directCand)) return directCand;
                    }
                } catch {}
            }
            foreach (string mr in searchRoots) {
                if (Directory.Exists(mr)) {
                    try {
                        string[] files = Directory.GetFiles(mr, vid + ".*", SearchOption.AllDirectories);
                        foreach (string f in files) {
                            if (f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)) {
                                Log("[CanvaHook] Found cached thumbnail: " + f);
                                return f;
                            }
                        }
                    } catch {}
                }
            }

            // 2. Search alongside input video or output video
            string[] dirsToCheck = new string[] {
                !string.IsNullOrEmpty(inputVideoPath) ? Path.GetDirectoryName(inputVideoPath) : null,
                !string.IsNullOrEmpty(outputPath) ? Path.GetDirectoryName(outputPath) : null
            };
            foreach (string dir in dirsToCheck) {
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) {
                    foreach (string ext in new string[] { ".jpg", ".png", ".webp" }) {
                        string cand = Path.Combine(dir, vid + ext);
                        if (File.Exists(cand)) return cand;
                    }
                }
            }

            // 3. Online fetch from YouTube CDN
            try {
                string tempThumb = Path.Combine(Path.GetTempPath(), "yt_thumb_" + vid + ".jpg");
                if (File.Exists(tempThumb) && new FileInfo(tempThumb).Length > 2000) return tempThumb;
                using (WebClient wc = new WebClient()) {
                    wc.Headers.Add("User-Agent", "Mozilla/5.0");
                    try {
                        wc.DownloadFile("https://i.ytimg.com/vi/" + vid + "/maxresdefault.jpg", tempThumb);
                        if (File.Exists(tempThumb) && new FileInfo(tempThumb).Length > 2000) return tempThumb;
                    } catch {
                        wc.DownloadFile("https://i.ytimg.com/vi/" + vid + "/hqdefault.jpg", tempThumb);
                        if (File.Exists(tempThumb) && new FileInfo(tempThumb).Length > 2000) return tempThumb;
                    }
                }
            } catch {}

            return null;
        }

        static Bitmap LoadImageWithoutLock(string path) {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try {
                byte[] bytes = File.ReadAllBytes(path);
                using (MemoryStream ms = new MemoryStream(bytes))
                using (Image img = Image.FromStream(ms)) {
                    return new Bitmap(img);
                }
            } catch {
                return null;
            }
        }

        static string ResolveCustomBackground(string dataDir, string resolvedThumbPath) {
            // 1. Check settings.json for canvaCustomBgEnabled and canvaCustomBgPath
            try {
                string setPath = Path.Combine(dataDir ?? @"D:\HyperClip\HyperClip-TestCustomer-20260616-224538\HyperClip-Data", @".hyperclip\settings.json");
                if (File.Exists(setPath)) {
                    string json = File.ReadAllText(setPath);
                    Match mEn = Regex.Match(json, @"""canvaCustomBgEnabled""\s*:\s*(true|false)", RegexOptions.IgnoreCase);
                    bool isCustomEnabled = mEn.Success && mEn.Groups[1].Value.Equals("true", StringComparison.OrdinalIgnoreCase);

                    if (isCustomEnabled) {
                        Match mPath = Regex.Match(json, @"""canvaCustomBgPath""\s*:\s*""((?:\\.|[^""])+)""");
                        if (mPath.Success) {
                            string rawPath = mPath.Groups[1].Value;
                            try { rawPath = Regex.Unescape(rawPath); } catch { rawPath = rawPath.Replace(@"\\", @"\"); }
                            if (File.Exists(rawPath)) {
                                Log("[CanvaHook] Mode 2: Found configured custom background in settings.json: " + rawPath);
                                return rawPath;
                            }
                        }
                    }
                }
            } catch {}

            // 2. Check channel-specific custom background alongside the thumbnail
            if (!string.IsNullOrEmpty(resolvedThumbPath) && File.Exists(resolvedThumbPath)) {
                try {
                    string thumbDir = Path.GetDirectoryName(resolvedThumbPath);
                    string chDir = Path.GetDirectoryName(thumbDir);
                    if (!string.IsNullOrEmpty(chDir) && Directory.Exists(chDir)) {
                        foreach (string ext in new string[] { ".jpg", ".png", ".jpeg", ".webp" }) {
                            string cand = Path.Combine(chDir, "custom_bg" + ext);
                            if (File.Exists(cand)) {
                                Log("[CanvaHook] Mode 2: Found channel custom background: " + cand);
                                return cand;
                            }
                        }
                    }
                } catch {}
            }

            // 3. Check global custom background file (custom_bg.jpg / png)
            string[] candDirs = new string[] {
                dataDir ?? @"D:\HyperClip\HyperClip-TestCustomer-20260616-224538\HyperClip-Data",
                @"D:\HyperClip\HyperClip-TestCustomer-20260616-224538",
                AppDomain.CurrentDomain.BaseDirectory
            };
            foreach (string cd in candDirs) {
                if (!string.IsNullOrEmpty(cd) && Directory.Exists(cd)) {
                    foreach (string ext in new string[] { ".jpg", ".png", ".jpeg", ".webp" }) {
                        string cand = Path.Combine(cd, "custom_bg" + ext);
                        if (File.Exists(cand)) {
                            Log("[CanvaHook] Mode 2: Found global custom background file: " + cand);
                            return cand;
                        }
                    }
                }
            }

            // If none found / not enabled -> Mode 1 (default to YouTube thumbnail)
            return null;
        }

        static void EnsureCanvaHookBackground(string bgPath, string thumbPath, string customBgPath, string renderRes, bool allowCreate) {
            if (string.IsNullOrEmpty(bgPath) || (!allowCreate && !File.Exists(bgPath))) return;
            string marker = bgPath + ".canva_v2";
            if (File.Exists(marker) && File.Exists(bgPath)) return;
            try {
                string bgDir = Path.GetDirectoryName(bgPath);
                if (!string.IsNullOrEmpty(bgDir) && !Directory.Exists(bgDir)) Directory.CreateDirectory(bgDir);
            } catch {}

            string mutexName = "Global\\CanvaHook_" + Regex.Replace(Path.GetFileName(bgPath), @"[^a-zA-Z0-9_]", "_");
            bool acquired = false;
            Mutex mutex = null;
            try {
                mutex = new Mutex(false, mutexName);
                acquired = mutex.WaitOne(8000, false);
            } catch {}

            try {
                if (File.Exists(marker)) return;

                int cw = (renderRes == "720p") ? 720 : 1080;
                int ch = (renderRes == "720p") ? 1280 : 1920;
                int hookW = (renderRes == "720p") ? 648 : 972;
                int hookH = (renderRes == "720p") ? 365 : 548;
                int hookX = (renderRes == "720p") ? 36 : 54;
                int hookY = (renderRes == "720p") ? 72 : 108;

                // Load YouTube Thumbnail (for Top Hook, and for bg if Mode 1)
                Bitmap thumb = (!string.IsNullOrEmpty(thumbPath)) ? LoadImageWithoutLock(thumbPath) : null;

                // Determine background source image:
                // Mode 2: User custom background (if present)
                // Mode 1: YouTube video thumbnail (default)
                Bitmap bgSource = null;
                bool isCustomBg = false;
                if (!string.IsNullOrEmpty(customBgPath) && File.Exists(customBgPath)) {
                    bgSource = LoadImageWithoutLock(customBgPath);
                    if (bgSource != null) isCustomBg = true;
                }
                if (bgSource == null) {
                    bgSource = thumb;
                }

                using (Bitmap finalBmp = new Bitmap(cw, ch, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(finalBmp)) {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.SmoothingMode = SmoothingMode.HighQuality;

                    // 1. Smart-Scale (Aspect-Fill / Center-Crop Cover) - Sharp Background, NO BLUR
                    if (bgSource != null) {
                        double scaleX = (double)cw / bgSource.Width;
                        double scaleY = (double)ch / bgSource.Height;
                        double scale = Math.Max(scaleX, scaleY);

                        int renderW = (int)Math.Ceiling(bgSource.Width * scale);
                        int renderH = (int)Math.Ceiling(bgSource.Height * scale);
                        int renderX = (int)Math.Floor((cw - renderW) / 2.0);
                        int renderY = (int)Math.Floor((ch - renderH) / 2.0);

                        g.DrawImage(bgSource, new Rectangle(renderX, renderY, renderW, renderH));
                    }

                    // 2. Draw Sharp Hook Thumbnail at Top (Always YouTube thumbnail!)
                    if (thumb != null) {
                        double thumbRatio = (double)thumb.Width / thumb.Height;
                        if (Math.Abs(thumbRatio - 4.0 / 3.0) < 0.08) {
                            // YouTube 4:3 letterboxed thumbnail (hqdefault.jpg): crop black bars to clean 16:9
                            int cropH = (int)Math.Round(thumb.Width * 9.0 / 16.0);
                            int cropY = Math.Max(0, (thumb.Height - cropH) / 2);
                            Rectangle srcRect = new Rectangle(0, cropY, thumb.Width, Math.Min(cropH, thumb.Height - cropY));
                            g.DrawImage(thumb, new Rectangle(hookX, hookY, hookW, hookH), srcRect, GraphicsUnit.Pixel);
                        } else {
                            g.DrawImage(thumb, new Rectangle(hookX, hookY, hookW, hookH));
                        }
                    }

                    // Save atomically to avoid file lock contention
                    string tmpSave = bgPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    finalBmp.Save(tmpSave, ImageFormat.Png);
                    for (int retry = 0; retry < 5; retry++) {
                        try {
                            File.Copy(tmpSave, bgPath, true);
                            break;
                        } catch {
                            Thread.Sleep(100);
                        }
                    }
                    try { File.Delete(tmpSave); } catch {}
                }

                if (bgSource != null && bgSource != thumb) {
                    bgSource.Dispose();
                }
                if (thumb != null) {
                    thumb.Dispose();
                }

                File.WriteAllText(marker, DateTime.Now.ToString());
                string modeDesc = isCustomBg ? ("Mode 2 (Smart-Scaled Custom BG: " + customBgPath + ")") : "Mode 1 (Default YouTube Thumbnail BG)";
                Log("[CanvaHook] Successfully updated composite background to 9:16 layout using " + modeDesc + ": " + bgPath);
            } catch (Exception ex) {
                Log("[CanvaHook] Failed to generate composite background: " + ex.Message);
            } finally {
                if (acquired && mutex != null) {
                    try { mutex.ReleaseMutex(); } catch {}
                }
                if (mutex != null) {
                    try { mutex.Close(); } catch {}
                }
            }
        }

        static void QuarantineWorkspaces(string dataDir, string videoId) {
            try {
                string wsFile = Path.Combine(dataDir, @".hyperclip\workspaces.json");
                if (File.Exists(wsFile)) {
                    string content = File.ReadAllText(wsFile);
                    if (content.Contains(videoId)) {
                        string pattern = @"\{[^{}]*\}";
                        string updated = Regex.Replace(content, pattern, m => {
                            string b = m.Value;
                            if (b.Contains("\"" + videoId + "\"") && !b.Contains("\"status\": \"done\"") && !b.Contains("\"status\": \"rendered\"")) {
                                b = Regex.Replace(b, @"""status""\s*:\s*""[^""]+""", @"""status"": ""skipped""");
                                b = Regex.Replace(b, @"""error""\s*:\s*[^,\r\n]+", @"""error"": ""Bỏ qua video cũ theo setting age ([AgeGate] Quarantined)""");
                            }
                            return b;
                        }, RegexOptions.Singleline);
                        if (updated != content) {
                            File.WriteAllText(wsFile, updated);
                            Log("[AgeGate] Cleanly updated workspaces.json for " + videoId + " to skipped.");
                        }
                    }
                }
            } catch (Exception ex) {
                Log("[AgeGate] Error updating workspaces: " + ex.Message);
            }
        }

        static int RunProcess(string exe, string[] argList) {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = exe;
            string fullArgs = "";
            foreach (string a in argList) {
                if (fullArgs.Length > 0) fullArgs += " ";
                if (string.IsNullOrEmpty(a)) fullArgs += "\"\"";
                else if (!a.Contains(" ") && !a.Contains("\"")) fullArgs += a;
                else fullArgs += "\"" + a.Replace("\"", "\\\"") + "\"";
            }
            psi.Arguments = fullArgs;
            psi.UseShellExecute = false;
            Process p = Process.Start(psi);
            p.WaitForExit();
            return p.ExitCode;
        }

        static bool IsProbeOnlyCall(string[] args) {
            if (args.Length == 0 || args.Length > 4) return false;
            foreach (string a in args) {
                if (a == "-version" || a == "-encoders" || a == "-decoders" || a == "-hwaccels" || a == "-filters" || a == "-formats" || a == "-h" || a == "-help") {
                    return true;
                }
            }
            return false;
        }

        static int Main(string[] args) {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string realFfmpeg = Path.Combine(exeDir, "ffmpeg_real.exe");

            // Fallback if real ffmpeg not renamed yet
            if (!File.Exists(realFfmpeg)) {
                string origFfmpeg = Path.Combine(exeDir, "ffmpeg_orig.exe");
                if (File.Exists(origFfmpeg)) realFfmpeg = origFfmpeg;
            }

            if (IsProbeOnlyCall(args)) {
                if (!File.Exists(realFfmpeg)) {
                    Console.Error.WriteLine("[ffmpeg_wrapper] ffmpeg_real.exe not found: " + realFfmpeg);
                    return 1;
                }
                return RunProcess(realFfmpeg, args);
            }

            // 1. Read settings to get part durations and quality
            double trimLimit = 10.0;
            double p1 = 3.0;
            bool autoSplitEnabled = true;
            int p1Sec = 180;
            int p2Sec = 210;
            int p3Sec = 210;
            string renderRes = "1080p";
            string dataDir = Environment.GetEnvironmentVariable("HYPERCLIP_DATA_DIR");
            if (string.IsNullOrEmpty(dataDir)) {
                dataDir = @"D:\HyperClip\HyperClip-TestCustomer-20260616-224538\HyperClip-Data";
            }

            // AgeGate Check: Refuse to render any video quarantined as too old
            string combinedArgs = string.Join(" ", args);
            string targetVid = null;

            // 1. From standard output or input file paths: \VID_YYYYMMDD_
            Match mV1 = Regex.Match(combinedArgs, @"[\\/]([a-zA-Z0-9_-]{11})_\d{8}_\d{6}");
            if (mV1.Success) targetVid = mV1.Groups[1].Value;

            // 2. From PART n_VID.mp4
            if (string.IsNullOrEmpty(targetVid)) {
                Match mPart = Regex.Match(combinedArgs, @"(?:PART \d+_)([a-zA-Z0-9_-]{11})");
                if (mPart.Success) targetVid = mPart.Groups[1].Value;
            }

            // 3. From workspace id ws-ch-XXXX in workspaces.json
            if (string.IsNullOrEmpty(targetVid)) {
                Match mWs = Regex.Match(combinedArgs, @"(ws-ch-\d+)");
                if (mWs.Success) {
                    string wsId = mWs.Groups[1].Value;
                    string wsFile = Path.Combine(dataDir, @".hyperclip\workspaces.json");
                    try {
                        if (File.Exists(wsFile)) {
                            string wsContent = File.ReadAllText(wsFile);
                            Match mVidWs = Regex.Match(wsContent, @"""" + Regex.Escape(wsId) + @"(?:-part\d+)?""[^}]*?""video_id""\s*:\s*""([a-zA-Z0-9_-]{11})""");
                            if (mVidWs.Success) targetVid = mVidWs.Groups[1].Value;
                        }
                    } catch {}
                }
            }

            // AgeGate: NEVER fail an active -hwaccel video render here (returning non-zero on NVDEC causes Rust to disable GPU decode for the entire session!).
            string combinedArgsLower = combinedArgs.ToLowerInvariant();
            bool isPrewarmImageCmd = !combinedArgsLower.Contains("-hwaccel") &&
                (combinedArgsLower.EndsWith(".png") || combinedArgsLower.EndsWith(".jpg") || combinedArgsLower.EndsWith(".jpeg") || combinedArgsLower.Contains("_composite_bg.png"));
            if (isPrewarmImageCmd && !string.IsNullOrEmpty(targetVid)) {
                string qFile = Path.Combine(dataDir, @".hyperclip\skipped_too_old.json");
                try {
                    if (File.Exists(qFile)) {
                        string qJson = File.ReadAllText(qFile);
                        if (qJson.Contains("\"" + targetVid + "\"")) {
                            Log("[AgeGate] Intercepted pre-warm for quarantined video " + targetVid + " -> Aborting before render!");
                            Console.Error.WriteLine("[AgeGate] Video " + targetVid + " is quarantined (too old). Aborting render.");
                            QuarantineWorkspaces(dataDir, targetVid);
                            return 1;
                        }
                    }
                } catch {}
            }

            try {
                string setPath = Path.Combine(dataDir, @".hyperclip\settings.json");
                if (File.Exists(setPath)) {
                    string json = File.ReadAllText(setPath);
                    if (Regex.IsMatch(json, @"""autoSplitEnabled""\s*:\s*false")) {
                        autoSplitEnabled = false;
                    }

                    Match mRes = Regex.Match(json, @"""autoRenderResolution""\s*:\s*""([^""]+)""");
                    if (mRes.Success) {
                        renderRes = mRes.Groups[1].Value.ToLowerInvariant();
                    }

                    Match mTrim = Regex.Match(json, @"""defaultTrimLimit""\s*:\s*([0-9\.]+)");
                    if (mTrim.Success) {
                        double.TryParse(mTrim.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out trimLimit);
                    }

                    Match mMode = Regex.Match(json, @"""autoSplitMode""\s*:\s*""([^""]+)""");
                    string splitMode = mMode.Success ? mMode.Groups[1].Value : "parts";

                    int parts = 3;
                    Match mParts = Regex.Match(json, @"""autoSplitParts""\s*:\s*([0-9]+)");
                    if (mParts.Success) {
                        int.TryParse(mParts.Groups[1].Value, out parts);
                    }

                    Match mSub = Regex.Match(json, @"""autoSplitSubMode""\s*:\s*""([^""]+)""");
                    string subMode = mSub.Success ? mSub.Groups[1].Value : "";

                    Match mMin = Regex.Match(json, @"""autoSplitMinutes""\s*:\s*([0-9\.]+)");
                    if (mMin.Success) {
                        double minVal = 0;
                        if (double.TryParse(mMin.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out minVal) && minVal > 0) {
                            p1 = minVal;
                        }
                    }

                    Match mP1 = Regex.Match(json, @"""autoSplitCustomP1""\s*:\s*([0-9\.]+)");
                    if (mP1.Success) {
                        double cp1 = 0;
                        if (double.TryParse(mP1.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out cp1) && cp1 > 0) {
                            p1 = cp1;
                        }
                    }

                    int totalTrimSec = (int)Math.Max(60, Math.Round(trimLimit * 60.0));
                    if (splitMode == "minutes" || subMode == "custom_p1" || (p1 > 0 && splitMode != "parts")) {
                        p1Sec = (int)Math.Min(totalTrimSec, Math.Max(1, Math.Round(p1 * 60.0)));
                        int remSec = Math.Max(0, totalTrimSec - p1Sec);
                        if (remSec < 30) {
                            p1Sec = totalTrimSec;
                            p2Sec = 0;
                            p3Sec = 0;
                            parts = 1;
                        } else if (remSec < 60 || parts == 2) {
                            p2Sec = remSec;
                            p3Sec = 0;
                            parts = 2;
                        } else {
                            p2Sec = (int)Math.Ceiling(remSec / 2.0);
                            p3Sec = remSec - p2Sec;
                            parts = 3;
                        }
                    } else if (parts == 2 || subMode == "parts_2") {
                        p1Sec = (int)Math.Ceiling(totalTrimSec / 2.0);
                        p2Sec = totalTrimSec - p1Sec;
                        p3Sec = 0;
                    } else {
                        p1Sec = (int)Math.Ceiling(totalTrimSec / 3.0);
                        p2Sec = (int)Math.Ceiling((totalTrimSec - p1Sec) / 2.0);
                        p3Sec = totalTrimSec - p1Sec - p2Sec;
                    }
                }
            } catch { }

            // 2. Identify target part and streams from arguments
            int partNum = 0;
            string inputPath = null;
            string outputPath = null;
            string bgPath = null;

            for (int i = 0; i < args.Length; i++) {
                if (args[i] == "-i" && i + 1 < args.Length) {
                    string cand = args[i + 1];
                    string ext = Path.GetExtension(cand).ToLowerInvariant();
                    if (cand.EndsWith("composite_bg.png", StringComparison.OrdinalIgnoreCase)) {
                        bgPath = cand;
                    } else if (ext == ".mp4" || ext == ".mkv" || ext == ".webm" || ext == ".mov" || ext == ".ts" || cand.Contains("_part")) {
                        inputPath = cand;
                    } else if (string.IsNullOrEmpty(inputPath)) {
                        inputPath = cand;
                    }
                }
            }
            if (args.Length > 0 && !args[args.Length - 1].StartsWith("-")) {
                outputPath = args[args.Length - 1];
            }

            string allArgs = string.Join(" ", args);
            bool isChunk = Regex.IsMatch(allArgs, @"_chunk|_c\d+_");
            bool isOutputTemp = !string.IsNullOrEmpty(outputPath) && (outputPath.Contains(@"\temp\") || outputPath.Contains("/temp/"));
            bool isOutputImage = !string.IsNullOrEmpty(outputPath) && (outputPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || outputPath.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || outputPath.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase));
            bool isChunkOrTemp = isChunk || isOutputTemp || isOutputImage;

            // Fast intercept for composite_bg.png generation: bypass ffmpeg gblur double-work completely!
            if (isOutputImage && !string.IsNullOrEmpty(outputPath) && outputPath.EndsWith("composite_bg.png", StringComparison.OrdinalIgnoreCase)) {
                try {
                    // Reuse base workspace composite_bg.png for -part2 / -part3 if already generated
                    string baseBg = Regex.Replace(outputPath, @"-part\d+(_composite_bg\.png)$", "$1", RegexOptions.IgnoreCase);
                    if (!string.Equals(baseBg, outputPath, StringComparison.OrdinalIgnoreCase) && File.Exists(baseBg) && File.Exists(baseBg + ".canva_v2")) {
                        File.Copy(baseBg, outputPath, true);
                        File.Copy(baseBg + ".canva_v2", outputPath + ".canva_v2", true);
                        Log("[CanvaHook] Instant sibling reuse of composite background: " + outputPath);
                        return 0;
                    }
                    string resolvedThumbPre = ResolveThumbnail(inputPath, outputPath, allArgs, dataDir);
                    string resolvedCustomBgPre = ResolveCustomBackground(dataDir, resolvedThumbPre);
                    EnsureCanvaHookBackground(outputPath, resolvedThumbPre, resolvedCustomBgPre, renderRes, true);
                    if (File.Exists(outputPath) && File.Exists(outputPath + ".canva_v2") && new FileInfo(outputPath).Length > 1000) {
                        return 0;
                    }
                } catch {}
            }

            // Chunk Render Safeguard: Cap chunk duration if it exceeds actual input video duration (skip probe for chunk0 at seek=0)
            if (isChunk && autoSplitEnabled && !string.IsNullOrEmpty(inputPath) && File.Exists(inputPath)) {
                double seekSec = 0;
                for (int i = 0; i < args.Length; i++) {
                    if (args[i] == "-ss" && i + 1 < args.Length) {
                        double.TryParse(args[i + 1], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out seekSec);
                        break;
                    }
                }
                if (seekSec > 0) {
                    double inputDur = GetMediaDuration(inputPath, realFfmpeg);
                    if (inputDur > 0) {
                        double reqDur = 0;
                        int tIdx = -1;
                        for (int i = 0; i < args.Length; i++) {
                            if (args[i] == "-t" && i + 1 < args.Length) {
                                double.TryParse(args[i + 1], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out reqDur);
                                tIdx = i + 1;
                                break;
                            }
                        }
                        if (tIdx != -1 && reqDur > 0 && (seekSec + reqDur) > (inputDur + 0.5)) {
                            double maxDur = Math.Max(0.5, inputDur - seekSec);
                            Log(string.Format("Chunk duration exceeds input duration: seek={0} req={1} inputDur={2} -> Capping -t to {3:F2}",
                                seekSec, reqDur, inputDur, maxDur));
                            string[] chunkArgs = (string[])args.Clone();
                            chunkArgs[tIdx] = maxDur.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
                            for (int i = 0; i < chunkArgs.Length; i++) {
                                if (chunkArgs[i] == "-filter_complex" && i + 1 < chunkArgs.Length) {
                                    string fc = chunkArgs[i + 1];
                                    string newFc = Regex.Replace(fc, @"duration=([0-9\.]+)", "duration=" + maxDur.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
                                    chunkArgs[i + 1] = newFc;
                                }
                            }
                            args = chunkArgs;
                        }
                    }
                }
            }

            // Detect partNum only for final renders or trim operations
            if (!isChunkOrTemp) {
                string combined = (inputPath ?? "") + " " + (outputPath ?? "");
                Match mPart = Regex.Match(combined, @"(?:[_-]part|PART\s*)(\d+)", RegexOptions.IgnoreCase);
                if (mPart.Success) {
                    int.TryParse(mPart.Groups[1].Value, out partNum);
                } else {
                    mPart = Regex.Match(allArgs, @"(?:[_-]part|PART\s*)(\d+)", RegexOptions.IgnoreCase);
                    if (mPart.Success) {
                        int.TryParse(mPart.Groups[1].Value, out partNum);
                    }
                    // Note: Do NOT force partNum = 1 for .trim.tmp (maybe_trim_file).
                    // Rust's ChunkRender plans chunks using the full trimmed duration;
                    // shrinking .trim.tmp to p1Sec here causes ChunkRender to fail and fall back to slow single-pass.
                }
            }

            // Read sidecar metadata if available
            try {
                string[] checkPaths = new string[] { inputPath, outputPath };
                foreach (string cp in checkPaths) {
                    if (string.IsNullOrEmpty(cp)) continue;
                    string dir = Path.GetDirectoryName(cp);
                    string fn = Path.GetFileName(cp);
                    if (string.IsNullOrEmpty(dir)) dir = ".";
                    Match mVid = Regex.Match(fn, @"([a-zA-Z0-9_-]{11})");
                    if (mVid.Success) {
                        string vid = mVid.Groups[1].Value;
                        string[] candMeta = new string[] {
                            Path.Combine(dir, vid + "_master.mp4.meta.json"),
                            Path.Combine(dir, fn + ".meta.json")
                        };
                        foreach (string cm in candMeta) {
                            if (File.Exists(cm)) {
                                string meta = File.ReadAllText(cm);
                                Match mSavedP1 = Regex.Match(meta, @"""p1Sec""\s*:\s*([0-9\.]+)");
                                Match mSavedP2 = Regex.Match(meta, @"""p2Sec""\s*:\s*([0-9\.]+)");
                                Match mSavedP3 = Regex.Match(meta, @"""p3Sec""\s*:\s*([0-9\.]+)");
                                int sp1 = 0, sp2 = 0, sp3 = 0;
                                if (mSavedP1.Success && int.TryParse(mSavedP1.Groups[1].Value, out sp1) && sp1 > 0) p1Sec = sp1;
                                if (mSavedP2.Success && int.TryParse(mSavedP2.Groups[1].Value, out sp2) && sp2 > 0) p2Sec = sp2;
                                if (mSavedP3.Success && int.TryParse(mSavedP3.Groups[1].Value, out sp3) && sp3 > 0) p3Sec = sp3;
                                break;
                            }
                        }
                    }
                }
            } catch {}

            int durSec = 0;
            if (partNum == 1) {
                durSec = p1Sec;
            } else if (partNum == 2) {
                durSec = p2Sec;
            } else if (partNum >= 3) {
                durSec = p3Sec;
            }

            double actDur = 0;
            if (!isChunkOrTemp && autoSplitEnabled && partNum > 0 && !string.IsNullOrEmpty(inputPath) && File.Exists(inputPath)) {
                actDur = GetMediaDuration(inputPath, realFfmpeg);
            }

            int targetT = durSec;
            if (partNum == 1) {
                targetT = (actDur > 0.5 && actDur < p1Sec) ? (int)Math.Floor(actDur) : p1Sec;
            } else if (partNum >= 2) {
                if (actDur > 0.5) targetT = (int)Math.Round(actDur);
                else targetT = durSec;
            }

            // 3. Inject Canva Hook background if composite_bg.png is present (skip disk scans when .canva_v2 marker exists)
            if (!string.IsNullOrEmpty(bgPath) && File.Exists(bgPath) && !File.Exists(bgPath + ".canva_v2")) {
                string resolvedThumb = ResolveThumbnail(inputPath, outputPath, allArgs, dataDir);
                string resolvedCustomBg = ResolveCustomBackground(dataDir, resolvedThumb);
                EnsureCanvaHookBackground(bgPath, resolvedThumb, resolvedCustomBg, renderRes, false);
            }

            // 4. Transform arguments
            string[] modifiedArgs = (string[])args.Clone();

            // 4a. Canva Hook Filtergraph Transformation (Applies to both chunks and full renders, scale or scale_cuda)
            for (int i = 0; i < modifiedArgs.Length; i++) {
                if (modifiedArgs[i] == "-filter_complex" && i + 1 < modifiedArgs.Length) {
                    string fc = modifiedArgs[i + 1];
                    if (fc.Contains("overlay") && (fc.Contains("composite_bg") || !string.IsNullOrEmpty(bgPath))) {
                        string canvaFc = fc;
                        if (renderRes == "720p") {
                            canvaFc = Regex.Replace(canvaFc, @"(scale(?:_cuda)?)=720:720", "${1}=720:405");
                            canvaFc = Regex.Replace(canvaFc, @"(scale(?:_cuda)?)=1080:1080", "${1}=720:405");
                            canvaFc = Regex.Replace(canvaFc, @"(overlay(?:_cuda)?=x=0:y=)(?:620|414)", "${1}437");
                        } else {
                            canvaFc = Regex.Replace(canvaFc, @"(scale(?:_cuda)?)=720:720", "${1}=1080:608");
                            canvaFc = Regex.Replace(canvaFc, @"(scale(?:_cuda)?)=1080:1080", "${1}=1080:608");
                            canvaFc = Regex.Replace(canvaFc, @"(overlay(?:_cuda)?=x=0:y=)(?:620|414)", "${1}656");
                        }
                        if (canvaFc != fc) {
                            Log("[CanvaHook] Transformed filter_complex to 16:9 widescreen layout (overlay Y=656/437)");
                            modifiedArgs[i + 1] = canvaFc;
                        }
                    }
                }
            }

            // 4b. Auto-split duration adjustments for final renders
            if (!isChunkOrTemp && autoSplitEnabled && partNum > 0 && targetT > 0) {
                bool isTrim = false;
                bool isRender = false;

                for (int i = 0; i < modifiedArgs.Length; i++) {
                    if (modifiedArgs[i] == "-filter_complex") isRender = true;
                    if (modifiedArgs[i] == "-c" && i + 1 < modifiedArgs.Length && modifiedArgs[i + 1] == "copy") isTrim = true;
                }

                if (isTrim && (outputPath == null || !outputPath.EndsWith(".trim.tmp", StringComparison.OrdinalIgnoreCase))) {
                    for (int i = 0; i < modifiedArgs.Length; i++) {
                        if (modifiedArgs[i] == "-t" && i + 1 < modifiedArgs.Length) {
                            Log(string.Format("Adjusting maybe_trim_file for Part {0}: -t {1} -> -t {2}", partNum, modifiedArgs[i + 1], targetT));
                            modifiedArgs[i + 1] = targetT.ToString();
                            break;
                        }
                    }
                } else if (isRender) {
                    for (int i = 0; i < modifiedArgs.Length; i++) {
                        if (modifiedArgs[i] == "-filter_complex" && i + 1 < modifiedArgs.Length) {
                            string fc = modifiedArgs[i + 1];
                            string newFc = Regex.Replace(fc, @"trim=(?:start=[0-9\.]+:)?duration=([0-9\.]+)", "trim=start=0:duration=" + targetT);
                            newFc = Regex.Replace(newFc, @"atrim=(?:start=[0-9\.]+:)?duration=([0-9\.]+)", "atrim=start=0:duration=" + targetT);
                            if (newFc != fc) {
                                Log(string.Format("Adjusting filter_complex for Part {0}: duration -> {1}", partNum, targetT));
                                modifiedArgs[i + 1] = newFc;
                            }
                        } else if (modifiedArgs[i] == "-t" && i + 1 < modifiedArgs.Length) {
                            Log(string.Format("Adjusting render -t for Part {0}: {1} -> {2}.00", partNum, modifiedArgs[i + 1], targetT));
                            modifiedArgs[i + 1] = targetT.ToString() + ".00";
                        }
                    }
                }
            }

            // 4c. Bitrate & codec optimization
            for (int m = 0; m < modifiedArgs.Length; m++) {
                if (modifiedArgs[m] == "-b:a" && m + 1 < modifiedArgs.Length) {
                    modifiedArgs[m + 1] = "48k";
                }
                if (modifiedArgs[m] == "-maxrate" && m + 1 < modifiedArgs.Length) {
                    modifiedArgs[m + 1] = (renderRes == "1080p") ? "1.5M" : "600k";
                }
                if (modifiedArgs[m] == "-bufsize" && m + 1 < modifiedArgs.Length) {
                    modifiedArgs[m + 1] = (renderRes == "1080p") ? "3M" : "1200k";
                }
                if (modifiedArgs[m] == "-cq" && m + 1 < modifiedArgs.Length) {
                    modifiedArgs[m + 1] = (renderRes == "1080p") ? "23" : "25";
                }
                if (modifiedArgs[m] == "-c:v" && m + 1 < modifiedArgs.Length && modifiedArgs[m + 1] == "hevc_nvenc") {
                    modifiedArgs[m + 1] = "h264_nvenc";
                }
            }

            // 4d. Pure-GPU scale_cuda upgrade (>2x faster on 1080p NVDEC -> NVENC, skips zero-copy CPU download/upload).
            // Guarded with automatic fallback to preGpuArgs on any decoder edge-case.
            string[] preGpuArgs = (string[])modifiedArgs.Clone();
            bool usedPureGpuUpgrade = false;
            try {
                bool hasHwCuda = false;
                bool hasHwOutFmt = false;
                bool hasOutputT = false;
                int fcIdx = -1;
                for (int i = 0; i < modifiedArgs.Length; i++) {
                    if (modifiedArgs[i] == "-hwaccel" && i + 1 < modifiedArgs.Length && modifiedArgs[i + 1] == "cuda") hasHwCuda = true;
                    if (modifiedArgs[i] == "-hwaccel_output_format") hasHwOutFmt = true;
                    if (modifiedArgs[i] == "-t") hasOutputT = true;
                    if (modifiedArgs[i] == "-filter_complex" && i + 1 < modifiedArgs.Length) fcIdx = i + 1;
                }
                if (hasHwCuda && !hasHwOutFmt && hasOutputT && fcIdx != -1) {
                    string fc = modifiedArgs[fcIdx];
                    Match mChain = Regex.Match(fc, @"\[0:v\]([^\[]*?scale=(\d+):(\d+)[^\[]*?,hwupload_cuda)\[vid\]");
                    if (mChain.Success && fc.Contains("overlay_cuda")) {
                        string vChain = mChain.Groups[1].Value;
                        string tw = mChain.Groups[2].Value;
                        string th = mChain.Groups[3].Value;
                        bool hasSpeedSetpts = Regex.IsMatch(vChain, @"setpts=[^,;]*\*PTS", RegexOptions.IgnoreCase);
                        bool hasUnsafeFilter = Regex.IsMatch(vChain, @"\b(?:crop|transpose|hflip|vflip|eq|gblur|boxblur|unsharp|delogo|drawbox|drawtext|yadif|bwdif|lut|tmix|minterpolate)=", RegexOptions.IgnoreCase);
                        Match mNonZeroTrim = Regex.Match(vChain, @"\btrim=(?:start=)?([0-9\.]+)");
                        double trimStartVal = 0;
                        bool hasNonZeroTrim = mNonZeroTrim.Success && double.TryParse(mNonZeroTrim.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out trimStartVal) && trimStartVal > 0.05;
                        if (!hasSpeedSetpts && !hasUnsafeFilter && !hasNonZeroTrim) {
                            string gpuFc = fc.Replace(mChain.Value, string.Format("[0:v]scale_cuda={0}:{1}:interp_algo=bilinear:format=nv12[vid]", tw, th));
                            gpuFc = Regex.Replace(gpuFc, @"hwupload_cuda,(loop=loop=-1:size=1:start=0)", "${1},hwupload_cuda");
                            System.Collections.Generic.List<string> gpuList = new System.Collections.Generic.List<string>();
                            for (int i = 0; i < modifiedArgs.Length; i++) {
                                if (i == fcIdx) {
                                    gpuList.Add(gpuFc);
                                } else if (modifiedArgs[i] == "-hwaccel" && i + 1 < modifiedArgs.Length && modifiedArgs[i + 1] == "cuda") {
                                    gpuList.Add("-hwaccel");
                                    gpuList.Add("cuda");
                                    gpuList.Add("-hwaccel_output_format");
                                    gpuList.Add("cuda");
                                    i++;
                                } else {
                                    gpuList.Add(modifiedArgs[i]);
                                }
                            }
                            modifiedArgs = gpuList.ToArray();
                            usedPureGpuUpgrade = true;
                            Log(string.Format("[PerfGPU] Upgraded [0:v] pipeline to pure GPU scale_cuda={0}:{1}", tw, th));
                        }
                    }
                }
            } catch {}

            // 5. Run real FFmpeg (with automatic fallback to preGpuArgs if scale_cuda hits decoder incompatibility)
            if (!File.Exists(realFfmpeg)) {
                Console.Error.WriteLine("[ffmpeg_wrapper] ffmpeg_real.exe not found: " + realFfmpeg);
                return 1;
            }

            int exitCode = RunProcess(realFfmpeg, modifiedArgs);
            if (exitCode != 0 && usedPureGpuUpgrade) {
                Log(string.Format("[PerfGPU] Pure GPU scale_cuda exited with {0}; retrying with CPU scale + hwupload_cuda fallback", exitCode));
                try { if (!string.IsNullOrEmpty(outputPath) && File.Exists(outputPath)) File.Delete(outputPath); } catch {}
                exitCode = RunProcess(realFfmpeg, preGpuArgs);
            }
            return exitCode;
        }
    }
}
