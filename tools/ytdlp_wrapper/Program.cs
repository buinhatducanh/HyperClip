using System;
using System.IO;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace YtDlpWrapper {
    class Program {
        static void Log(string msg) {
            try {
                string dataDir = Environment.GetEnvironmentVariable("HYPERCLIP_DATA_DIR");
                if (string.IsNullOrEmpty(dataDir)) {
                    dataDir = @"D:\HyperClip\HyperClip-TestCustomer-20260616-224538\HyperClip-Data";
                }
                string logFile = Path.Combine(dataDir, @"logs\wrapper.log");
                File.AppendAllText(logFile, string.Format("[{0:yyyy-MM-dd HH:mm:ss}] [ytdlp_wrapper] {1}\r\n", DateTime.Now, msg));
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

        static string FindNodeRuntime(string exeDir) {
            string rel = Path.GetFullPath(Path.Combine(exeDir, @"..\node\node.exe"));
            if (File.Exists(rel)) return rel;
            string fallback = @"D:\HyperClip\HyperClip-TestCustomer-20260616-224538\app\_internal\resources\node\node.exe";
            return File.Exists(fallback) ? fallback : null;
        }

        static string[] WithNodeRuntime(string[] args, string exeDir) {
            foreach (string a in args) {
                if (a == "--js-runtimes" || a.StartsWith("--js-runtimes=")) return args;
            }
            string nodeExe = FindNodeRuntime(exeDir);
            if (string.IsNullOrEmpty(nodeExe)) return args;
            string[] next = new string[args.Length + 2];
            Array.Copy(args, next, args.Length);
            next[args.Length] = "--js-runtimes";
            next[args.Length + 1] = "node:" + nodeExe;
            return next;
        }

        static bool HasFlag(string[] args, params string[] flags) {
            foreach (string a in args) {
                foreach (string f in flags) {
                    if (string.Equals(a, f, StringComparison.Ordinal)) return true;
                }
            }
            return false;
        }

        static int RunPassthrough(string exe, string[] args) {
            if (!HasFlag(args, "--version", "-h", "--help", "-U", "--update")) {
                args = WithNodeRuntime(args, AppDomain.CurrentDomain.BaseDirectory);
            }
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = exe;
            string fullArgs = "";
            foreach (string a in args) {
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

        static int Main(string[] args) {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string realYtDlp = Path.Combine(exeDir, "yt-dlp_real.exe");

            // Fast passthrough for version/update/metadata-only queries (avoid AgeGate/settings overhead)
            if (HasFlag(args, "--version", "-U", "--update", "-F", "--list-formats", "-g", "--get-url", "-J", "--dump-json", "--skip-download", "-h", "--help")) {
                if (!File.Exists(realYtDlp)) {
                    Console.Error.WriteLine("[wrapper] yt-dlp_real.exe not found: " + realYtDlp);
                    return 1;
                }
                return RunPassthrough(realYtDlp, args);
            }

            // 1. Locate ffmpeg.exe (or ffmpeg_real.exe)
            string ffmpegPath = Path.GetFullPath(Path.Combine(exeDir, @"..\ffmpeg\bin\ffmpeg.exe"));
            if (!File.Exists(ffmpegPath)) {
                ffmpegPath = @"D:\HyperClip\HyperClip-TestCustomer-20260616-224538\app\_internal\resources\ffmpeg\bin\ffmpeg.exe";
            }
            string ffmpegReal = Path.Combine(Path.GetDirectoryName(ffmpegPath), "ffmpeg_real.exe");
            if (File.Exists(ffmpegReal)) ffmpegPath = ffmpegReal;

            // 2. Parse -o output argument
            string outputPath = null;
            for (int i = 0; i < args.Length; i++) {
                if (args[i] == "-o" && i + 1 < args.Length) {
                    outputPath = args[i + 1];
                    break;
                } else if (args[i].StartsWith("-o=")) {
                    outputPath = args[i].Substring(3).Trim('"');
                    break;
                }
            }

            // 2b. Extract target video ID and AgeGate check
            string targetVideoId = null;
            foreach (string arg in args) {
                if (arg.StartsWith("-")) continue;
                Match mV = Regex.Match(arg, @"(?:v=|youtu\.be/|/shorts/|^)([a-zA-Z0-9_-]{11})");
                if (mV.Success) {
                    targetVideoId = mV.Groups[1].Value;
                    break;
                }
            }
            if (string.IsNullOrEmpty(targetVideoId) && !string.IsNullOrEmpty(outputPath)) {
                Match mV = Regex.Match(outputPath, @"([a-zA-Z0-9_-]{11})");
                if (mV.Success) targetVideoId = mV.Groups[1].Value;
            }

            double knownSourceDurSec = 0;
            if (!string.IsNullOrEmpty(targetVideoId)) {
                bool isTooOld = false;
                string dDir = Environment.GetEnvironmentVariable("HYPERCLIP_DATA_DIR");
                if (string.IsNullOrEmpty(dDir)) dDir = @"D:\HyperClip\HyperClip-TestCustomer-20260616-224538\HyperClip-Data";
                string dotHyper = Path.Combine(dDir, ".hyperclip");

                // 1. ALWAYS check cached skipped_too_old.json FIRST! Quarantined videos must NEVER be downloaded by any path!
                string qFile = Path.Combine(dotHyper, "skipped_too_old.json");
                try {
                    if (File.Exists(qFile)) {
                        string qJson = File.ReadAllText(qFile);
                        if (qJson.Contains("\"" + targetVideoId + "\"")) {
                            isTooOld = true;
                        }
                    }
                } catch {}

                // 2. Check workspaces.json for existing skip OR already-verified fresh timestamp
                bool hasVerifiedFreshTs = false;
                try {
                    string wsFile = Path.Combine(dotHyper, "workspaces.json");
                    if (File.Exists(wsFile)) {
                        string wsJson = File.ReadAllText(wsFile);
                        if (wsJson.Contains("\"" + targetVideoId + "\"")) {
                            MatchCollection blocks = Regex.Matches(wsJson, @"\{[^{}]*""" + Regex.Escape(targetVideoId) + @"""[^{}]*\}");
                            foreach (Match blk in blocks) {
                                string b = blk.Value;
                                if (b.Contains("\"skipped\"") && b.Contains("quá")) {
                                    isTooOld = true;
                                }
                                Match mOrig = Regex.Match(b, @"""originalDurationSec""\s*:\s*([0-9\.]+)");
                                if (mOrig.Success) {
                                    double od = 0;
                                    if (double.TryParse(mOrig.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out od) && od > knownSourceDurSec) {
                                        knownSourceDurSec = od;
                                    }
                                }
                                Match mPub = Regex.Match(b, @"""(?:publicAtMs|publishedAt)""\s*:\s*(\d{12,15})");
                                if (mPub.Success) {
                                    long pubMs;
                                    if (long.TryParse(mPub.Groups[1].Value, out pubMs) && pubMs > 1000000000000L) {
                                        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                                        double ageMin = (nowMs - pubMs) / 60000.0;
                                        int cfgMaxAge = 500;
                                        try {
                                            string sFile0 = Path.Combine(dotHyper, "settings.json");
                                            if (File.Exists(sFile0)) {
                                                Match mAge0 = Regex.Match(File.ReadAllText(sFile0), @"""autoDownloadMaxAgeMinutes""\s*:\s*(\d+)");
                                                if (mAge0.Success) int.TryParse(mAge0.Groups[1].Value, out cfgMaxAge);
                                            }
                                        } catch {}
                                        if (ageMin > cfgMaxAge) {
                                            isTooOld = true;
                                            Log(string.Format("[AgeGate] Video {0} cached age {1:F1}m > {2}m in workspaces.json -> Aborting without live probe!", targetVideoId, ageMin, cfgMaxAge));
                                        } else {
                                            hasVerifiedFreshTs = true;
                                        }
                                    }
                                }
                            }
                        }
                    }
                } catch {}

                // SplitChain later parts (Part 2, Part 3, etc.) only skip live network age probing IF not already quarantined
                bool isSplitChainLaterPart = false;
                if (!string.IsNullOrEmpty(outputPath) && Regex.IsMatch(outputPath, @"_part[2-9]\d*\.mp4", RegexOptions.IgnoreCase)) {
                    isSplitChainLaterPart = true;
                }
                foreach (string arg in args) {
                    if (arg.Contains("--download-sections") && !arg.Contains("*00:00:00")) {
                        isSplitChainLaterPart = true;
                        break;
                    }
                }

                int maxAgeMin = 500;
                try {
                    string sFile = Path.Combine(dotHyper, "settings.json");
                    if (File.Exists(sFile)) {
                        string sJson = File.ReadAllText(sFile);
                        Match mAge = Regex.Match(sJson, @"""autoDownloadMaxAgeMinutes""\s*:\s*(\d+)");
                        if (mAge.Success) int.TryParse(mAge.Groups[1].Value, out maxAgeMin);
                    }
                } catch {}

                // 3. Live check actual YouTube upload_date and timestamp ONLY if not already known/verified and not a later part
                if (!isTooOld && !hasVerifiedFreshTs && !isSplitChainLaterPart && File.Exists(realYtDlp)) {
                    try {
                        ProcessStartInfo psiAge = new ProcessStartInfo {
                            FileName = realYtDlp,
                            Arguments = string.Format("--skip-download --print \"%(upload_date)s|%(timestamp)s\" \"https://www.youtube.com/watch?v={0}\"", targetVideoId),
                            UseShellExecute = false,
                            RedirectStandardOutput = true,
                            CreateNoWindow = true
                        };
                        using (Process pAge = Process.Start(psiAge)) {
                            string outAge = pAge.StandardOutput.ReadToEnd();
                            pAge.WaitForExit(4000);
                            Match mTs = Regex.Match(outAge, @"(\d{8})\|(\d+)");
                            if (mTs.Success) {
                                string dateStr = mTs.Groups[1].Value;
                                long ts = long.Parse(mTs.Groups[2].Value);
                                long nowSec = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                                double ageMinutes = (nowSec - ts) / 60.0;
                                if (ageMinutes > maxAgeMin) {
                                    isTooOld = true;
                                    Log(string.Format("[AgeGate] Video {0} was uploaded on {1} (age {2:F1} mins > max {3} mins) -> Flagged as too old!", targetVideoId, dateStr, ageMinutes, maxAgeMin));
                                }
                            } else {
                                Match mDateOnly = Regex.Match(outAge, @"(\d{8})");
                                if (mDateOnly.Success) {
                                    string dateStr = mDateOnly.Groups[1].Value;
                                    DateTime pubDate;
                                    if (DateTime.TryParseExact(dateStr, "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out pubDate)) {
                                        if (pubDate.Date < DateTime.UtcNow.Date.AddDays(-1)) {
                                            isTooOld = true;
                                            Log(string.Format("[AgeGate] Video {0} uploaded on {1} is before yesterday -> Flagged as too old!", targetVideoId, dateStr));
                                        }
                                    }
                                }
                            }
                        }
                    } catch (Exception exAge) {
                        Log(string.Format("[AgeGate] Check age exception for {0}: {1}", targetVideoId, exAge.Message));
                    }
                }

                if (isTooOld) {
                    Log(string.Format("[AgeGate] Intercepted yt-dlp download for quarantined video {0} -> Aborting download!", targetVideoId));
                    Console.Error.WriteLine(string.Format("[AgeGate] Video {0} is quarantined (exceeds autoDownloadMaxAgeMinutes). Skipping download.", targetVideoId));

                    // Auto quarantine and clean workspace
                    try {
                        if (File.Exists(qFile)) {
                            string qJson = File.ReadAllText(qFile);
                            if (!qJson.Contains("\"" + targetVideoId + "\"")) {
                                qJson = qJson.TrimEnd(']', '\r', '\n', ' ') + ",\r\n  \"" + targetVideoId + "\"\r\n]";
                                File.WriteAllText(qFile, qJson);
                            }
                        }
                    } catch {}

                    try {
                        string wsFile = Path.Combine(dotHyper, "workspaces.json");
                        if (File.Exists(wsFile)) {
                            string wsJson = File.ReadAllText(wsFile);
                            if (wsJson.Contains("\"" + targetVideoId + "\"")) {
                                string pattern = @"\{[^{}]*\}";
                                string updated = Regex.Replace(wsJson, pattern, m => {
                                    string b = m.Value;
                                    if (b.Contains("\"" + targetVideoId + "\"") && !b.Contains("\"status\": \"done\"") && !b.Contains("\"status\": \"rendered\"")) {
                                        b = Regex.Replace(b, @"""status""\s*:\s*""[^""]+""", @"""status"": ""skipped""");
                                        b = Regex.Replace(b, @"""error""\s*:\s*[^,\r\n]+", @"""error"": ""Bỏ qua video cũ theo setting age ([AgeGate] Quarantined)""");
                                    }
                                    return b;
                                }, RegexOptions.Singleline);
                                if (updated != wsJson) File.WriteAllText(wsFile, updated);
                            }
                        }
                    } catch {}

                    return 1;
                }
            }

            // 3. Read settings
            double trimLimit = 10.0;
            double p1 = 3.0;
            double p2 = 3.5;
            double p3 = 3.5;
            int parts = 3;
            bool autoSplitEnabled = true;
            int p1Sec = 180;
            int p2Sec = 210;
            int p3Sec = 210;
            string splitMode = "parts";
            string subMode = "";
            string autoRenderResolution = "1080p";
            string autoDownloadQuality = "1080";
            string dataDir = Environment.GetEnvironmentVariable("HYPERCLIP_DATA_DIR");
            if (string.IsNullOrEmpty(dataDir)) {
                dataDir = @"D:\HyperClip\HyperClip-TestCustomer-20260616-224538\HyperClip-Data";
            }

            try {
                string setPath = Path.Combine(dataDir, @".hyperclip\settings.json");
                if (File.Exists(setPath)) {
                    string json = File.ReadAllText(setPath);
                    if (json.Contains("\"autoSplitEnabled\": false") || json.Contains("\"autoSplitEnabled\":false")) {
                        autoSplitEnabled = false;
                    }

                    Match mRes = Regex.Match(json, @"""autoRenderResolution""\s*:\s*""([^""]+)""");
                    if (mRes.Success) autoRenderResolution = mRes.Groups[1].Value.ToLowerInvariant();

                    Match mDl = Regex.Match(json, @"""autoDownloadQuality""\s*:\s*""([^""]+)""");
                    if (mDl.Success) autoDownloadQuality = mDl.Groups[1].Value;

                    Match mTrim = Regex.Match(json, @"""defaultTrimLimit""\s*:\s*([0-9\.]+)");
                    if (mTrim.Success) {
                        double.TryParse(mTrim.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out trimLimit);
                    }

                    Match mMode = Regex.Match(json, @"""autoSplitMode""\s*:\s*""([^""]+)""");
                    splitMode = mMode.Success ? mMode.Groups[1].Value : "parts";
                    if (splitMode == "none") autoSplitEnabled = false;

                    Match mParts = Regex.Match(json, @"""autoSplitParts""\s*:\s*([0-9]+)");
                    if (mParts.Success) {
                        int.TryParse(mParts.Groups[1].Value, out parts);
                    }

                    Match mSub = Regex.Match(json, @"""autoSplitSubMode""\s*:\s*""([^""]+)""");
                    subMode = mSub.Success ? mSub.Groups[1].Value : "";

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
            } catch {}

            // 4. Intercept slicing from master video ONLY for explicit part files (_part2, _part3, etc.)
            bool isPartDownload = false;
            double knownTotalDur = 0;
            if (!string.IsNullOrEmpty(outputPath)) {
                string fileName = Path.GetFileName(outputPath);
                string dir = Path.GetDirectoryName(outputPath);
                if (string.IsNullOrEmpty(dir)) dir = ".";

                Match mPart = Regex.Match(fileName, @"^(.*)_part(\d+)\.mp4$", RegexOptions.IgnoreCase);
                if (mPart.Success) {
                    isPartDownload = true;
                    string baseName = mPart.Groups[1].Value;
                    int partNum = int.Parse(mPart.Groups[2].Value);

                    string cleanBase = Regex.Replace(baseName, @"(?:_h|\.hedge)$", "", RegexOptions.IgnoreCase);
                    string[] candFiles = new string[] {
                        Path.Combine(dir, baseName + "_master.mp4"),
                        Path.Combine(dir, cleanBase + "_master.mp4"),
                        Path.Combine(dir, cleanBase + "_h_master.mp4"),
                        Path.Combine(dir, cleanBase + ".mp4.hedge_master.mp4"),
                        Path.Combine(dir, cleanBase + ".hedge_master.mp4"),
                        Path.Combine(dir, cleanBase + ".mp4.hedge.mp4")
                    };

                    string masterPath = null;
                    double bestDur = 0;
                    foreach (string cand in candFiles) {
                        if (File.Exists(cand)) {
                            long fLen = 0;
                            try { fLen = new FileInfo(cand).Length; } catch {}
                            if (fLen < 65536) continue;
                            double d = GetMediaDuration(cand, ffmpegPath);
                            if (d <= 0.5 && cand.EndsWith("_master.mp4", StringComparison.OrdinalIgnoreCase)) {
                                // Purge corrupt/truncated master file left by failed download
                                try { File.Delete(cand); Log("Deleted corrupt master file: " + cand); } catch {}
                                continue;
                            }
                            if (d > bestDur) {
                                bestDur = d;
                                masterPath = cand;
                            }
                        }
                    }

                    Match mVid = Regex.Match(baseName, @"([a-zA-Z0-9_-]{11})");
                    if (mVid.Success) {
                        string vid = mVid.Groups[1].Value;
                        if (bestDur < 180.0) {
                            try {
                                foreach (string f in Directory.GetFiles(dir, "*" + vid + "*_master*.mp4")) {
                                    string fn = Path.GetFileName(f);
                                    if (fn.Contains("_part") || fn.Contains("_chunk") || fn.Contains(".trim")) continue;
                                    long fLen = 0;
                                    try { fLen = new FileInfo(f).Length; } catch {}
                                    if (fLen < 65536) continue;
                                    double d = GetMediaDuration(f, ffmpegPath);
                                    if (d <= 0.5) {
                                        try { File.Delete(f); Log("Deleted corrupt master file: " + f); } catch {}
                                        continue;
                                    }
                                    if (d > bestDur) {
                                        bestDur = d;
                                        masterPath = f;
                                    }
                                }
                            } catch {}
                        }

                        // Resolve total video duration from history/workspaces WITHOUT overwriting masterPath's actual file duration!
                        knownTotalDur = bestDur;
                        try {
                            string histFile = Path.Combine(dataDir, "history.json");
                            if (File.Exists(histFile)) {
                                string hJson = File.ReadAllText(histFile);
                                Match mH = Regex.Match(hJson, string.Format(@"""videoId""\s*:\s*""{0}""[\s\S]*?""durationSec""\s*:\s*([0-9\.]+)", vid));
                                if (mH.Success) {
                                    double hDur = 0;
                                    if (double.TryParse(mH.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out hDur) && hDur > knownTotalDur) {
                                        knownTotalDur = hDur;
                                    }
                                }
                            }
                        } catch {}

                        try {
                            string wsFile = Path.Combine(dataDir, @".hyperclip\workspaces.json");
                            if (File.Exists(wsFile)) {
                                string wJson = File.ReadAllText(wsFile);
                                Match mW = Regex.Match(wJson, string.Format(@"""video_id""\s*:\s*""{0}""[\s\S]*?""(?:originalDurationSec|durationSec)""\s*:\s*([0-9\.]+)", vid));
                                if (mW.Success) {
                                    double wDur = 0;
                                    if (double.TryParse(mW.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out wDur) && wDur > knownTotalDur) {
                                        knownTotalDur = wDur;
                                    }
                                }
                            }
                        } catch {}
                    }

                    double masterDur = (knownTotalDur > bestDur) ? knownTotalDur : bestDur;
                    bool hasSavedPlan = false;
                    bool savedPlanEnabled = false;
                    int savedParts = 0;
                    int savedP1Sec = 0;
                    int savedP2Sec = 0;
                    int savedP3Sec = 0;
                    double savedTotalSec = 0;
                    string[] splitMetaCandidates = new string[] {
                        string.IsNullOrEmpty(masterPath) ? null : masterPath + ".meta.json",
                        Path.Combine(dir, cleanBase + "_master.mp4.meta.json"),
                        Path.Combine(dir, baseName + "_master.mp4.meta.json")
                    };
                    foreach (string metaPath in splitMetaCandidates) {
                        if (string.IsNullOrEmpty(metaPath) || !File.Exists(metaPath)) continue;
                        try {
                            string meta = File.ReadAllText(metaPath);
                            Match mEnabled = Regex.Match(meta, @"""enabled""\s*:\s*(true|false)", RegexOptions.IgnoreCase);
                            Match mSavedParts = Regex.Match(meta, @"""parts""\s*:\s*([0-9]+)");
                            Match mSavedP1 = Regex.Match(meta, @"""p1Sec""\s*:\s*([0-9\.]+)");
                            Match mSavedP2 = Regex.Match(meta, @"""p2Sec""\s*:\s*([0-9\.]+)");
                            Match mSavedP3 = Regex.Match(meta, @"""p3Sec""\s*:\s*([0-9\.]+)");
                            Match mSavedTotal = Regex.Match(meta, @"""totalTrimSec""\s*:\s*([0-9\.]+)");
                            Match mActualTotal = Regex.Match(meta, @"""actualDurationSec""\s*:\s*([0-9\.]+)");
                            int.TryParse(mSavedP1.Groups[1].Value, out savedP1Sec);
                            int.TryParse(mSavedP2.Groups[1].Value, out savedP2Sec);
                            int.TryParse(mSavedP3.Groups[1].Value, out savedP3Sec);
                            int.TryParse(mSavedParts.Groups[1].Value, out savedParts);
                            double.TryParse(mSavedTotal.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out savedTotalSec);
                            if (savedTotalSec <= 0) double.TryParse(mActualTotal.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out savedTotalSec);
                            savedPlanEnabled = mEnabled.Success && string.Equals(mEnabled.Groups[1].Value, "true", StringComparison.OrdinalIgnoreCase);
                            hasSavedPlan = mSavedParts.Success && mSavedP1.Success && savedP1Sec > 0 && savedTotalSec > 0;
                        } catch (Exception ex) {
                            Log("Could not read saved split plan: " + ex.Message);
                        }
                        if (hasSavedPlan) break;
                    }

                    if (!hasSavedPlan && !autoSplitEnabled) {
                        Console.Error.WriteLine("[smart-split] No saved plan for this part and automatic split is now disabled.");
                        return 1;
                    }

                    int effectiveParts = hasSavedPlan ? savedParts : parts;
                    if (hasSavedPlan && !savedPlanEnabled) {
                        Console.Error.WriteLine(string.Format("[smart-split] Part {0} is outside saved plan ({1} parts).", partNum, effectiveParts));
                        return 1;
                    }

                    // A sidecar plan is immutable for this video. Use live settings only for legacy jobs without one.
                    double trimCapSec = (trimLimit > 0 && trimLimit < 900) ? Math.Max(60.0, trimLimit * 60.0) : 0;
                    double unclippedTotal = (masterDur > 0) ? masterDur : ((trimCapSec > 0) ? trimCapSec : 660.0);
                    double effectiveTotal = hasSavedPlan
                        ? savedTotalSec
                        : ((trimCapSec > 0 && unclippedTotal > trimCapSec) ? trimCapSec : unclippedTotal);
                    int effectiveP1 = hasSavedPlan ? savedP1Sec : p1Sec;
                    double remainSec = Math.Max(0, effectiveTotal - effectiveP1);
                    int effectiveP2 = 0;
                    int effectiveP3 = 0;
                    if (hasSavedPlan) {
                        effectiveP2 = savedP2Sec;
                        effectiveP3 = savedP3Sec;
                    } else if (splitMode == "minutes" || subMode == "custom_p1" || (p1Sec > 0 && splitMode != "parts")) {
                        effectiveP1 = (int)Math.Min(effectiveTotal, Math.Max(1, p1Sec));
                        remainSec = Math.Max(0, effectiveTotal - effectiveP1);
                        if (remainSec < 30) {
                            effectiveP1 = (int)effectiveTotal;
                            effectiveParts = 1;
                        } else if (remainSec < 60 || effectiveParts == 2) {
                            effectiveP2 = (int)remainSec;
                            effectiveParts = 2;
                        } else {
                            effectiveP2 = (int)Math.Ceiling(remainSec / 2.0);
                            effectiveP3 = (int)(remainSec - effectiveP2);
                            effectiveParts = 3;
                        }
                    } else if (effectiveParts == 2) {
                        effectiveP1 = (int)Math.Ceiling(effectiveTotal / 2.0);
                        effectiveP2 = (int)(effectiveTotal - effectiveP1);
                    } else {
                        effectiveP1 = (int)Math.Ceiling(effectiveTotal / 3.0);
                        remainSec = Math.Max(0, effectiveTotal - effectiveP1);
                        effectiveP2 = (int)Math.Ceiling(remainSec / 2.0);
                        effectiveP3 = (int)(remainSec - effectiveP2);
                    }
                    if (partNum > effectiveParts || effectiveP1 <= 0 || (partNum == 2 && effectiveP2 <= 0) || (partNum >= 3 && effectiveP3 <= 0)) {
                        Console.Error.WriteLine(string.Format("[smart-split] Part {0} has no segment in the {1}-part plan.", partNum, effectiveParts));
                        return 1;
                    }

                    int startSec = 0;
                    int durSec = effectiveP1;

                    if (partNum == 1) {
                        startSec = 0;
                        durSec = effectiveP1;
                    } else if (partNum == 2) {
                        startSec = effectiveP1;
                        durSec = effectiveP2;
                    } else if (partNum == 3) {
                        startSec = effectiveP1 + effectiveP2;
                        durSec = effectiveP3;
                    } else {
                        startSec = effectiveP1 + effectiveP2 + (partNum - 3) * effectiveP3;
                        durSec = effectiveP3;
                    }

                    // A) If master video on disk actually covers this part's timeline, SLICE LOCALLY (50ms, zero network)
                    bool masterCoversPart = !string.IsNullOrEmpty(masterPath) && File.Exists(masterPath) && bestDur >= (startSec + Math.Min(durSec, 15.0));
                    if (!masterCoversPart && !string.IsNullOrEmpty(masterPath)) {
                        Log(string.Format("Master candidate '{0}' duration {1:F1}s does not cover part {2} [{3}s..{4}s] -> using network download-sections fallback", masterPath, bestDur, partNum, startSec, startSec + durSec));
                    }
                    if (masterCoversPart && File.Exists(ffmpegPath)) {
                        try { if (File.Exists(outputPath)) File.Delete(outputPath); } catch {}
                        ProcessStartInfo psiFmt = new ProcessStartInfo();
                        psiFmt.FileName = ffmpegPath;
                        psiFmt.Arguments = string.Format("-y -ss {0} -i \"{1}\" -t {2} -c copy \"{3}\"", startSec, masterPath, durSec, outputPath);
                        psiFmt.UseShellExecute = false;
                        psiFmt.CreateNoWindow = true;
                        Process pFmt = Process.Start(psiFmt);
                        pFmt.WaitForExit();

                        if (pFmt.ExitCode == 0 && File.Exists(outputPath) && new FileInfo(outputPath).Length > 1000) {
                            Log(string.Format("Local slice successful for part {0} [{1}s..{2}s] ({3}s) -> {4}", partNum, startSec, startSec + durSec, durSec, outputPath));
                            Console.WriteLine("[smart-split] Local slice successful for part " + partNum + " [" + startSec + "s.." + (startSec + durSec) + "s] (" + durSec + "s)");
                            Console.WriteLine("[download] Destination: " + outputPath);
                            Console.WriteLine(string.Format("[download] 100% of {0:F2}MiB in 00:00:00 at 100.00MiB/s", new FileInfo(outputPath).Length / (1024.0 * 1024.0)));
                            Console.WriteLine("[download] 100%");
                            return 0;
                        }
                    }

                    // B) Fallback: Master not on disk yet, rewrite --download-sections for the exact part timeline
                    TimeSpan tsStart = TimeSpan.FromSeconds(startSec);
                    TimeSpan tsEnd = TimeSpan.FromSeconds(startSec + durSec);
                    string targetSection = string.Format("*{0:D2}:{1:D2}:{2:D2}-{3:D2}:{4:D2}:{5:D2}",
                        (int)tsStart.TotalHours, tsStart.Minutes, tsStart.Seconds,
                        (int)tsEnd.TotalHours, tsEnd.Minutes, tsEnd.Seconds);

                    bool sectionReplaced = false;
                    for (int i = 0; i < args.Length; i++) {
                        if (args[i] == "--download-sections" && i + 1 < args.Length) {
                            Log(string.Format("Rewriting download section for part {0} from '{1}' to '{2}'", partNum, args[i + 1], targetSection));
                            args[i + 1] = targetSection;
                            sectionReplaced = true;
                            break;
                        }
                    }

                    if (!sectionReplaced) {
                        Log(string.Format("Injecting download section for part {0}: '{1}'", partNum, targetSection));
                        string[] newArgs = new string[args.Length + 2];
                        Array.Copy(args, newArgs, args.Length);
                        newArgs[args.Length] = "--download-sections";
                        newArgs[args.Length + 1] = targetSection;
                        args = newArgs;
                    }
                }
            }

            // 4b. Determine download quality first so master vs fast-P1 routing can choose the optimal path
            string targetQ = "720";
            if (autoDownloadQuality == "360") {
                targetQ = "360";
            } else if (autoRenderResolution.Contains("720") || autoDownloadQuality == "720") {
                targetQ = "720";
            } else if (autoRenderResolution.Contains("1080") || autoDownloadQuality == "1080") {
                targetQ = "1080";
            }

            // 4c. Master/single video download routing:
            // When aria2c.exe is present and video size is reasonable (<=30m at 360p or <=15m at 720p/1080p),
            // strip --download-sections so yt-dlp invokes 16-connection aria2c (~50 MB/s), saves _master.mp4,
            // trims Part 1 locally (~50ms), and lets Part 2+ slice locally (~50ms) with zero re-download!
            string ariaExe = Path.Combine(exeDir, "aria2c.exe");
            bool hasAria2 = File.Exists(ariaExe);
            bool downloadedP1Only = false;
            if (!isPartDownload) {
                int totalTrimSecCfg = (trimLimit >= 900 || trimLimit <= 0) ? 0 : (int)Math.Max(60, Math.Round(trimLimit * 60.0));
                bool wantPart1Split = autoSplitEnabled && p1Sec > 0 && (totalTrimSecCfg <= 0 || p1Sec < totalTrimSecCfg);
                bool useAria2Master = hasAria2 && (
                    (targetQ == "360" && (knownSourceDurSec <= 0 || knownSourceDurSec <= 1800)) ||
                    (knownSourceDurSec > 0 && knownSourceDurSec <= 900)
                );

                if (useAria2Master) {
                    System.Collections.Generic.List<string> cleanArgs = new System.Collections.Generic.List<string>();
                    bool hasDownloader = false;
                    bool hasDownloaderArgs = false;
                    bool hasForceIpv4 = false;
                    for (int i = 0; i < args.Length; i++) {
                        if (args[i] == "--download-sections" && i + 1 < args.Length) {
                            Log(string.Format("Aria2c 16-thread master mode: stripping section constraint '{0}' (dur={1:F0}s, q={2})", args[i + 1], knownSourceDurSec, targetQ));
                            i++;
                            continue;
                        }
                        if (args[i] == "--downloader" || args[i].StartsWith("--downloader=")) hasDownloader = true;
                        if (args[i] == "--downloader-args" || args[i].StartsWith("--downloader-args=")) hasDownloaderArgs = true;
                        if (args[i] == "--force-ipv4" || args[i] == "-4") hasForceIpv4 = true;
                        cleanArgs.Add(args[i]);
                    }
                    if (!hasDownloader) {
                        cleanArgs.Add("--downloader");
                        cleanArgs.Add("aria2c");
                        cleanArgs.Add("--downloader");
                        cleanArgs.Add("dash,m3u8:native");
                    }
                    if (!hasDownloaderArgs) {
                        cleanArgs.Add("--downloader-args");
                        cleanArgs.Add("aria2c:-x 16 -s 16 -k 1M");
                    }
                    if (!hasForceIpv4) {
                        cleanArgs.Add("--force-ipv4");
                    }
                    args = cleanArgs.ToArray();
                    downloadedP1Only = false;
                } else if (wantPart1Split) {
                    TimeSpan tsP1 = TimeSpan.FromSeconds(p1Sec);
                    string p1Section = string.Format("*00:00:00-{0:D2}:{1:D2}:{2:D2}",
                        (int)tsP1.TotalHours, tsP1.Minutes, tsP1.Seconds);

                    bool sectionReplaced = false;
                    for (int i = 0; i < args.Length; i++) {
                        if (args[i] == "--download-sections" && i + 1 < args.Length) {
                            Log(string.Format("Fast-E2E Part 1: rewriting download section from '{0}' to '{1}'", args[i + 1], p1Section));
                            args[i + 1] = p1Section;
                            sectionReplaced = true;
                            break;
                        }
                    }
                    if (!sectionReplaced) {
                        Log(string.Format("Fast-E2E Part 1: injecting download section '{0}'", p1Section));
                        string[] newArgs = new string[args.Length + 2];
                        Array.Copy(args, newArgs, args.Length);
                        newArgs[args.Length] = "--download-sections";
                        newArgs[args.Length + 1] = p1Section;
                        args = newArgs;
                    }
                    downloadedP1Only = true;
                } else if (trimLimit >= 900 || trimLimit <= 0) {
                    // Full video download: remove --download-sections so yt-dlp gets 100% of the video
                    System.Collections.Generic.List<string> cleanArgs = new System.Collections.Generic.List<string>();
                    for (int i = 0; i < args.Length; i++) {
                        if (args[i] == "--download-sections" && i + 1 < args.Length) {
                            Log(string.Format("Full video mode: stripping section constraint '{0}'", args[i + 1]));
                            i++;
                            continue;
                        }
                        cleanArgs.Add(args[i]);
                    }
                    args = cleanArgs.ToArray();
                } else {
                    TimeSpan tsLimit = TimeSpan.FromMinutes(trimLimit);
                    string masterSection = string.Format("*00:00:00-{0:D2}:{1:D2}:{2:D2}",
                        (int)tsLimit.TotalHours, tsLimit.Minutes, tsLimit.Seconds);

                    bool sectionReplaced = false;
                    for (int i = 0; i < args.Length; i++) {
                        if (args[i] == "--download-sections" && i + 1 < args.Length) {
                            Log(string.Format("Rewriting master download section from '{0}' to full limit '{1}'", args[i + 1], masterSection));
                            args[i + 1] = masterSection;
                            sectionReplaced = true;
                            break;
                        }
                    }
                    if (!sectionReplaced) {
                        Log(string.Format("Injecting master download section: '{0}'", masterSection));
                        string[] newArgs = new string[args.Length + 2];
                        Array.Copy(args, newArgs, args.Length);
                        newArgs[args.Length] = "--download-sections";
                        newArgs[args.Length + 1] = masterSection;
                        args = newArgs;
                    }
                }
            }

            // 4d. Strip broken extractor-args that trigger YouTube SABR experiment blocking 1080p formats
            System.Collections.Generic.List<string> cleanArgsList = new System.Collections.Generic.List<string>();
            for (int i = 0; i < args.Length; i++) {
                if (args[i] == "--extractor-args" && i + 1 < args.Length && args[i + 1].Contains("player_client=")) {
                    Log("Stripping broken extractor-args to prevent SABR 360p fallback: " + args[i + 1]);
                    i++; // skip flag and value
                    continue;
                }
                cleanArgsList.Add(args[i]);
            }
            args = cleanArgsList.ToArray();

            // 4e. Format string enforcement (NEVER allow /worst, and use fast progressive 18 for 360p)
            for (int i = 0; i < args.Length; i++) {
                if (args[i] == "-f" && i + 1 < args.Length) {
                    if (targetQ == "360") {
                        args[i + 1] = "18/best[height<=?360]/bestvideo[height<=?360]+bestaudio/worst";
                        Log("Enforced 360p format string (AdsPow Speed Flow - Fast 18): " + args[i + 1]);
                    } else if (targetQ == "720") {
                        args[i + 1] = "bestvideo[height<=?720]+bestaudio/bestvideo+bestaudio/best[height<=?720]/best";
                        Log("Enforced 720p format string: " + args[i + 1]);
                    } else if (targetQ == "1080") {
                        args[i + 1] = "bestvideo[height<=?1080]+bestaudio/bestvideo+bestaudio/best[height<=?1080]/best";
                        Log("Enforced 1080p format string: " + args[i + 1]);
                    }
                } else if (args[i].StartsWith("-f=")) {
                    if (targetQ == "360") {
                        args[i] = "-f=18/best[height<=?360]/bestvideo[height<=?360]+bestaudio/worst";
                        Log("Enforced 360p format string (AdsPow Speed Flow - Fast 18): " + args[i]);
                    } else if (targetQ == "720") {
                        args[i] = "-f=bestvideo[height<=?720]+bestaudio/bestvideo+bestaudio/best[height<=?720]/best";
                        Log("Enforced 720p format string: " + args[i]);
                    } else if (targetQ == "1080") {
                        args[i] = "-f=bestvideo[height<=?1080]+bestaudio/bestvideo+bestaudio/best[height<=?1080]/best";
                        Log("Enforced 1080p format string: " + args[i]);
                    }
                }
            }

            // 5. Run real yt-dlp (ensure embedded Node.js runtime is enabled for YouTube EJS challenges)
            if (!File.Exists(realYtDlp)) {
                Console.Error.WriteLine("[wrapper] yt-dlp_real.exe not found: " + realYtDlp);
                return 1;
            }
            args = WithNodeRuntime(args, exeDir);

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = realYtDlp;
            string fullArgs = "";
            foreach (string a in args) {
                if (fullArgs.Length > 0) fullArgs += " ";
                if (string.IsNullOrEmpty(a)) fullArgs += "\"\"";
                else if (!a.Contains(" ") && !a.Contains("\"")) fullArgs += a;
                else fullArgs += "\"" + a.Replace("\"", "\\\"") + "\"";
            }
            psi.Arguments = fullArgs;
            psi.UseShellExecute = false;

            Process p = Process.Start(psi);
            p.WaitForExit();

            if (p.ExitCode != 0 && !string.IsNullOrEmpty(outputPath) && File.Exists(outputPath)) {
                try {
                    if (new FileInfo(outputPath).Length < 65536) {
                        File.Delete(outputPath);
                        Log("Deleted tiny/corrupt failed download artifact: " + outputPath);
                    }
                } catch {}
            }

            // 6. If this was a full master video download (not P1-only fast E2E), create _master.mp4 snapshot for local part slicing
            if (!isPartDownload && !downloadedP1Only && p.ExitCode == 0 && !string.IsNullOrEmpty(outputPath) && File.Exists(outputPath)) {
                try {
                    FileInfo fi = new FileInfo(outputPath);
                    if (fi.Length > 65536) {
                        string dir = Path.GetDirectoryName(outputPath);
                        if (string.IsNullOrEmpty(dir)) dir = ".";
                        string fileNameWithoutExt = Path.GetFileNameWithoutExtension(outputPath);
                        string cleanName = Regex.Replace(fileNameWithoutExt, @"(?:\.mp4)?(?:\.hedge)?$", "", RegexOptions.IgnoreCase);
                        
                        if (!cleanName.EndsWith("_master", StringComparison.OrdinalIgnoreCase)) {
                            string masterSnapshot = Path.Combine(dir, cleanName + "_master.mp4");
                            File.Copy(outputPath, masterSnapshot, true);
                            Log(string.Format("Saved master video snapshot: {0} ({1:F2} MB)", masterSnapshot, fi.Length / (1024.0 * 1024.0)));

                            string hMaster = Path.Combine(dir, cleanName + "_h_master.mp4");
                            try { File.Copy(outputPath, hMaster, true); } catch {}

                            // Trim Part 1 / single outputPath locally to match autoSplit / defaultTrimLimit
                            if (File.Exists(ffmpegPath)) {
                                double outDur = GetMediaDuration(outputPath, ffmpegPath);
                                int trimTargetSec = 0;
                                int effTotal = 0;
                                if (autoSplitEnabled && p1Sec > 0) {
                                    int totalTrimSecCfg = (trimLimit >= 900 || trimLimit <= 0) ? (int)Math.Round(outDur) : (int)Math.Max(60, Math.Round(trimLimit * 60.0));
                                    effTotal = (outDur > 10.0) ? Math.Min(totalTrimSecCfg, (int)Math.Round(outDur)) : totalTrimSecCfg;
                                    int effP1 = p1Sec;
                                    if (effTotal > 0 && effTotal < totalTrimSecCfg) {
                                        if (splitMode == "minutes" || subMode == "custom_p1" || (p1 > 0 && splitMode != "parts")) {
                                            effP1 = Math.Min(effTotal, Math.Max(1, (int)Math.Round(p1 * 60.0)));
                                            if (effTotal - effP1 < 30) effP1 = effTotal;
                                        } else if (parts == 2 || subMode == "parts_2") {
                                            effP1 = (int)Math.Ceiling(effTotal / 2.0);
                                        } else {
                                            effP1 = (int)Math.Ceiling(effTotal / 3.0);
                                        }
                                    }
                                    trimTargetSec = effP1;
                                } else if (!autoSplitEnabled && trimLimit > 0 && trimLimit < 900) {
                                    trimTargetSec = (int)Math.Max(60, Math.Round(trimLimit * 60.0));
                                    effTotal = (int)Math.Min(trimTargetSec, Math.Round(outDur));
                                }

                                if (trimTargetSec > 0 && outDur > trimTargetSec + 2.0) {
                                    string tmpP1 = outputPath + ".p1trim.mp4";
                                    ProcessStartInfo psiP1 = new ProcessStartInfo {
                                        FileName = ffmpegPath,
                                        Arguments = string.Format("-y -ss 0 -i \"{0}\" -t {1} -c copy \"{2}\"", masterSnapshot, trimTargetSec, tmpP1),
                                        UseShellExecute = false,
                                        CreateNoWindow = true
                                    };
                                    using (Process pP1 = Process.Start(psiP1)) {
                                        pP1.WaitForExit(15000);
                                        if (pP1.ExitCode == 0 && File.Exists(tmpP1) && new FileInfo(tmpP1).Length > 1000) {
                                            File.Copy(tmpP1, outputPath, true);
                                            try { File.Delete(tmpP1); } catch {}
                                            Log(string.Format("Trimmed output from {0:F1}s to {1}s (effTotal={2}s)", outDur, trimTargetSec, effTotal));
                                        }
                                    }
                                }
                            }
                        }
                    }
                } catch {}
            }

            return p.ExitCode;
        }
    }
}
