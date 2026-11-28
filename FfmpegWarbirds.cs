// ============================================================================
// FfmpegWarbirds.cs — 1944 WWII SCR-522 Vacuum-Tube & Carbon-Mic Audio Filter
// ============================================================================
// Lightweight pass-through wrapper around DCS-ATC's tools\ffmpeg\ffmpeg-stock.exe.
// When %TMP%\DcsAtc-WwiiAudio.flag is active (WWII mode), upgrades DCS-ATC's
// modern VHF audio filter to a 1944 WWII aviation carbon-mic & vacuum-tube
// radio filter (narrow 420-2350 Hz bandpass, soft tanh tube overdrive/fuzz,
// gentle 6.5 Hz carrier flutter/breakup, and warm band-limited tube static).
// Passes 100% stock arguments through in modern jet missions.
// ============================================================================

using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

internal static class Program
{
    private const string WwiiTail =
        "aresample=48000,volume=8dB,asoftclip=type=tanh,highpass=f=420,lowpass=f=2350," +
        "tremolo=f=6.5:d=0.28,acompressor=threshold=0.125:ratio=3.5:makeup=1.4,volume=-3dB[v];" +
        "anoisesrc=r=48000:c=pink:a=0.022,highpass=f=420,lowpass=f=2350[n];" +
        "[v][n]amix=inputs=2:duration=first:normalize=0[m];" +
        "anoisesrc=r=48000:c=pink:a=0.055:d=0.12,highpass=f=500,lowpass=f=2500,afade=t=out:d=0.12[sq];" +
        "[m][sq]concat=n=2:v=0:a=1,alimiter=limit=0.5:level=disabled[out]";

    private static int Main(string[] args)
    {
        try
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string realFfmpeg = Path.Combine(exeDir, "ffmpeg-stock.exe");
            if (!File.Exists(realFfmpeg)) return 1;

            bool wwii = false;
            try
            {
                string flagFile = Path.Combine(Path.GetTempPath(), "DcsAtc-WwiiAudio.flag");
                wwii = File.Exists(flagFile);
            }
            catch { }

            bool hasFilter = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length - 1; i++)
                {
                    if (string.Equals(args[i], "-filter_complex", StringComparison.OrdinalIgnoreCase))
                    {
                        hasFilter = true;
                        if (wwii)
                        {
                            string fc = args[i + 1] ?? "";
                            if (fc.IndexOf("highpass=f=", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                // Preserve leading "[0:a]" and any "asetrate=...,atempo=...," pace prefix
                                Match m = Regex.Match(fc, @"^(\[0:a\](?:asetrate=[^,]+,atempo=[^,]+,)?)");
                                string prefix = m.Success ? m.Groups[1].Value : "[0:a]";
                                args[i + 1] = prefix + WwiiTail;
                            }
                        }
                    }
                }
            }

            string joined = JoinArgs(args);
            // Keep FFmpeg strictly single-threaded & BelowNormal priority on audio filter passes
            // so back-to-back TTS radio clips never cause all-core CPU spikes inside DCS
            string finalArgs = hasFilter ? ("-filter_complex_threads 1 -threads 1 " + joined) : joined;

            ProcessStartInfo psi = new ProcessStartInfo(realFfmpeg)
            {
                Arguments = finalArgs,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using (Process p = Process.Start(psi))
            {
                if (p == null) return 1;
                try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                p.WaitForExit();
                return p.ExitCode;
            }
        }
        catch
        {
            return 1;
        }
    }

    private static string JoinArgs(string[] args)
    {
        if (args == null || args.Length == 0) return "";
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < args.Length; i++)
        {
            if (i > 0) sb.Append(' ');
            string a = args[i] ?? "";
            if (a.Length == 0 || a.IndexOfAny(new char[] { ' ', '\t', '\"' }) >= 0)
            {
                sb.Append('\"');
                sb.Append(a.Replace("\\\"", "\\\\\"").Replace("\"", "\\\""));
                sb.Append('\"');
            }
            else
            {
                sb.Append(a);
            }
        }
        return sb.ToString();
    }
}
