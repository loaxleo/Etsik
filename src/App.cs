// Etsik - Windows app (formerly loaleo PC Tool)
// Compiled on your PC during setup (no ready-made .exe in the repository).
// C# 5 / .NET Framework 4 / WinForms: starts fast, needs little memory.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using System.Xml;
using Microsoft.Win32;
using LoaleoZeiten;

[assembly: System.Reflection.AssemblyTitle("Etsik")]
[assembly: System.Reflection.AssemblyProduct("Etsik")]
[assembly: System.Reflection.AssemblyVersion("7.5.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("7.5.0.0")]

namespace Loaleo
{
    // ==========================================================================
    // Paths & basics
    // ==========================================================================
    static class App
    {
        public const string Version = "7.5.0";
        public const string Repo = "loaxleo/Etsik";   // renamed from loaleo_pc_tool (GitHub redirects the old name)
        public const string Name = "Etsik";
        public const string CleanupTask = "Etsik - Cleanup";
        public const string UpdateTask = "Etsik - App updates";

        public static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory;
        public static readonly string StateDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Etsik");
        public static readonly string SecureDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Etsik");
        public static readonly string PsExe = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");

        public static string Exe { get { return Application.ExecutablePath; } }
        public static string InDir(string file) { return Path.Combine(Dir, file); }
        public static string InState(string file) { return Path.Combine(StateDir, file); }

        public static void Log(string where, Exception ex)
        {
            try
            {
                Directory.CreateDirectory(StateDir);
                File.AppendAllText(InState("error.log"),
                    DateTime.Now.ToString("s") + "  [" + where + "]  " + ex.Message + Environment.NewLine);
            }
            catch { }
        }

        // Runs a PowerShell script without any window
        public static void RunHidden(string script, string args)
        {
            if (!Path.IsPathRooted(script)) script = InDir(script);
            var psi = new ProcessStartInfo(PsExe,
                "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + script + "\" " + args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WorkingDirectory = Path.GetDirectoryName(script);
            Process.Start(psi);
        }


    }

    // ==========================================================================
    // settings.ini (shared with the PowerShell scripts)
    // ==========================================================================
    static class Settings
    {
        static Dictionary<string, string> data;
        static string FilePath { get { return App.InState("settings.ini"); } }

        static void Load()
        {
            if (data != null) return;
            data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) data[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                }
            }
            catch { }
        }

        public static string Get(string key, string fallback)
        {
            Load();
            string v;
            return data.TryGetValue(key, out v) && v.Length > 0 ? v : fallback;
        }

        public static int Int(string key, int fallback) { int v; return int.TryParse(Get(key, ""), out v) ? v : fallback; }

        public static void Set(string key, string value)
        {
            Load();
            data[key] = value;
            try
            {
                Directory.CreateDirectory(App.StateDir);
                var sb = new StringBuilder();
                foreach (var kv in data) sb.Append(kv.Key).Append('=').Append(kv.Value).Append("\r\n");
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex) { App.Log("settings", ex); }
        }
    }

    // ==========================================================================
    // Texts (lang\de.txt, lang\en.txt) - German is the default
    // ==========================================================================
    static class L
    {
        static readonly Dictionary<string, string> texts = new Dictionary<string, string>();
        public static string Code = "de";

        public static void Load(string code)
        {
            Code = code == "en" ? "en" : "de";
            texts.Clear();
            Read("en");                      // fallback for missing keys
            if (Code != "en") Read(Code);
        }

        static void Read(string code)
        {
            try
            {
                foreach (string line in File.ReadAllLines(Path.Combine(App.Dir, "lang", code + ".txt"), Encoding.UTF8))
                {
                    if (line.StartsWith("#")) continue;
                    int i = line.IndexOf('=');
                    if (i > 0) texts[line.Substring(0, i).Trim()] = line.Substring(i + 1).Replace("\\n", "\n");
                }
            }
            catch { }
        }

        public static string T(string key)
        {
            string v;
            return texts.TryGetValue(key, out v) ? v : key;
        }

        public static string F(string key, params object[] args)
        {
            try { return string.Format(T(key), args); } catch { return T(key); }
        }
    }

    // ==========================================================================
    // Sound (Windows Core Audio)
    // ==========================================================================
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        int f(); int g(); int h(); int i();
        int SetMasterVolumeLevelScalar(float fLevel, Guid pguidEventContext);
        int j();
        int GetMasterVolumeLevelScalar(out float pfLevel);
        int k(); int l(); int m(); int n();
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, Guid pguidEventContext);
        int GetMute(out bool pbMute);
    }

    [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        int Activate(ref Guid id, int clsCtx, int activationParams, out IAudioEndpointVolume aev);
    }

    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        int f();
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorComObject { }

    static class Sound
    {
        static IAudioEndpointVolume Endpoint()
        {
            var enumerator = new MMDeviceEnumeratorComObject() as IMMDeviceEnumerator;
            IMMDevice dev;
            Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(0, 1, out dev));
            IAudioEndpointVolume epv;
            Guid id = typeof(IAudioEndpointVolume).GUID;
            Marshal.ThrowExceptionForHR(dev.Activate(ref id, 23, 0, out epv));
            return epv;
        }

        // null = no audio device
        public static bool? Muted
        {
            get
            {
                try { bool m; Marshal.ThrowExceptionForHR(Endpoint().GetMute(out m)); return m; }
                catch { return null; }
            }
        }

        public static void SetMuted(bool mute)
        {
            Marshal.ThrowExceptionForHR(Endpoint().SetMute(mute, Guid.Empty));
        }

        // Switched by hand -> a Wi-Fi rule must not undo it later
        public static void ForgetRule()
        {
            try { File.Delete(Path.Combine(App.StateDir, "rule-state", "mute.txt")); } catch { }
        }

        // Returns the new state: true = muted, null = no device
        public static bool? Toggle()
        {
            bool? m = Muted;
            if (m == null) return null;
            SetMuted(!m.Value);
            ForgetRule();
            return !m.Value;
        }
    }

    // ==========================================================================
    // Scheduled tasks (fast COM check instead of slow PowerShell cmdlets)
    // ==========================================================================
    static class Tasks
    {
        public static void Run(string name)
        {
            dynamic svc = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            svc.Connect();
            dynamic task = svc.GetFolder("\\").GetTask(name);
            task.Run(null);
        }

        public static bool Exists(string name)
        {
            try
            {
                dynamic svc = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
                svc.Connect();
                dynamic folder = svc.GetFolder("\\");
                folder.GetTask(name);
                return true;
            }
            catch { return false; }
        }
    }

    // ==========================================================================
    // Ctrl+Alt+M shortcut
    // ==========================================================================
    static class Hotkey
    {
        static string Programs { get { return Environment.GetFolderPath(Environment.SpecialFolder.Programs); } }
        static readonly string[] Names = { "Etsik Fokusmodus (Strg+Alt+M).lnk", "Etsik Focus mode (Ctrl+Alt+M).lnk" };

        public static bool Installed
        {
            get
            {
                foreach (string n in Names) if (File.Exists(Path.Combine(Programs, n))) return true;
                return false;
            }
        }

        public static void Set(bool on)
        {
            foreach (string n in Names)
                try { File.Delete(Path.Combine(Programs, n)); } catch { }
            if (!on) return;
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic lnk = shell.CreateShortcut(Path.Combine(Programs, L.Code == "en" ? Names[1] : Names[0]));
            lnk.TargetPath = App.Exe;
            lnk.Arguments = "--toggle";
            lnk.WorkingDirectory = App.Dir;
            lnk.Hotkey = "CTRL+ALT+M";
            lnk.WindowStyle = 7;
            lnk.IconLocation = Path.Combine(Environment.SystemDirectory, "SndVol.exe") + ",0";
            lnk.Description = L.T("hotkey.desc");
            lnk.Save();
        }
    }

    // ==========================================================================
    // Wi-Fi rules: wifi-rules.txt = "action<TAB>network<TAB>network..."
    // ==========================================================================
    static class Rules
    {
        public static readonly string[] Keys = { "mute", "volume", "saver", "btoff", "bton" };
        public const string Times = "@zeiten";       // statt eines WLANs: waehrend der Zeiten (geteilt mit Xifez)

        public static string Show(List<string> list)
        {
            var names = new List<string>();
            foreach (string n in list) names.Add(n == Times ? L.T("rules.times") : n);
            return string.Join(", ", names.ToArray());
        }
        static string FilePath { get { return App.InState("wifi-rules.txt"); } }

        public static Dictionary<string, List<string>> Load()
        {
            var r = new Dictionary<string, List<string>>();
            foreach (string k in Keys) r[k] = new List<string>();
            try
            {
                foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    if (p.Length < 2 || !r.ContainsKey(p[0])) continue;
                    for (int i = 1; i < p.Length; i++)
                        if (p[i].Length > 0 && !r[p[0]].Contains(p[i])) r[p[0]].Add(p[i]);
                }
            }
            catch { }
            return r;
        }

        public static void Save(Dictionary<string, List<string>> r)
        {
            var sb = new StringBuilder();
            foreach (string k in Keys)
            {
                sb.Append(k);
                foreach (string n in r[k]) sb.Append('\t').Append(n);
                sb.Append("\r\n");
            }
            Directory.CreateDirectory(App.StateDir);
            File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
        }

        public static int ActiveCount()
        {
            int n = 0;
            foreach (var kv in Load()) if (kv.Value.Count > 0) n++;
            return n;
        }

        // Wi-Fi networks this PC knows: Windows network history + saved Wi-Fi profiles
        public static List<string> KnownNetworks()
        {
            var list = new List<string>();

            // 1) network history (always the 64-bit registry view)
            try
            {
                RegistryView view = Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default;
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (RegistryKey key = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\NetworkList\Profiles"))
                {
                    if (key != null)
                    {
                        foreach (string sub in key.GetSubKeyNames())
                        {
                            using (RegistryKey p = key.OpenSubKey(sub))
                            {
                                if (p == null) continue;
                                object type = p.GetValue("NameType");
                                string name = p.GetValue("ProfileName") as string;
                                if (type is int && (int)type == 71) Add(list, name);
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { App.Log("networks-registry", ex); }

            // 2) saved Wi-Fi profiles ("netsh wlan show profiles", any Windows language)
            try
            {
                var psi = new ProcessStartInfo("netsh.exe", "wlan show profiles");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.StandardOutputEncoding = Encoding.GetEncoding(
                    System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
                using (Process proc = Process.Start(psi))
                {
                    string output = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit(5000);
                    bool inList = false;
                    foreach (string raw in output.Split('\n'))
                    {
                        string line = raw.TrimEnd('\r');
                        string t = line.Trim();
                        if (t.Length > 2 && t.Trim('-').Length == 0) { inList = true; continue; }   // "-----" under a heading
                        if (!inList) continue;
                        int i = line.LastIndexOf(" : ", StringComparison.Ordinal);
                        if (i > 0) Add(list, line.Substring(i + 3).Trim());
                    }
                }
            }
            catch (Exception ex) { App.Log("networks-netsh", ex); }

            if (list.Count == 0) App.Log("networks", new Exception("no Wi-Fi networks found"));
            list.Sort(StringComparer.CurrentCultureIgnoreCase);
            return list;
        }

        static void Add(List<string> list, string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            name = name.Trim();
            foreach (string n in list) if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) return;
            list.Add(name);
        }
    }

    // ==========================================================================
    // Battery: charge from Windows, capacity + cycles + history from the battery report
    // ==========================================================================
    class BatteryPoint
    {
        public DateTime Date;
        public double Full, Design;
        public int Cycles = -1;   // known only for days the app itself read the report
        public double Health { get { return Design > 0 ? Full / Design * 100 : 0; } }
    }

    static class Battery
    {
        public static double Full, Design;
        public static int Cycles = -1;
        public static List<BatteryPoint> History = new List<BatteryPoint>();
        static bool loaded;
        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
        static string HistoryFile { get { return App.InState("battery-history.txt"); } }

        public static bool Present
        {
            get
            {
                try { return (SystemInformation.PowerStatus.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0; }
                catch { return false; }
            }
        }

        // "84 % · lädt" / "84 % · am Netz" / "84 % · noch 3 h 20 min"
        public static string ChargeText()
        {
            try { return ChargeText0(); } catch (Exception ex) { App.Log("battery", ex); return ""; }
        }

        static string ChargeText0()
        {
            PowerStatus ps = SystemInformation.PowerStatus;
            int pct = (int)Math.Round(ps.BatteryLifePercent * 100);
            if (ps.PowerLineStatus == PowerLineStatus.Online)
                return L.F((ps.BatteryChargeStatus & BatteryChargeStatus.Charging) != 0 ? "bat.charging" : "bat.plugged", pct);
            int sec = ps.BatteryLifeRemaining;
            if (sec > 0) return L.F("bat.left", pct, L.F("bat.time", sec / 3600, sec % 3600 / 60));
            return L.F("bat.pct", pct);
        }

        public static bool CheckedToday { get { return Settings.Get("batteryChecked", "") == DateTime.Now.ToString("yyyy-MM-dd"); } }

        // last known values (instant, from our own file)
        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            var list = new List<BatteryPoint>();
            try
            {
                if (File.Exists(HistoryFile))
                {
                    foreach (string line in File.ReadAllLines(HistoryFile))
                    {
                        string[] f = line.Split('\t');
                        DateTime d; double full, design;
                        if (f.Length >= 3 && DateTime.TryParseExact(f[0], "yyyy-MM-dd", Inv, System.Globalization.DateTimeStyles.None, out d) &&
                            double.TryParse(f[1], System.Globalization.NumberStyles.Float, Inv, out full) &&
                            double.TryParse(f[2], System.Globalization.NumberStyles.Float, Inv, out design) && full > 0 && design > 0)
                        {
                            var bp = new BatteryPoint(); bp.Date = d; bp.Full = full; bp.Design = design;
                            int cy;
                            if (f.Length >= 4 && int.TryParse(f[3], out cy) && cy > 0) bp.Cycles = cy;
                            list.Add(bp);
                        }
                    }
                }
            }
            catch (Exception ex) { App.Log("battery-load", ex); }
            list.Sort(delegate(BatteryPoint a, BatteryPoint b) { return a.Date.CompareTo(b.Date); });
            History = list;
            if (list.Count > 0) { Full = list[list.Count - 1].Full; Design = list[list.Count - 1].Design; }
            int c;
            if (int.TryParse(Settings.Get("batteryCycles", ""), out c)) Cycles = c;
        }

        // reads the Windows battery report (takes a few seconds -> background thread)
        public static bool Refresh()
        {
            string xml = App.InState("battery-report.xml");
            try
            {
                Directory.CreateDirectory(App.StateDir);
                if (!RunPowercfg("/batteryreport /xml /output \"" + xml + "\"") || !File.Exists(xml)) return false;
                var doc = new XmlDocument();
                doc.Load(xml);

                double full = 0, design = 0; int cycles = -1;
                XmlNode bat = doc.SelectSingleNode("//*[local-name()='Batteries']/*[local-name()='Battery']");
                if (bat != null)
                {
                    full = Num(bat, "FullChargeCapacity");
                    design = Num(bat, "DesignCapacity");
                    double c = Num(bat, "CycleCount");
                    if (c > 0) cycles = (int)c;
                }

                // merge: our file + report history + today, one point per day
                Load();
                var byDay = new SortedDictionary<string, BatteryPoint>();
                foreach (BatteryPoint bp in History) byDay[bp.Date.ToString("yyyy-MM-dd")] = bp;
                foreach (XmlNode n in doc.SelectNodes("//*[local-name()='HistoryEntry']"))
                {
                    double f = Num(n, "FullChargeCapacity"), d = Num(n, "DesignCapacity");
                    string ds = Text(n, "LocalEndDate") ?? Text(n, "EndDate") ?? Text(n, "LocalStartDate") ?? Text(n, "StartDate");
                    DateTime date;
                    if (f <= 0 || d <= 0 || ds == null || !DateTime.TryParse(ds, Inv, System.Globalization.DateTimeStyles.None, out date)) continue;
                    var bp = new BatteryPoint(); bp.Date = date.Date; bp.Full = f; bp.Design = d;
                    BatteryPoint old;
                    if (byDay.TryGetValue(bp.Date.ToString("yyyy-MM-dd"), out old)) bp.Cycles = old.Cycles;
                    byDay[bp.Date.ToString("yyyy-MM-dd")] = bp;
                }
                if (full > 0 && design > 0)
                {
                    var now = new BatteryPoint(); now.Date = DateTime.Now.Date; now.Full = full; now.Design = design; now.Cycles = cycles;
                    byDay[now.Date.ToString("yyyy-MM-dd")] = now;
                }

                var list = new List<BatteryPoint>(byDay.Values);
                // kept for good (one line per day, ~30 bytes); survives updates, reinstall keeps it too
                // format: date TAB full TAB design [TAB cycles] - newer versions must keep reading it
                if (list.Count > 7300) list.RemoveRange(0, list.Count - 7300);
                var lines = new List<string>();
                foreach (BatteryPoint bp in list)
                    lines.Add(bp.Date.ToString("yyyy-MM-dd") + "\t" + bp.Full.ToString(Inv) + "\t" + bp.Design.ToString(Inv) +
                              (bp.Cycles > 0 ? "\t" + bp.Cycles : ""));
                string tmp = HistoryFile + ".tmp";
                File.WriteAllLines(tmp, lines.ToArray());
                if (File.Exists(HistoryFile)) File.Replace(tmp, HistoryFile, null); else File.Move(tmp, HistoryFile);

                History = list;
                if (full > 0 && design > 0) { Full = full; Design = design; }
                else if (list.Count > 0) { Full = list[list.Count - 1].Full; Design = list[list.Count - 1].Design; }
                if (cycles > 0) { Cycles = cycles; Settings.Set("batteryCycles", cycles.ToString()); }
                Settings.Set("batteryChecked", DateTime.Now.ToString("yyyy-MM-dd"));
                return true;
            }
            catch (Exception ex) { App.Log("battery-report", ex); return false; }
            finally { try { File.Delete(xml); } catch { } }
        }

        // full HTML report from Windows, opened in the browser
        public static bool OpenReport()
        {
            string html = Path.Combine(Path.GetTempPath(), "loaleo-battery-report.html");
            if (!RunPowercfg("/batteryreport /output \"" + html + "\"") || !File.Exists(html)) return false;
            Process.Start(html);
            return true;
        }

        static bool RunPowercfg(string args)
        {
            try
            {
                var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    if (!p.WaitForExit(60000)) { try { p.Kill(); } catch { } return false; }
                    return p.ExitCode == 0;
                }
            }
            catch (Exception ex) { App.Log("powercfg", ex); return false; }
        }

        // value as child element or attribute (the report uses both)
        static string Text(XmlNode n, string name)
        {
            if (n.Attributes != null && n.Attributes[name] != null) return n.Attributes[name].Value;
            foreach (XmlNode c in n.ChildNodes) if (c.LocalName == name) return c.InnerText;
            return null;
        }

        static double Num(XmlNode n, string name)
        {
            string t = Text(n, name);
            double v;
            return t != null && double.TryParse(t.Trim(), System.Globalization.NumberStyles.Float, Inv, out v) ? v : 0;
        }
    }

    // ==========================================================================
    // Autostart: same places and on/off switch as the Task Manager (nothing is deleted)
    // ==========================================================================
    class StartupItem
    {
        public string Name, Display, Location, Target, Command;
        public bool System, Enabled;
    }

    static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

        // locations that need admin rights
        public static bool IsSystem(string loc) { return loc == "hklm-run" || loc == "hklm-run32" || loc == "common-folder"; }

        static RegistryKey Hklm(bool wow32)
        {
            return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,
                wow32 ? RegistryView.Registry32 : (Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default));
        }

        // where Windows keeps the on/off state for a location
        static RegistryKey ApprovedKey(string loc, bool write)
        {
            bool sys = IsSystem(loc);
            string sub = loc == "hklm-run32" ? "Run32" : (loc == "user-folder" || loc == "common-folder") ? "StartupFolder" : "Run";
            RegistryKey root = sys ? Hklm(false) : Registry.CurrentUser;
            return write ? root.CreateSubKey(Approved + sub) : root.OpenSubKey(Approved + sub);
        }

        public static List<StartupItem> List(bool details)
        {
            var list = new List<StartupItem>();
            try { ReadRun(list, Registry.CurrentUser, "hkcu-run", details); } catch (Exception ex) { App.Log("startup-hkcu", ex); }
            try { using (RegistryKey k = Hklm(false)) ReadRun(list, k, "hklm-run", details); } catch (Exception ex) { App.Log("startup-hklm", ex); }
            if (Environment.Is64BitOperatingSystem)
                try { using (RegistryKey k = Hklm(true)) ReadRun(list, k, "hklm-run32", details); } catch (Exception ex) { App.Log("startup-hklm32", ex); }
            ReadFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.Startup), "user-folder", details);
            ReadFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "common-folder", details);
            list.Sort(delegate(StartupItem a, StartupItem b) { return string.Compare(a.Display, b.Display, StringComparison.CurrentCultureIgnoreCase); });
            return list;
        }

        static void ReadRun(List<StartupItem> list, RegistryKey root, string loc, bool details)
        {
            using (RegistryKey run = root.OpenSubKey(RunKey))
            {
                if (run == null) return;
                foreach (string name in run.GetValueNames())
                {
                    if (name.Length == 0) continue;
                    string cmd = run.GetValue(name) as string;
                    if (string.IsNullOrEmpty(cmd)) continue;
                    // the same entry seen through the 32-bit view
                    if (loc == "hklm-run32" && list.Exists(delegate(StartupItem o) { return o.Location == "hklm-run" && o.Name == name && o.Command == cmd; })) continue;
                    var it = new StartupItem();
                    it.Name = name; it.Location = loc; it.System = IsSystem(loc); it.Command = cmd;
                    it.Target = details ? ExeFromCommand(cmd) : null;
                    it.Display = details ? Describe(it.Target, name) : name;
                    it.Enabled = IsEnabled(loc, name);
                    list.Add(it);
                }
            }
        }

        static void ReadFolder(List<StartupItem> list, string dir, string loc, bool details)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                foreach (string file in Directory.GetFiles(dir))
                {
                    string name = Path.GetFileName(file);
                    if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    if ((File.GetAttributes(file) & FileAttributes.Hidden) != 0) continue;
                    var it = new StartupItem();
                    it.Name = name; it.Location = loc; it.System = IsSystem(loc);
                    it.Target = details ? LinkTarget(file) : null;
                    it.Display = details ? Describe(it.Target, Path.GetFileNameWithoutExtension(name)) : name;
                    it.Enabled = IsEnabled(loc, name);
                    list.Add(it);
                }
            }
            catch (Exception ex) { App.Log("startup-folder", ex); }
        }

        // missing value = on; first byte even (02/06) = on, odd (03/07) = off
        static bool IsEnabled(string loc, string name)
        {
            try
            {
                using (RegistryKey k = ApprovedKey(loc, false))
                {
                    byte[] b = k == null ? null : k.GetValue(name) as byte[];
                    return b == null || b.Length == 0 || (b[0] & 1) == 0;
                }
            }
            catch { return true; }
        }

        public static bool IsEnabledNow(string loc, string name) { return IsEnabled(loc, name); }

        public static void SetEnabled(string loc, string name, bool on)
        {
            var b = new byte[12];
            b[0] = (byte)(on ? 2 : 3);
            if (!on) BitConverter.GetBytes(DateTime.Now.ToFileTimeUtc()).CopyTo(b, 4);
            using (RegistryKey k = ApprovedKey(loc, true)) k.SetValue(name, b, RegistryValueKind.Binary);
        }

        static string ExeFromCommand(string cmd)
        {
            try
            {
                cmd = Environment.ExpandEnvironmentVariables(cmd.Trim());
                if (cmd.StartsWith("\""))
                {
                    int e = cmd.IndexOf('"', 1);
                    return e > 1 ? cmd.Substring(1, e - 1) : cmd.Trim('"');
                }
                int i = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (i > 0) return cmd.Substring(0, i + 4);
                int sp = cmd.IndexOf(' ');
                return sp > 0 ? cmd.Substring(0, sp) : cmd;
            }
            catch { return null; }
        }

        static string LinkTarget(string file)
        {
            if (!file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return file;
            try
            {
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic lnk = sh.CreateShortcut(file);
                string t = lnk.TargetPath;
                return string.IsNullOrEmpty(t) ? null : t;
            }
            catch { return null; }
        }

        // readable name: file description of the program, else the entry name
        static string Describe(string exe, string fallback)
        {
            try
            {
                if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
                {
                    FileVersionInfo v = FileVersionInfo.GetVersionInfo(exe);
                    string d = (v.FileDescription ?? "").Trim();
                    if (d.Length < 2) d = (v.ProductName ?? "").Trim();
                    if (d.Length >= 2) return d;
                }
            }
            catch { }
            return fallback;
        }
    }

    // ==========================================================================
    // Quiet hints on the main screen (at most one, only when it matters)
    // ==========================================================================
    static class Hints
    {
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();

        public static bool RestartPending()
        {
            try
            {
                RegistryView view = Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default;
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                {
                    foreach (string k in new[] {
                        @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired",
                        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending" })
                        using (RegistryKey key = hklm.OpenSubKey(k)) if (key != null) return true;
                }
            }
            catch { }
            return false;
        }

        public static int DaysSinceStart()
        {
            try { return (int)(GetTickCount64() / 86400000UL); } catch { return 0; }
        }

        // text of the most important hint, or null; cleanup = the hint leads to "Clean up C:"
        public static string Current(double freeGb, float used, out bool cleanup)
        {
            cleanup = false;
            if (RestartPending()) return L.T("hint.restart.updates");
            if (freeGb > 0 && (freeGb < 10 || used > 0.9f)) { cleanup = true; return L.F("hint.drive", freeGb.ToString("0.0")); }
            return null;
        }
    }

    // ==========================================================================
    // winget (Microsoft App Installer) - needed for silent app updates
    // ==========================================================================
    static class Winget
    {
        public static bool Installed()
        {
            try
            {
                string apps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
                if (File.Exists(apps)) return true;
                foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                {
                    if (dir.Trim().Length == 0) continue;
                    try { if (File.Exists(Path.Combine(dir.Trim(), "winget.exe"))) return true; } catch { }
                }
            }
            catch (Exception ex) { App.Log("winget", ex); }
            return false;
        }

        // App Installer is often present but not yet registered for this user -> register it (no download)
        public static bool TryRegister()
        {
            try
            {
                var psi = new ProcessStartInfo(App.PsExe, "-NoProfile -ExecutionPolicy Bypass -Command " +
                    "\"Add-AppxPackage -RegisterByFamilyName -MainPackage Microsoft.DesktopAppInstaller_8wekyb3d8bbwe\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi)) p.WaitForExit(120000);
            }
            catch (Exception ex) { App.Log("winget-register", ex); }
            return Installed();
        }

        // Microsoft Store page of "App Installer" - the user clicks "Install" there
        public static void OpenStore()
        {
            try { Process.Start("ms-windows-store://pdp/?productid=9NBLGGH4NNS1"); }
            catch
            {
                try { Process.Start("https://apps.microsoft.com/detail/9NBLGGH4NNS1"); } catch (Exception ex) { App.Log("winget-store", ex); }
            }
        }
    }

    // ==========================================================================
    // Updates from GitHub
    // ==========================================================================
    static class Updater
    {
        // update mode: auto | notify | off
        public static string Mode { get { return Settings.Get("update", "notify"); } }

        static Version Norm(string v)
        {
            Version r;
            if (v == null) return null;
            v = v.Trim().TrimStart('v', 'V');
            if (v.IndexOf('.') < 0) v += ".0";
            return Version.TryParse(v, out r) ? r : null;
        }

        public static bool IsNewer(string v)
        {
            Version a = Norm(v), b = Norm(App.Version);
            return a != null && b != null && a > b;
        }

        // Latest release on GitHub; null if unavailable
        public static string Latest(out string zipUrl)
        {
            zipUrl = null;
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
            using (var wc = new WebClient())
            {
                wc.Headers.Add("User-Agent", "etsik");
                wc.Encoding = Encoding.UTF8;
                string json = wc.DownloadString("https://api.github.com/repos/" + App.Repo + "/releases/latest");
                Match tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                // the release ZIP with the fixed name; older releases only have GitHub's source ZIP
                Match zip = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+/(?:Etsik|loaleo_pc_tool)\\.zip)\"");
                if (!zip.Success) zip = Regex.Match(json, "\"zipball_url\"\\s*:\\s*\"([^\"]+)\"");
                if (zip.Success) zipUrl = zip.Groups[1].Value;
                return tag.Success ? tag.Groups[1].Value.TrimStart('v', 'V') : null;
            }
        }

        // Checks at most once a day; returns the newer version or null
        public static string CheckDaily() { return Check(false); }

        public static string Check(bool now)
        {
            if (Mode == "off" && !now) return null;
            string stamp = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm", System.Globalization.CultureInfo.InvariantCulture);
            DateTime last;
            bool recent = DateTime.TryParseExact(Settings.Get("updateCheckedAt", ""), "yyyy-MM-ddTHH:mm", System.Globalization.CultureInfo.InvariantCulture,
                              System.Globalization.DateTimeStyles.None, out last) && (DateTime.UtcNow - last).TotalHours < 3;
            if (!now && recent)
            {
                string known = Settings.Get("updateAvailable", "");
                return IsNewer(known) ? known : null;
            }
            string url;
            string latest = Latest(out url);
            Settings.Set("updateCheckedAt", stamp);
            if (latest != null && IsNewer(latest))
            {
                Settings.Set("updateAvailable", latest);
                return latest;
            }
            Settings.Set("updateAvailable", "");
            return null;
        }

        // Downloads the release and starts its setup in update mode (no questions)
        public static void Install()
        {
            string url;
            string latest = Latest(out url);
            if (latest == null || url == null) throw new Exception(L.T("upd.none"));
            string temp = Path.Combine(Path.GetTempPath(), "etsik-update-" + DateTime.Now.ToString("yyyyMMddHHmmss"));
            Directory.CreateDirectory(temp);
            string zipFile = Path.Combine(temp, "release.zip");
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            using (var wc = new WebClient())
            {
                wc.Headers.Add("User-Agent", "etsik");
                wc.DownloadFile(url, zipFile);
            }
            string folder = Path.Combine(temp, "x");
            ZipFile.ExtractToDirectory(zipFile, folder);
            string[] found = Directory.GetFiles(folder, "Setup.ps1", SearchOption.AllDirectories);
            if (found.Length == 0) throw new Exception("Setup.ps1 not found");
            App.RunHidden(found[0], "-Update -CleanupFolder \"" + temp + "\"");
        }
    }

    // ==========================================================================
    // Colors (D3 look) & sizes
    // ==========================================================================
    class Palette
    {
        public string Key;
        public Color Bg, Line, Text, Muted, Hover, Pressed, Focus, Raised, BarFill, SegActive;
        public Color Face, FaceOn, ShadowDark, ShadowLight, LedOff, Accent;
    }

    static class Theme
    {
        static Color C(string hex) { return ColorTranslator.FromHtml(hex); }

        // all looks share one lightness, saturation and contrast; only the hue changes
        static Palette Make(string key, string bg, string face, string faceOn, string dark, string light, string ledOff, string ink, string muted)
        {
            var p = new Palette();
            p.Key = key;
            p.Bg = C(bg); p.Face = C(face); p.FaceOn = C(faceOn);
            p.ShadowDark = C(dark); p.ShadowLight = C(light); p.LedOff = C(ledOff);
            p.Text = C(ink); p.Muted = C(muted);
            p.Line = p.LedOff; p.Hover = p.Face; p.Raised = p.Face; p.Pressed = p.FaceOn;
            p.Focus = p.Muted; p.BarFill = p.Muted; p.SegActive = p.LedOff;
            string acc;
            p.Accent = C(Accents.TryGetValue(key, out acc) ? acc : "#FF5A1F");
            return p;
        }

        static readonly Dictionary<string, string> Accents = new Dictionary<string, string>
        {
            { "himmel", "#2580C1" }, { "lavendel", "#825EB9" }, { "rose", "#B94769" },
            { "sand", "#BA6826" }, { "salbei", "#48823B" }, { "graphit", "#F0EEE8" }, { "weiss", "#1C1C1A" }
        };

        public static readonly Dictionary<string, Palette> All = new Dictionary<string, Palette>
        {
            { "himmel", Make("himmel", "#BECFDC", "#C5D6E3", "#B6C8D6", "#9FB1BF", "#DCEDFA", "#98ACBB", "#1B232A", "#465867") },
            { "lavendel", Make("lavendel", "#CFC9DB", "#D6D0E3", "#C7C2D5", "#B0ABBE", "#EDE7FA", "#ACA5BA", "#242029", "#5A5165") },
            { "rose", Make("rose", "#DDC6C8", "#E4CDCF", "#D6BEC1", "#BFA7AA", "#FBE4E6", "#BBA2A4", "#2A1E1F", "#674E4F") },
            { "sand", Make("sand", "#D7CABA", "#DED1C1", "#D0C3B2", "#B9AC9B", "#F5E8D8", "#B4A794", "#262118", "#605440") },
            { "salbei", Make("salbei", "#C7D0BE", "#CED7C5", "#C0C9B6", "#A9B29F", "#E5EEDC", "#A3AD99", "#1E241B", "#4E5A47") },
            { "graphit", Make("graphit", "#26272A", "#2C2D31", "#232427", "#18191B", "#36383D", "#45474D", "#F0EEE8", "#9A9890") },
            { "weiss", Make("weiss", "#F1F1EE", "#F8F8F6", "#ECECE8", "#D2D2CD", "#FFFFFF", "#CBCBC5", "#1C1C1A", "#62625D") },
        };

        public static readonly string[] Colors = { "himmel", "lavendel", "rose", "sand", "salbei" };
        // the light on the button, the scale, switches: one accent per look
        public static Color Led { get { return P.Accent; } }

        public static Palette P = All["himmel"];
        public static string ColorKey = "himmel";
        public static bool IsDark { get { return P.Key == "graphit"; } }
        public static bool Neutral { get { return P.Key == "graphit" || P.Key == "weiss"; } }

        static void Set(string key)
        {
            if (!All.ContainsKey(key)) key = ColorKey;
            P = All[key];
            if (!Neutral) { ColorKey = key; Settings.Set("color", key); }
            Settings.Set("theme", key);
        }

        // colour dot: next colour, or back to the colour from white/graphite
        public static void NextColor()
        {
            if (Neutral) Set(ColorKey);
            else Set(Colors[(Array.IndexOf(Colors, P.Key) + 1) % Colors.Length]);
            Share();
        }

        // same look in Xifez (Zeiten.cs): Xifez names its colours differently
        static readonly string[] Ours = { "himmel", "lavendel", "rose", "sand", "salbei" };
        static readonly string[] Theirs = { "blau", "violett", "rot", "orange", "gruen" };

        public static void Use(string key) { Set(key); }

        static void Share()
        {
            string look = Neutral ? "ruhe:" + P.Key : "farbe:" + Theirs[Array.IndexOf(Ours, P.Key)];
            long t;
            Zeiten.SetLook(look, out t);
            Settings.Set("lookstand", t.ToString());
        }

        // look from Xifez, if newer; true = changed
        public static bool TakeShared()
        {
            long mine, t;
            long.TryParse(Settings.Get("lookstand", "0"), out mine);
            string look = Zeiten.NewLook(mine, out t);
            if (look == null) return false;
            Settings.Set("lookstand", t.ToString());
            string[] p = look.Split(':');
            if (p.Length != 2) return false;
            string key = p[0] == "ruhe" ? p[1] : p[0] == "farbe" && Array.IndexOf(Theirs, p[1]) >= 0 ? Ours[Array.IndexOf(Theirs, p[1])] : null;
            if (key == null || !All.ContainsKey(key) || key == P.Key) return false;   // yellow and pink only exist in Xifez
            Set(key);
            return true;
        }

        public static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        // rounded rectangle
        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var path = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        // soft card: a quiet shadow below right, the face on top
        public static void Card(Graphics g, RectangleF r, float rad, Color face, bool shadow)
        {
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (shadow)
            {
                var sr = r; sr.Offset(S(2), S(2));
                using (var sp = Round(sr, rad))
                using (var b = new SolidBrush(Color.FromArgb(IsDark ? 170 : 120, P.ShadowDark))) g.FillPath(b, sp);
                var lr = r; lr.Offset(-S(1), -S(1));
                using (var lp = Round(lr, rad))
                using (var b = new SolidBrush(Color.FromArgb(IsDark ? 90 : 160, P.ShadowLight))) g.FillPath(b, lp);
            }
            using (var path = Round(r, rad))
            using (var b = new SolidBrush(face)) g.FillPath(b, path);
            g.SmoothingMode = old;
        }

        // on/off switch: a pill with a round knob, orange when on
        public static void Switch(Graphics g, Rectangle r, int state, bool enabled)
        {
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color track = state == 1 ? Led : state == 0 ? P.ShadowDark : Mix(P.Bg, P.ShadowDark, 0.5f);
            if (!enabled) track = Mix(track, P.Bg, 0.5f);
            using (var path = Round(r, r.Height / 2f))
            using (var b = new SolidBrush(track)) g.FillPath(b, path);
            float k = r.Height - S(6);
            float kx = state == 1 ? r.Right - S(3) - k : state == 0 ? r.X + S(3) : r.X + (r.Width - k) / 2f;
            Color knob = state == 1 ? (Neutral ? P.Bg : Color.White) : IsDark ? P.LedOff : P.ShadowLight;
            using (var b = new SolidBrush(knob)) g.FillEllipse(b, kx, r.Y + S(3), k, k);
            g.SmoothingMode = old;
        }

        // half-moon: white <-> graphite
        public static void ToggleNeutral() { Set(P.Key == "weiss" ? "graphit" : "weiss"); Share(); }

        public static float Scale = 1f;
        public static int S(float v) { return (int)Math.Round(v * Scale); }

        // in pixels times the Windows scale, like Xifez: text and layout always grow together
        public static Font Normal, Bold, Small, SmallBold, Title, Big;
        static Font Px(string name, float px) { return new Font(name, px * Scale, GraphicsUnit.Pixel); }
        public static void MakeFonts()
        {
            Normal = Px("Segoe UI", 13); Bold = Px("Segoe UI Semibold", 13);
            Small = Px("Segoe UI", 11); SmallBold = Px("Segoe UI Semibold", 11);
            Title = Px("Segoe UI Semibold", 15); Big = Px("Segoe UI Light", 35);
        }

        public static void Load()
        {
            string c = Settings.Get("color", "himmel");
            ColorKey = Array.IndexOf(Colors, c) >= 0 ? c : "himmel";
            string t = Settings.Get("theme", "");
            if (t == "Dark") t = "graphit";          // from 4.x
            else if (t == "Light") t = ColorKey;
            else if (t == "")
            {
                // first start: follow the Windows app mode
                t = ColorKey;
                try
                {
                    object v = Registry.GetValue(
                        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                        "AppsUseLightTheme", 1);
                    if (v is int && (int)v == 0) t = "graphit";
                }
                catch { }
            }
            P = All.ContainsKey(t) ? All[t] : All[ColorKey];
        }

        public const TextFormatFlags Left = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        public const TextFormatFlags Right = TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        public const TextFormatFlags Center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        public const TextFormatFlags Wrap = TextFormatFlags.Left | TextFormatFlags.Top |
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
    }

    // ==========================================================================
    // Window dragging (from any empty spot)
    // ==========================================================================
    static class Drag
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public static void Attach(Control c)
        {
            c.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left || c.Cursor == Cursors.Hand) return;   // clickable: no drag
                Form f = c.FindForm();
                if (f == null) return;
                ReleaseCapture();
                SendMessage(f.Handle, 0xA1, (IntPtr)2, IntPtr.Zero);   // WM_NCLBUTTONDOWN, HTCAPTION
            };
        }
    }

    // ==========================================================================
    // Space hogs: what takes a lot of room and is not cleaned up automatically.
    // Only shows; things go to the recycle bin one by one, never straight away.
    // ==========================================================================
    class Hog
    {
        public string Name = "", Kind = "", Place = "";   // Kind: driver, installer, file, cloud, backup, phone, rest, folder
        public string[] Paths = new string[0];
        public long Size;
        public string Process;                            // must not run while its data is thrown away
        public bool CanBin { get { return Kind != "folder"; } }   // not recognised: only look inside
    }

    static class Hogs
    {
        const long MB = 1048576;
        static readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        static readonly string Roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        static string SysRoot { get { return Path.GetPathRoot(Environment.SystemDirectory); } }

        // cloud only (OneDrive and others): takes no room here
        const int CloudOnly = 0x400000 | 0x40000 | 0x1000;
        static readonly List<string> Cloud = CloudDirs();
        static List<string> CloudDirs()
        {
            var l = new List<string>();
            foreach (string v in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
            {
                string p = Environment.GetEnvironmentVariable(v);
                if (!string.IsNullOrEmpty(p)) l.Add(p.TrimEnd('\\'));
            }
            return l;
        }
        static bool InCloud(string path)
        {
            foreach (string c in Cloud) if (Under(path + "\\", c)) return true;
            return false;
        }

        // links are not followed; OneDrive marks its folders the same way, but they are real
        static bool Skip(DirectoryInfo d) { return (d.Attributes & FileAttributes.ReparsePoint) != 0 && !InCloud(d.FullName); }
        static bool Online(FileSystemInfo f) { return ((int)f.Attributes & CloudOnly) != 0; }

        class Sum { public long Size; public int Inf, Setup; }

        // walks a folder without following links; what cannot be read is left out
        static void Walk(string dir, Func<bool> stop, Func<DirectoryInfo, bool> into, Action<FileInfo> file)
        {
            var todo = new Stack<string>();
            todo.Push(dir);
            while (todo.Count > 0 && !stop())
            {
                try
                {
                    foreach (FileSystemInfo f in new DirectoryInfo(todo.Pop()).EnumerateFileSystemInfos())
                    {
                        try
                        {
                            var d = f as DirectoryInfo;
                            if (d == null) { if (!Online(f)) file((FileInfo)f); }
                            else if (!Skip(d) && (into == null || into(d))) todo.Push(d.FullName);
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }

        static Sum Measure(string dir, Func<bool> stop)
        {
            var s = new Sum();
            Walk(dir, stop, null, delegate(FileInfo f)
            {
                s.Size += f.Length;
                string x = f.Extension.ToLowerInvariant();
                if (x == ".inf") s.Inf++;
                else if (x == ".exe" || x == ".msi" || x == ".cab") s.Setup++;
            });
            return s;
        }

        // where PC and graphics card makers unpack their driver downloads
        static readonly Regex Maker = new Regex("^(swsetup|esupport|amd|ati|nvidia|intel|realtek|dell|hp|lenovo|asus|acer|msi|gigabyte|samsung|toshiba|fujitsu|medion|huawei|lg)$", RegexOptions.IgnoreCase);
        static readonly Regex DriverWord = new Regex("driver|treiber|chipset", RegexOptions.IgnoreCase);

        static bool IsDriver(string name, Sum s)
        {
            if (DriverWord.IsMatch(name)) return s.Inf > 0 || s.Setup > 0;
            return s.Inf > 0 && (Maker.IsMatch(name) || s.Inf >= 10);
        }

        static readonly HashSet<string> NotOurs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Windows", "Windows.old", "Program Files", "Program Files (x86)", "Program Files (Arm)", "ProgramData", "Users", "Recovery",
            "System Volume Information", "PerfLogs", "Config.Msi", "MSOCache", "Documents and Settings", "inetpub", "OEM", "System Repair", "WindowsApps", "Boot", "EFI"
        };

        public static string Downloads()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"))
                {
                    string v = k == null ? null : k.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string;
                    if (!string.IsNullOrEmpty(v)) return Environment.ExpandEnvironmentVariables(v).TrimEnd('\\');
                }
            }
            catch { }
            return Path.Combine(Profile, "Downloads");
        }

        static bool Under(string path, string dir)
        {
            return !string.IsNullOrEmpty(dir) && path.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        static string Short(string path)
        {
            return Under(path, Profile) ? path.Substring(Profile.Length).TrimStart('\\') : path;
        }

        public static List<Hog> Scan(Func<bool> stop)
        {
            var list = new List<Hog>();
            string root = SysRoot, downloads = Downloads();

            // folders right on C: - drivers of any maker, and big ones nobody knows
            try
            {
                foreach (DirectoryInfo d in new DirectoryInfo(root).EnumerateDirectories())
                {
                    if (stop()) return list;
                    try
                    {
                        if (d.Name.StartsWith("$") || NotOurs.Contains(d.Name) || (d.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        AddFolder(list, d, stop, true);
                    }
                    catch { }
                }
            }
            catch (Exception ex) { App.Log("hogs-root", ex); }

            // driver folders unpacked in Downloads
            var inDrivers = new List<string>();
            try
            {
                foreach (DirectoryInfo d in new DirectoryInfo(downloads).EnumerateDirectories())
                    if (!Skip(d) && !stop() && AddFolder(list, d, stop, false)) inDrivers.Add(d.FullName);
            }
            catch { }

            // big files of your own and installers
            Action<FileInfo> look = delegate(FileInfo f)
            {
                if (f.Length < 50 * MB) return;
                bool setup = Under(f.FullName, downloads) && Regex.IsMatch(f.Extension, "^\\.(exe|msi|msix|msixbundle|appx|appxbundle)$", RegexOptions.IgnoreCase);
                if (!setup && f.Length < 200 * MB) return;
                var h = new Hog { Name = f.Name, Kind = setup ? "installer" : "file", Size = f.Length, Paths = new[] { f.FullName }, Place = Short(f.DirectoryName) };
                if (InCloud(f.FullName)) h.Kind = "cloud";
                list.Add(h);
            };
            Func<DirectoryInfo, bool> into = delegate(DirectoryInfo d)
            {
                if (d.Name.StartsWith(".") || inDrivers.Contains(d.FullName)) return false;
                return !string.Equals(d.FullName, Path.Combine(Profile, "AppData"), StringComparison.OrdinalIgnoreCase);
            };
            Walk(Profile, stop, into, look);
            if (!Under(downloads, Profile) && Under(downloads, root)) Walk(downloads, stop, into, look);

            // backups that pile up
            try
            {
                foreach (DirectoryInfo v in new DirectoryInfo(Path.Combine(Local, "Microsoft\\OneNote")).EnumerateDirectories())
                    foreach (string n in new[] { "Backup", "Sicherung" })
                        AddKnown(list, "OneNote", "backup", null, 200 * MB, stop, Path.Combine(v.FullName, n));
            }
            catch { }
            AddKnown(list, "iPhone, iPad", "phone", null, 200 * MB, stop,
                Path.Combine(Roaming, "Apple Computer\\MobileSync\\Backup"), Path.Combine(Profile, "Apple\\MobileSync\\Backup"));

            // browsers that are gone, but whose data stayed
            string installed = Installed();
            if (installed != null)
            {
                Rest(list, installed, stop, "Vivaldi", "Vivaldi", "vivaldi", "Vivaldi");
                Rest(list, installed, stop, "Zen", "Zen Browser", "zen", "zen");
                Rest(list, installed, stop, "Chrome", "Google Chrome", "chrome", "Google\\Chrome");
                Rest(list, installed, stop, "Brave", "Brave", "brave", "BraveSoftware\\Brave-Browser");
                Rest(list, installed, stop, "Firefox", "Firefox", "firefox", "Mozilla\\Firefox");
                Rest(list, installed, stop, "Opera", "Opera", "opera", "Opera Software");
            }

            list.Sort(delegate(Hog a, Hog b) { return b.Size.CompareTo(a.Size); });
            return list;
        }

        static bool AddFolder(List<Hog> list, DirectoryInfo d, Func<bool> stop, bool unknownToo)
        {
            Sum s = Measure(d.FullName, stop);
            bool driver = IsDriver(d.Name, s);
            if (driver && s.Size >= 100 * MB)
                list.Add(new Hog { Name = d.Name, Kind = "driver", Size = s.Size, Paths = new[] { d.FullName }, Place = Short(d.FullName) });
            else if (!driver && unknownToo && s.Size >= 1024 * MB)
                list.Add(new Hog { Name = d.Name, Kind = "folder", Size = s.Size, Paths = new[] { d.FullName }, Place = d.FullName });
            return driver;
        }

        static void AddKnown(List<Hog> list, string name, string kind, string process, long min, Func<bool> stop, params string[] dirs)
        {
            var there = new List<string>();
            long size = 0;
            foreach (string d in dirs)
            {
                if (!Directory.Exists(d) || (File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                there.Add(d);
                size += Measure(d, stop).Size;
            }
            if (there.Count > 0 && size >= min)
                list.Add(new Hog { Name = name, Kind = kind, Process = process, Size = size, Paths = there.ToArray(), Place = Short(there[0]) });
        }

        static void Rest(List<Hog> list, string installed, Func<bool> stop, string name, string display, string exe, string dir)
        {
            try
            {
                if (installed.IndexOf("\n" + display, StringComparison.OrdinalIgnoreCase) >= 0 || installed.IndexOf("\nMozilla " + display, StringComparison.OrdinalIgnoreCase) >= 0) return;
                if (installed.IndexOf("\n" + exe + ".exe", StringComparison.OrdinalIgnoreCase) >= 0) return;
                if (File.Exists(Path.Combine(Local, "Microsoft\\WindowsApps\\" + exe + ".exe"))) return;       // Store version
                if (File.Exists(Path.Combine(Local, dir + "\\Application\\" + exe + ".exe"))) return;
                if (Process.GetProcessesByName(exe).Length > 0) return;                                          // portable version
                AddKnown(list, name, "rest", exe, 50 * MB, stop, Path.Combine(Local, dir), Path.Combine(Roaming, dir));
            }
            catch (Exception ex) { App.Log("hogs-rest", ex); }
        }

        // names of all installed programs and registered .exe files, one per line; null = could not be read
        static string Installed()
        {
            var sb = new StringBuilder("\n");
            try
            {
                foreach (RegistryHive hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                    foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                        using (RegistryKey b = RegistryKey.OpenBaseKey(hive, view))
                        {
                            using (RegistryKey k = b.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall"))
                                if (k != null)
                                    foreach (string n in k.GetSubKeyNames())
                                        using (RegistryKey s = k.OpenSubKey(n))
                                            if (s != null) sb.Append(s.GetValue("DisplayName") as string).Append('\n');
                            using (RegistryKey k = b.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths"))
                                if (k != null) foreach (string n in k.GetSubKeyNames()) sb.Append(n).Append('\n');
                        }
            }
            catch (Exception ex) { App.Log("hogs-installed", ex); return null; }
            return sb.ToString();
        }

        // --- recycle bin -------------------------------------------------------------
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Op64 { public IntPtr hwnd; public uint func; public string from, to; public ushort flags; public int aborted; public IntPtr map; public string title; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
        struct Op32 { public IntPtr hwnd; public uint func; public string from, to; public ushort flags; public int aborted; public IntPtr map; public string title; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")] static extern int FileOp64(ref Op64 op);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")] static extern int FileOp32(ref Op32 op);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetVolumeNameForVolumeMountPoint(string mount, StringBuilder name, int len);

        // Windows deletes for good what does not fit into the bin - then rather nothing happens
        static bool Fits(Hog h)
        {
            try
            {
                var name = new StringBuilder(60);
                if (!GetVolumeNameForVolumeMountPoint(Path.GetPathRoot(h.Paths[0]), name, name.Capacity)) return true;
                Match m = Regex.Match(name.ToString(), "\\{[^}]+\\}");
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\" + m.Value))
                {
                    if (k == null) return true;   // Windows asks itself (flag below)
                    if (Convert.ToInt32(k.GetValue("NukeOnDelete", 0)) == 1) return false;
                    long max = Convert.ToInt64(k.GetValue("MaxCapacity", 0));
                    return max <= 0 || h.Size <= max * MB;
                }
            }
            catch { return true; }
        }

        // null = in the bin, otherwise the key of the message
        public static string ToBin(Hog h, IntPtr owner)
        {
            if (!h.CanBin) return "msg.failed";
            if (h.Process != null && Process.GetProcessesByName(h.Process).Length > 0) return "hog.busy";
            if (!Fits(h)) return "hog.toobig";
            // undo = recycle bin; no question - except Windows would delete for good
            const ushort flags = 0x40 | 0x10 | 0x4000;
            string from = string.Join("\0", h.Paths) + "\0\0";
            int code;
            bool aborted;
            if (IntPtr.Size == 8)
            {
                var op = new Op64 { hwnd = owner, func = 3, from = from, flags = flags };
                code = FileOp64(ref op); aborted = op.aborted != 0;
            }
            else
            {
                var op = new Op32 { hwnd = owner, func = 3, from = from, flags = flags };
                code = FileOp32(ref op); aborted = op.aborted != 0;
            }
            bool left = false;
            foreach (string p in h.Paths) if (File.Exists(p) || Directory.Exists(p)) left = true;
            if (!left) return null;
            if (code != 0) App.Log("hogs-bin", new Exception("SHFileOperation " + code));
            return aborted ? "" : "hog.busy";
        }

        public static void Open(Hog h)
        {
            try
            {
                string p = h.Paths[0];
                Process.Start("explorer.exe", File.Exists(p) ? "/select,\"" + p + "\"" : "\"" + p + "\"");
            }
            catch (Exception ex) { App.Log("hogs-open", ex); }
        }
    }

    // ==========================================================================
    // Drawn controls
    // ==========================================================================
    // Clickable row in the D3 look: title, optional sub line, right text or ON/OFF switch
    class Row : Control
    {
        public string Title = "", Sub = null, RightText = null;
        public int Seg = -1;            // -1 none, 0 off, 1 on, 2 unknown
        public int Speaker = 0;         // 0 none, 1 sound on, 2 muted
        public bool Centered = false, Filled = false, BoldTitle = false, Plain = false;
        bool hover, down;

        public Row()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }

        protected override bool IsInputKey(Keys k) { return k == Keys.Enter || k == Keys.Space || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.P;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : p.Bg);
            if (Plain)
            {
                TextRenderer.DrawText(g, Title, Theme.Small, ClientRectangle, hover ? p.Text : p.Muted, Theme.Center);
                return;
            }

            // soft card that sinks in when pressed
            int sh = Theme.S(3);
            var card = new RectangleF(Theme.S(1), Theme.S(1), Width - sh - Theme.S(1), Height - sh - Theme.S(1));
            if (down && Enabled) card.Offset(Theme.S(1), Theme.S(1));
            float rad = Theme.S(12);
            if (Filled)
            {
                Color face = down ? p.FaceOn : hover ? Theme.Mix(p.Face, p.ShadowLight, 0.45f) : p.Face;
                Theme.Card(g, card, rad, face, Enabled && !down);
            }
            else if (Enabled && (hover || down))
                Theme.Card(g, card, rad, down ? p.FaceOn : p.Face, false);
            if (Focused && ShowFocusCues)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = Theme.Round(card, rad))
                using (var pen = new Pen(p.Muted, Theme.S(1.5f))) g.DrawPath(pen, path);
                g.SmoothingMode = SmoothingMode.Default;
            }

            int cw = (int)card.Right;
            Color text = Enabled ? p.Text : p.Muted;
            var area = new Rectangle((int)card.X, (int)card.Y, (int)card.Width, (int)card.Height);
            if (Centered)
            {
                TextRenderer.DrawText(g, Title, Theme.Bold, area, text, Theme.Center);
                return;
            }

            int pad = Theme.S(9);
            int x = (int)card.X + pad;
            if (Speaker > 0)
            {
                DrawSpeaker(g, new Rectangle(x, area.Y + (area.Height - Theme.S(22)) / 2, Theme.S(22), Theme.S(22)), text, Speaker == 2);
                x += Theme.S(22) + Theme.S(14);
            }

            int right = cw - pad;
            if (Seg >= 0)
            {
                int sw = Theme.S(40), shh = Theme.S(22);
                var sr = new Rectangle(right - sw, area.Y + (area.Height - shh) / 2, sw, shh);
                Theme.Switch(g, sr, Seg, Enabled);
                right = sr.X - Theme.S(12);
            }
            else if (!string.IsNullOrEmpty(RightText))
            {
                Size sz = TextRenderer.MeasureText(RightText, Theme.Small);
                TextRenderer.DrawText(g, RightText, Theme.Small, new Rectangle(right - sz.Width, area.Y, sz.Width, area.Height), p.Muted, Theme.Right);
                right -= sz.Width + Theme.S(12);
            }

            Font tf = BoldTitle ? Theme.Bold : Theme.Normal;
            if (Sub == null)
            {
                if (Filled && TextRenderer.MeasureText(Title, tf).Width > right - x)
                    TextRenderer.DrawText(g, Title, Theme.Small, new Rectangle(x, area.Y, right - x, area.Height), text, Theme.Wrap | TextFormatFlags.VerticalCenter);
                else
                    TextRenderer.DrawText(g, Title, tf, new Rectangle(x, area.Y, right - x, area.Height), text, Theme.Left);
            }
            else
            {
                int th = TextRenderer.MeasureText("Ag", tf).Height, sh2 = TextRenderer.MeasureText("Ag", Theme.Small).Height;
                int ty = area.Y + (area.Height - th - sh2 - Theme.S(1)) / 2;
                TextRenderer.DrawText(g, Title, tf, new Rectangle(x, ty, right - x, th), text, Theme.Left);
                TextRenderer.DrawText(g, Sub, Theme.Small, new Rectangle(x, ty + th + Theme.S(1), right - x, sh2), p.Muted, Theme.Left);
            }
        }

        static void DrawSpeaker(Graphics g, Rectangle r, Color c, bool muted)
        {
            float k = r.Width / 24f;
            Func<float, float, PointF> P = (px, py) => new PointF(r.X + px * k, r.Y + py * k);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(c, 1.8f * k))
            {
                pen.LineJoin = LineJoin.Miter;
                g.DrawPolygon(pen, new[] { P(11, 5), P(6, 9), P(3, 9), P(3, 15), P(6, 15), P(11, 19) });
                if (muted)
                {
                    g.DrawLine(pen, P(16, 9), P(22, 15));
                    g.DrawLine(pen, P(22, 9), P(16, 15));
                }
                else
                {
                    g.DrawArc(pen, r.X + 6.93f * k, r.Y + 7f * k, 10f * k, 10f * k, -44.4f, 88.8f);
                    g.DrawArc(pen, r.X + 1.86f * k, r.Y + 2f * k, 20f * k, 20f * k, -44.4f, 88.8f);
                }
            }
            g.SmoothingMode = SmoothingMode.Default;
        }
    }

    // Non-clickable text: caption, "label ... value" line, wrapped note
    class TextLine : Control
    {
        public string LeftText = "", RightText = null;
        public bool Caption = false, Wrap = false, Muted = false;
        readonly bool link;
        bool hover;

        public TextLine() : this(false) { }

        // link = clickable status line with details behind it
        public TextLine(bool link)
        {
            this.link = link;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            if (link)
            {
                Cursor = Cursors.Hand;
                MouseEnter += delegate { hover = true; Invalidate(); };
                MouseLeave += delegate { hover = false; Invalidate(); };
            }
            else Drag.Attach(this);
        }

        int Inset { get { return Theme.S(10); } }

        public int NeededHeight(int width)
        {
            if (Wrap) return TextRenderer.MeasureText(LeftText, Theme.Small, new Size(width - 2 * Inset, 1000), Theme.Wrap).Height + Theme.S(2);
            return TextRenderer.MeasureText("Ag", Caption ? Theme.SmallBold : Theme.Small).Height + Theme.S(2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.P;
            e.Graphics.Clear(p.Bg);
            Font f = Caption ? Theme.SmallBold : Theme.Small;
            Color c = (Caption || Muted || Wrap) ? p.Muted : p.Text;
            var r = new Rectangle(Inset, 0, Width - 2 * Inset, Height);
            if (Wrap)
            {
                TextRenderer.DrawText(e.Graphics, LeftText, f, r, c, Theme.Wrap);
                return;
            }
            if (link && hover) Theme.Card(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Theme.S(6), p.Face, false);
            TextRenderer.DrawText(e.Graphics, LeftText, f, r, c, Theme.Left);
            if (RightText != null)
                TextRenderer.DrawText(e.Graphics, link ? RightText + "  \u203A" : RightText, f, r, p.Text, Theme.Right);
        }
    }

    // ==========================================================================
    // A running PC check / cleanup / app update. The script writes one line per event
    // into a small file (see Lang.ps1); the app reads it and answers in a second file.
    // ==========================================================================
    class Job
    {
        public readonly string Kind, ProgressPath, AnswerPath;
        public DateTime Started = DateTime.UtcNow;
        public bool Seen, Done, Failed;
        public int Step, Total;
        public string StepText = "";
        public readonly List<string[]> Items = new List<string[]>();   // level, label, value, hint
        public readonly List<string[]> Todos = new List<string[]>();   // id, value: what "do it all" can fix
        public readonly List<string> Lines = new List<string>();
        public string AskId, AskKind, AskText;
        public readonly List<string[]> AskOptions = new List<string[]>();
        public readonly Dictionary<string, string> Result = new Dictionary<string, string>();
        public string Error;
        public bool Cancelling;
        long offset;

        public Job(string kind, string progressPath, string answerPath)
        {
            Kind = kind; ProgressPath = progressPath; AnswerPath = answerPath;
            if (answerPath != null) try { File.Delete(answerPath); } catch { }
        }

        public bool Finished { get { return Done || Failed; } }
        public int Percent { get { return Done ? 100 : Total > 0 ? Math.Min(99, (Step - 1) * 100 / Total + 100 / Total / 2) : 0; } }
        public string R(string key) { string v; return Result.TryGetValue(key, out v) ? v : ""; }

        // reads new lines; true when something changed
        public bool Poll()
        {
            try
            {
                if (!File.Exists(ProgressPath)) return false;
                var fi = new FileInfo(ProgressPath);
                if (!Seen && fi.LastWriteTimeUtc < Started.AddSeconds(-2)) return false;   // an old run
                if (fi.Length < offset) offset = 0;
                if (fi.Length == offset) return false;
                byte[] data;
                using (var fs = new FileStream(ProgressPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    fs.Seek(offset, SeekOrigin.Begin);
                    data = new byte[fs.Length - offset];
                    int n = 0;
                    while (n < data.Length) { int r = fs.Read(data, n, data.Length - n); if (r <= 0) break; n += r; }
                }
                int end = Array.LastIndexOf(data, (byte)'\n');
                if (end < 0) return false;
                string text = new UTF8Encoding(false).GetString(data, 0, end + 1);
                offset += end + 1;
                foreach (string raw in text.Split('\n'))
                {
                    string line = raw.TrimEnd('\r').TrimStart('﻿');
                    if (line.Length > 0) Handle(line.Split('|'));
                }
                return true;
            }
            catch (Exception ex) { App.Log("job-" + Kind, ex); return false; }
        }

        void Handle(string[] f)
        {
            switch (f[0])
            {
                case "START":
                    Seen = true; Step = Total = 0; StepText = ""; Items.Clear(); Todos.Clear(); Lines.Clear(); Result.Clear(); AskId = null;
                    break;
                case "STEP":
                    if (f.Length >= 4) { int.TryParse(f[1], out Step); int.TryParse(f[2], out Total); StepText = f[3]; }
                    AskId = null;
                    break;
                case "ITEM":
                    if (f.Length >= 4) Items.Add(new[] { f[1], f[2], f[3], null });
                    break;
                case "HINT":
                    if (f.Length >= 2 && Items.Count > 0) { var it = Items[Items.Count - 1]; it[3] = it[3] == null ? f[1] : it[3] + "\n" + f[1]; }
                    break;
                case "LIST":
                    if (f.Length >= 2) Lines.Add(f[1]);
                    break;
                case "TODO":
                    if (f.Length >= 2) Todos.Add(new[] { f[1], f.Length >= 3 ? f[2] : "" });
                    break;
                case "ASK":
                    if (f.Length >= 4)
                    {
                        AskId = f[1]; AskKind = f[2]; AskText = f[3]; AskOptions.Clear();
                        for (int i = 4; i < f.Length; i++)
                        {
                            int eq = f[i].IndexOf('=');
                            if (eq > 0) AskOptions.Add(new[] { f[i].Substring(0, eq), f[i].Substring(eq + 1) });
                        }
                    }
                    break;
                case "DONE":
                    for (int i = 1; i < f.Length; i++)
                    {
                        int eq = f[i].IndexOf('=');
                        if (eq > 0) Result[f[i].Substring(0, eq)] = f[i].Substring(eq + 1);
                    }
                    Done = true; AskId = null;
                    break;
                case "ERROR":
                    Error = f.Length > 1 ? f[1] : ""; Failed = true;
                    break;
            }
        }

        public void Answer(string value)
        {
            if (AnswerPath == null || AskId == null) return;
            try { File.AppendAllText(AnswerPath, AskId + "|" + value + "\r\n"); } catch (Exception ex) { App.Log("answer", ex); }
            AskId = null;
        }

        public void Cancel()
        {
            Cancelling = true;
            if (AnswerPath == null) return;
            try { File.AppendAllText(AnswerPath, "cancel\r\n"); } catch (Exception ex) { App.Log("cancel", ex); }
        }
    }

    // --- progress on the scale: ticks light up in orange ---------------------------------
    class Ring : Control
    {
        public float Fraction;
        public int Spin = -1;          // >= 0: searching, a short run of ticks goes round
        public bool Done;
        public string Center = "";

        public Ring()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Drag.Attach(this);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.P;
            Graphics g = e.Graphics;
            g.Clear(p.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = Width / 2f, cy = Height / 2f;
            float outer = Math.Min(Width, Height) / 2f - Theme.S(4);
            int lit = Done ? 24 : (int)Math.Round(24 * Math.Max(0f, Math.Min(1f, Fraction)));
            for (int i = 0; i < 24; i++)
            {
                bool on = Spin >= 0 ? ((i - Spin + 24) % 24) < 3 : i < lit;
                using (var pen = new Pen(on ? Theme.Led : p.Muted, Theme.S(on ? 3 : 2)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    double a = i * Math.PI / 12;
                    float len = i % 6 == 0 ? Theme.S(14) : Theme.S(7);
                    g.DrawLine(pen, cx + (float)Math.Sin(a) * outer, cy - (float)Math.Cos(a) * outer,
                                    cx + (float)Math.Sin(a) * (outer - len), cy - (float)Math.Cos(a) * (outer - len));
                }
            }
            float r = outer - Theme.S(30);
            using (var b = new SolidBrush(p.Face)) g.FillEllipse(b, cx - r, cy - r, 2 * r, 2 * r);
            if (Done)
            {
                using (var pen = new Pen(Theme.Led, Theme.S(4)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(pen, new[] { new PointF(cx - r * 0.28f, cy + r * 0.02f), new PointF(cx - r * 0.06f, cy + r * 0.24f), new PointF(cx + r * 0.3f, cy - r * 0.2f) });
            }
            else if (!string.IsNullOrEmpty(Center))
                TextRenderer.DrawText(g, Center, Theme.Title, new Rectangle(0, 0, Width, Height), p.Text, Theme.Center);
            else
                using (var b = new SolidBrush(Theme.Led)) g.FillEllipse(b, cx - Theme.S(7), cy - Theme.S(7), Theme.S(14), Theme.S(14));
        }
    }

    // --- an action: round pill, filled (main action) or outlined ----------------------------
    class Pill : Control
    {
        public bool Primary;
        bool hover, down;

        public Pill()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Enter || k == Keys.Space || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        // text only, like the links on the main screen: the main action in the accent colour
        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.P;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : p.Bg);
            Color c = !Enabled ? p.LedOff : Primary ? (hover || down ? Theme.Mix(Theme.Led, p.Text, 0.35f) : Theme.Led) : (hover || down ? p.Text : p.Muted);
            Rectangle r = ClientRectangle;
            if (down && Enabled) r.Offset(0, Theme.S(1));
            TextRenderer.DrawText(g, Text, Theme.Bold, r, c, Theme.Center);
            if (Focused && ShowFocusCues)
            {
                Size s = TextRenderer.MeasureText(Text, Theme.Bold);
                int ly = r.Top + (r.Height + s.Height) / 2 - Theme.S(1);
                using (var pen = new Pen(c, Theme.S(1))) g.DrawLine(pen, (Width - s.Width) / 2 + Theme.S(4), ly, (Width + s.Width) / 2 - Theme.S(4), ly);
            }
        }
    }

    // --- one result of the PC check: dot, label, value, hint (a hint, not a button) ----------
    class ResultLine : Control
    {
        public string Level = "OK", Label = "", Value = "", Hint;
        public bool Issue { get { return Level == "BAD" || Level == "WARN"; } }
        public int Box = -1;   // 0/1: a tick box instead of the dot (clickable)
        protected override void OnClick(EventArgs e) { if (Box >= 0) { Box = 1 - Box; Invalidate(); } base.OnClick(e); }

        public ResultLine()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Drag.Attach(this);
        }

        int TextX { get { return Theme.S(10) + Theme.S(8) + Theme.S(10); } }
        int Line { get { return TextRenderer.MeasureText("Ag", Theme.Normal).Height + Theme.S(4); } }
        int SmallLine { get { return TextRenderer.MeasureText("Ag", Theme.Small).Height + Theme.S(1); } }

        // value next to the label when both fit, else below it
        bool Stacked(int width)
        {
            int room = width - TextX - Theme.S(10);
            return TextRenderer.MeasureText(Label, Theme.Normal).Width + Theme.S(16) + TextRenderer.MeasureText(Value, Theme.Small).Width > room;
        }

        public int Needed(int width)
        {
            int h = Line;
            if (Stacked(width)) h += SmallLine;
            if (Hint != null) h += SmallLine;
            return h + Theme.S(2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.P;
            Graphics g = e.Graphics;
            g.Clear(p.Bg);
            int x = Theme.S(10), d = Theme.S(6), lh = Line, sh = SmallLine;
            Color label = Issue ? p.Text : p.Muted;
            if (Box >= 0)
            {
                int bs = Theme.S(13), by = (lh - bs) / 2, bx = x - Theme.S(2);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = Theme.Round(new RectangleF(bx, by, bs, bs), Theme.S(4)))
                {
                    if (Box == 1) using (var br = new SolidBrush(Theme.Led)) g.FillPath(br, path);
                    else using (var pen = new Pen(p.Muted, Theme.S(1.5f))) g.DrawPath(pen, path);
                }
                if (Box == 1)
                    using (var pen = new Pen(p.Bg, Theme.S(1.8f)))
                        g.DrawLines(pen, new[] { new PointF(bx + bs * 0.22f, by + bs * 0.52f), new PointF(bx + bs * 0.43f, by + bs * 0.72f), new PointF(bx + bs * 0.8f, by + bs * 0.28f) });
                g.SmoothingMode = SmoothingMode.Default;
            }
            else if (Issue)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var b = new SolidBrush(Theme.Led)) g.FillEllipse(b, x + Theme.S(1), (lh - d) / 2, d, d);
                g.SmoothingMode = SmoothingMode.Default;
            }
            int tx = TextX, tw = Width - tx - Theme.S(10);
            var ellipsis = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            int y = 0;
            if (Stacked(Width))
            {
                TextRenderer.DrawText(g, Label, Theme.Normal, new Rectangle(tx, y, tw, lh), label, Theme.Left | ellipsis);
                y += lh;
                TextRenderer.DrawText(g, Value, Theme.Small, new Rectangle(tx, y - Theme.S(3), tw, sh), p.Muted, Theme.Left | ellipsis);
                y += sh;
            }
            else
            {
                int vw = TextRenderer.MeasureText(Value, Theme.Small).Width;
                TextRenderer.DrawText(g, Label, Theme.Normal, new Rectangle(tx, y, tw - vw - Theme.S(16), lh), label, Theme.Left | ellipsis);
                TextRenderer.DrawText(g, Value, Theme.Small, new Rectangle(tx, y, tw, lh), p.Muted, Theme.Right);
                y += lh;
            }
            if (Hint != null)
            {
                string first = Hint.Split('\n')[0];
                TextRenderer.DrawText(g, first, Theme.Small, new Rectangle(tx, y - Theme.S(3), tw, sh), p.Muted, Theme.Left | ellipsis);
            }
        }
    }

    // --- the one button: focus mode -----------------------------------------------------
    class Dial : Control
    {
        public bool On, Available = true;
        public float Progress = -1;   // >= 0: a job runs, ticks light up
        public int Spin = -1;         // >= 0: searching, a short run of ticks goes round
        bool hover, down;

        public Dial()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            MouseEnter += delegate { hover = true; Invalidate(); };
            MouseLeave += delegate { hover = false; down = false; Invalidate(); };
            MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } };
            MouseUp += delegate { down = false; Invalidate(); };
        }

        static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        // soft round shadow / glow
        static void Blob(Graphics g, float cx, float cy, float r, float blur, Color c, int alpha)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(cx - r - blur, cy - r - blur, 2 * (r + blur), 2 * (r + blur));
                using (var b = new PathGradientBrush(path))
                {
                    b.CenterPoint = new PointF(cx, cy);
                    b.CenterColor = Color.FromArgb(alpha, c);
                    b.SurroundColors = new[] { Color.FromArgb(0, c) };
                    float f = r / (r + blur);
                    b.FocusScales = new PointF(f, f);
                    g.FillPath(b, path);
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.P;
            Graphics g = e.Graphics;
            g.Clear(p.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = Width / 2f, cy = Height / 2f;
            float outer = Math.Min(Width, Height) / 2f - Theme.S(4);

            // scale: 24 ticks, longer every quarter; while a job runs they light up
            int lit = Progress >= 0 ? (int)Math.Round(24 * Math.Min(1f, Progress)) : 0;
            for (int i = 0; i < 24; i++)
            {
                bool on = Spin >= 0 ? ((i - Spin + 24) % 24) < 3 : i < lit;
                using (var pen = new Pen(on ? Theme.Led : p.Muted, Theme.S(on ? 3 : 2)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    double a = i * Math.PI / 12;
                    float len = (i % 6 == 0 ? Theme.S(14) : Theme.S(7)) * outer / Theme.S(131);
                    g.DrawLine(pen, cx + (float)Math.Sin(a) * outer, cy - (float)Math.Cos(a) * outer,
                                    cx + (float)Math.Sin(a) * (outer - len), cy - (float)Math.Cos(a) * (outer - len));
                }
            }

            float k = outer / Theme.S(131);
            float r = outer * 0.735f;
            float off = Theme.S(10) * k, blur = Theme.S(22) * k;
            bool pressed = (On || down) && Available;
            if (!pressed)
            {
                Blob(g, cx + off, cy + off, r, blur, p.ShadowDark, 255);
                Blob(g, cx - off, cy - off, r, blur, p.ShadowLight, 255);
                Color face = hover && Available ? Mix(p.Face, p.ShadowLight, 0.35f) : p.Face;
                using (var b = new SolidBrush(face)) g.FillEllipse(b, cx - r, cy - r, 2 * r, 2 * r);
            }
            else
            {
                // pressed in: dark at the top left, light at the bottom right, soft towards the middle
                var rect = new RectangleF(cx - r, cy - r, 2 * r, 2 * r);
                using (var lg = new LinearGradientBrush(rect, p.ShadowDark, p.ShadowLight, 45f))
                    g.FillEllipse(lg, rect);
                Blob(g, cx + Theme.S(2), cy + Theme.S(2), r - Theme.S(16), Theme.S(14), p.FaceOn, 255);
            }

            float led = Theme.S(8);
            Color ledColor = On && Available ? Theme.Led : p.LedOff;
            if (On && Available && Theme.IsDark) Blob(g, cx, cy, led, Theme.S(12), Theme.Led, 140);
            using (var b = new SolidBrush(ledColor)) g.FillEllipse(b, cx - led, cy - led, 2 * led, 2 * led);
        }
    }

    // --- small round switches in the header ----------------------------------------------
    class Mini : Control
    {
        public string Kind;   // "mode", "color", "close"
        bool hover;

        public Mini(string kind, string tip, ToolTip tips)
        {
            Kind = kind;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            MouseEnter += delegate { hover = true; Invalidate(); };
            MouseLeave += delegate { hover = false; Invalidate(); };
            // no tooltip: like Xifez, nothing pops up on hover
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.P;
            Graphics g = e.Graphics;
            g.Clear(p.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // quiet until the mouse is on it
            Color ink = hover ? p.Text : Color.FromArgb((p.Bg.R + p.Muted.R * 2) / 3, (p.Bg.G + p.Muted.G * 2) / 3, (p.Bg.B + p.Muted.B * 2) / 3);
            float cx = Width / 2f, cy = Height / 2f, r = Theme.S(6.5f);
            using (var pen = new Pen(ink, Theme.S(1.5f)))
            {
                if (Kind == "close")
                {
                    float d = Theme.S(4.5f);
                    g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d);
                    g.DrawLine(pen, cx - d, cy + d, cx + d, cy - d);
                    return;
                }
                if (Kind == "color")   // always the colour you get, also on white/graphite - like Xifez
                    using (var b = new SolidBrush(Theme.All[Theme.ColorKey].ShadowDark)) g.FillEllipse(b, cx - r, cy - r, 2 * r, 2 * r);
                if (Kind == "mode")
                    using (var b = new SolidBrush(ink)) g.FillPie(b, cx - r, cy - r, 2 * r, 2 * r, 90, 180);
                g.DrawEllipse(pen, cx - r, cy - r, 2 * r, 2 * r);
            }
        }
    }

    // --- number + unit in the header, opens details -----------------------------------------
    class Stat : Control
    {
        public string Number = "", Unit = "";
        bool hover, clickable = true;

        public bool Clickable
        {
            set { clickable = value; Cursor = value ? Cursors.Hand : Cursors.Default; }
        }

        public Stat()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            MouseEnter += delegate { hover = true; Invalidate(); };
            MouseLeave += delegate { hover = false; Invalidate(); };
        }

        public int Needed()
        {
            return TextRenderer.MeasureText(Number, Theme.SmallBold, Size.Empty, TextFormatFlags.NoPadding).Width +
                   TextRenderer.MeasureText((Unit.StartsWith("/") ? "" : " ") + Unit, Theme.Small, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.P;
            e.Graphics.Clear(p.Bg);
            int w = TextRenderer.MeasureText(e.Graphics, Number, Theme.SmallBold, Size.Empty, TextFormatFlags.NoPadding).Width;
            TextRenderer.DrawText(e.Graphics, Number, Theme.SmallBold, new Rectangle(0, 0, w + Theme.S(2), Height), p.Text, Theme.Left | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(e.Graphics, (Unit.StartsWith("/") ? "" : " ") + Unit, Theme.Small, new Rectangle(w, 0, Math.Max(1, Width - w), Height), hover && clickable ? p.Text : p.Muted, Theme.Left | TextFormatFlags.NoPadding);
        }
    }

    // --- centred text, optionally clickable (focus label, hint, links) -----------------------
    class Caption : Control
    {
        public Font TextFont = Theme.Normal;
        public bool Muted, Link, Left0, Wrap, Accent;
        bool hover;

        public Caption(bool link)
        {
            Link = link;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            if (link)
            {
                Cursor = Cursors.Hand;
                MouseEnter += delegate { hover = true; Invalidate(); };
                MouseLeave += delegate { hover = false; Invalidate(); };
            }
            else Drag.Attach(this);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.P;
            e.Graphics.Clear(p.Bg);
            Color c = Accent ? (hover ? Theme.Mix(Theme.Led, p.Text, 0.35f) : Theme.Led) : hover ? p.Text : Muted ? p.Muted : p.Text;
            TextRenderer.DrawText(e.Graphics, Text, TextFont, ClientRectangle, c,
                Wrap ? (Theme.Wrap | TextFormatFlags.HorizontalCenter) : (Left0 ? Theme.Left : Theme.Center) | TextFormatFlags.EndEllipsis);
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
    }

    // Battery capacity over time: one bar per month (or per day while the history is short)
    class HistoryChart : Control
    {
        public List<string> Labels = new List<string>();
        public List<double> Values = new List<double>();   // percent of design capacity

        public HistoryChart()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Drag.Attach(this);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.P;
            Graphics g = e.Graphics;
            g.Clear(p.Bg);
            int n = Values.Count;
            if (n == 0) return;
            int top = Theme.S(16), labelH = Theme.S(18);
            int bottom = Height - labelH;
            int chartH = bottom - top;
            double min = 100;
            foreach (double v in Values) min = Math.Min(min, v);
            double lo = Math.Min(50, Math.Floor((min - 5) / 10) * 10), hi = 100;
            int gap = Theme.S(4);
            int bw = Math.Min(Theme.S(26), (Width - gap * (n - 1)) / n);

            using (var dash = new Pen(p.Line) { DashStyle = DashStyle.Dot })
                g.DrawLine(dash, 0, top, Width - 1, top);                    // 100 % = new
            using (var pen = new Pen(p.Line)) g.DrawLine(pen, 0, bottom, Width - 1, bottom);
            TextRenderer.DrawText(g, "100 %", Theme.Small, new Rectangle(0, 0, Width, top - Theme.S(2)), p.Muted, Theme.Right);

            for (int i = 0; i < n; i++)
            {
                double v = Math.Max(lo, Math.Min(hi, Values[i]));
                int h = Math.Max(1, (int)Math.Round((v - lo) / (hi - lo) * chartH));
                int x = i * (bw + gap);
                bool last = i == n - 1;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var b = new SolidBrush(last ? Theme.Led : p.Line))
                using (var path = Theme.Round(new RectangleF(x, bottom - h, bw, h), Math.Min(Theme.S(4), h / 2f)))
                    g.FillPath(b, path);
                g.SmoothingMode = SmoothingMode.Default;
            }
            var lab = new Rectangle(0, bottom + Theme.S(2), Width, labelH - Theme.S(2));
            TextRenderer.DrawText(g, Labels[0], Theme.Small, lab, p.Muted, Theme.Left);
            if (n > 1)
            {
                string t = Labels[n - 1] + " · " + Math.Round(Values[n - 1]) + " %";
                int lastRight = (n - 1) * (bw + gap) + bw;
                int w = TextRenderer.MeasureText(t, Theme.Small).Width;
                int firstW = TextRenderer.MeasureText(Labels[0], Theme.Small).Width;
                int x = Math.Max(firstW + Theme.S(12), lastRight - w);
                TextRenderer.DrawText(g, t, Theme.Small, new Rectangle(x, lab.Y, w + Theme.S(4), lab.Height), p.Text, Theme.Left);
            }
        }
    }

    // Checkbox row for the network dropdown
    class CheckRow : Control
    {
        public bool Checked;
        bool hover;
        public CheckRow()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { Checked = !Checked; Invalidate(); base.OnClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.P;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : p.Bg);
            if (hover) Theme.Card(g, new RectangleF(0, 1, Width - 1, Height - 3), Theme.S(8), Theme.Mix(p.Face, p.ShadowLight, 0.45f), false);
            int b = Theme.S(16), y = (Height - b) / 2, x = Theme.S(6);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Theme.Round(new RectangleF(x, y, b, b), Theme.S(5)))
            {
                if (Checked) using (var br = new SolidBrush(Theme.Led)) g.FillPath(br, path);
                else using (var pen = new Pen(p.Muted, Theme.S(1.5f))) g.DrawPath(pen, path);
            }
            g.SmoothingMode = SmoothingMode.Default;
            if (Checked)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(Color.White, Theme.S(2)))
                    g.DrawLines(pen, new[] { new PointF(x + b * 0.2f, y + b * 0.5f), new PointF(x + b * 0.42f, y + b * 0.72f), new PointF(x + b * 0.82f, y + b * 0.25f) });
                g.SmoothingMode = SmoothingMode.Default;
            }
            TextRenderer.DrawText(g, Text, Theme.Small, new Rectangle(x + b + Theme.S(8), 0, Width - x - b - Theme.S(8), Height), p.Text, Theme.Left);
        }
    }

    // ==========================================================================
    // Small notice at the bottom right (shortcut feedback, update notice)
    // ==========================================================================
    class Notice : Form
    {
        // exactly like Xifez: one line, flat on the background, optional action in the accent on the right
        readonly string text, action;
        bool hover;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

        public Notice(string text, string action, int ms, EventHandler onClick)
        {
            this.text = text ?? ""; this.action = action ?? "";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.P.Bg;
            ClientSize = new Size(Theme.S(300), Theme.S(64));
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - Theme.S(12), wa.Bottom - Height - Theme.S(12));
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Cursor = onClick != null ? Cursors.Hand : Cursors.Default;
            MouseEnter += delegate { hover = true; Invalidate(); };
            MouseLeave += delegate { hover = false; Invalidate(); };
            MouseClick += delegate { Close(); if (onClick != null) onClick(this, EventArgs.Empty); };
            timer.Interval = ms;
            timer.Tick += delegate { if (!hover) { timer.Stop(); Close(); } };
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { CreateParams p = base.CreateParams; p.ExStyle |= 0x8 | 0x80 | 0x8000000; return p; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int v = 2; DwmSetWindowAttribute(Handle, 33, ref v, 4); } catch { }
        }

        protected override void OnShown(EventArgs e) { timer.Start(); base.OnShown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.P;
            e.Graphics.Clear(p.Bg);
            const TextFormatFlags f = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
            int m = Theme.S(18), w = action.Length > 0 ? TextRenderer.MeasureText(e.Graphics, action, Theme.Bold, Size.Empty, f).Width + Theme.S(4) : 0;
            TextRenderer.DrawText(e.Graphics, text, Theme.Normal, new Rectangle(m, 0, Width - 2 * m - w - Theme.S(10), Height), p.Text, f);
            if (w > 0) TextRenderer.DrawText(e.Graphics, action, Theme.Bold, new Rectangle(Width - m - w, 0, w, Height), hover ? p.Text : p.Accent, f | TextFormatFlags.Right);
        }
    }

    // ==========================================================================
    // Network dropdown (checkboxes, only known networks)
    // ==========================================================================
    // ==========================================================================
    // Week to drag, like in Xifez: across = time of day (from 6:00), down = Mon..Sun.
    // Starting on an empty slot paints, starting on a filled one erases.
    // With a calendar: this week as it is in the calendar, only to look at.
    // ==========================================================================
    class WeekGrid : Control
    {
        public bool ReadOnly;
        const int First = 12;                   // 06:00
        Point from = new Point(-1, 0), to;      // X = half hour, Y = day
        bool paint;

        // same measures as in Xifez: days at 58, grid from 84 to 280, columns Mon..Sun from left
        static int Head { get { return Theme.S(28); } }
        static int GridH { get { return Theme.S(196); } }
        public static int Needed { get { return Head + GridH; } }
        int LabelW { get { return Theme.S(40); } }

        public WeekGrid()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        public static bool[] Day(int d, bool readOnly)
        {
            DateTime monday = DateTime.Today.AddDays(-(((int)DateTime.Today.DayOfWeek + 6) % 7));
            bool[] s = readOnly ? Zeiten.On(monday.AddDays(d)) : Zeiten.Week(d);
            return s ?? new bool[48];
        }

        RectangleF Area { get { return new RectangleF(LabelW, Head, Width - LabelW - Theme.S(10), GridH); } }
        float Col { get { return Area.Width / 7f; } }

        Point Slot(Point q)
        {
            RectangleF r = Area;
            int i = First + (int)Math.Floor((q.Y - r.Y) / r.Height * (48 - First)), d = (int)Math.Floor((q.X - r.X) / Col);
            return new Point(Math.Max(First, Math.Min(47, i)), Math.Max(0, Math.Min(6, d)));
        }

        bool Dragged(int d, int i)
        {
            return from.X >= 0 && d >= Math.Min(from.Y, to.Y) && d <= Math.Max(from.Y, to.Y) && i >= Math.Min(from.X, to.X) && i <= Math.Max(from.X, to.X);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (!ReadOnly && e.Button == MouseButtons.Left && Area.Contains(e.Location))
            {
                from = to = Slot(e.Location);
                paint = !Day(from.Y, false)[from.X];
                Capture = true;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Cursor = !ReadOnly && Area.Contains(e.Location) ? Cursors.Cross : Cursors.Default;
            if (from.X >= 0) { Point q = Slot(e.Location); if (q != to) { to = q; Invalidate(); } }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (from.X >= 0)
            {
                try
                {
                    for (int d = Math.Min(from.Y, to.Y); d <= Math.Max(from.Y, to.Y); d++)
                    {
                        bool[] s = Day(d, false);
                        for (int i = Math.Min(from.X, to.X); i <= Math.Max(from.X, to.X); i++) s[i] = paint;
                        Zeiten.SetWeek(d, s);
                    }
                }
                catch (Exception ex) { App.Log("times", ex); }
                from.X = -1;
                Capture = false;
                Invalidate();
            }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.P;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : p.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = Area;
            float c = r.Height / (48 - First), cw = Col;
            for (int h = 6; h <= 24; h += 3)
                TextRenderer.DrawText(g, h.ToString(), Theme.Small, new Rectangle(Theme.S(6), (int)(r.Y + (h * 2 - First) * c) - Theme.S(10), Theme.S(26), Theme.S(20)), p.Muted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            string[] names = L.T("times.days").Split(',');
            int today = ((int)DateTime.Today.DayOfWeek + 6) % 7;
            Color track = Theme.Mix(p.Bg, p.LedOff, 0.6f);
            for (int d = 0; d < 7; d++)
            {
                float x = r.X + d * cw;
                TextRenderer.DrawText(g, d < names.Length ? names[d] : "", d == today ? Theme.Bold : Theme.Normal,
                    new Rectangle((int)x, Theme.S(2), (int)cw, Theme.S(24)), d == today ? p.Text : p.Muted, Theme.Center);
                var col = new RectangleF(x + Theme.S(3), r.Y, cw - Theme.S(6), r.Height);
                using (GraphicsPath q = Theme.Round(col, Theme.S(5))) using (var b = new SolidBrush(track)) g.FillPath(b, q);
                bool[] s = Day(d, ReadOnly);
                for (int i = First; i < 48; i++)
                {
                    if (!(Dragged(d, i) ? paint : s[i])) continue;
                    int end = i;
                    while (end + 1 < 48 && (Dragged(d, end + 1) ? paint : s[end + 1])) end++;
                    using (GraphicsPath q = Theme.Round(new RectangleF(col.X, r.Y + (i - First) * c + 0.5f, col.Width, (end - i + 1) * c - 1), Theme.S(5)))
                    using (var b = new SolidBrush(Theme.Led)) g.FillPath(b, q);
                    i = end;
                }
            }
        }
    }

    // ==========================================================================
    // Type in times, like Xifez: from, until, days; below every time as a line, "−" removes it
    // ==========================================================================
    class TypeTimes : Control
    {
        public readonly TextBox From = new TextBox(), Till = new TextBox();
        readonly bool[] pick = { true, true, true, true, true, false, false };
        readonly List<KeyValuePair<Rectangle, Action>> spots = new List<KeyValuePair<Rectangle, Action>>();
        Point mouse = new Point(-1, -1);
        public Action<string> Say;

        public TypeTimes()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            foreach (TextBox t in new[] { From, Till })
            {
                t.BorderStyle = BorderStyle.None;
                t.Font = Theme.Normal;
                TextBox me = t;
                t.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (me == From) Till.Focus(); else AddTime(); } };
                Controls.Add(t);
            }
            From.HandleCreated += delegate { SendMessage(From.Handle, 0x1501, (IntPtr)1, L.T("type.from")); };
            Till.HandleCreated += delegate { SendMessage(Till.Handle, 0x1501, (IntPtr)1, L.T("type.till")); };
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

        protected override void OnMouseMove(MouseEventArgs e) { mouse = e.Location; Cursor = Hit(e.Location) != null ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { mouse = new Point(-1, -1); Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e) { Action a = Hit(e.Location); if (a != null) { a(); Invalidate(); } base.OnMouseClick(e); }

        Action Hit(Point q) { foreach (var s in spots) if (s.Key.Contains(q)) return s.Value; return null; }

        class Block { public int From, To; public List<int> Days = new List<int>(); }

        static List<Block> Blocks()
        {
            var list = new List<Block>();
            for (int d = 0; d < 7; d++)
            {
                bool[] s = WeekGrid.Day(d, false);
                for (int i = 0; i < 48; i++)
                {
                    if (!s[i]) continue;
                    int e = i;
                    while (e + 1 < 48 && s[e + 1]) e++;
                    Block b = list.Find(delegate(Block x) { return x.From == i * 30 && x.To == (e + 1) * 30; });
                    if (b == null) { b = new Block { From = i * 30, To = (e + 1) * 30 }; list.Add(b); }
                    b.Days.Add(d);
                    i = e;
                }
            }
            list.Sort(delegate(Block a, Block b) { return a.From != b.From ? a.From.CompareTo(b.From) : a.To.CompareTo(b.To); });
            return list;
        }

        static string DayRange(List<int> d)
        {
            string[] n = L.T("times.days").Split(',');
            var parts = new List<string>();
            for (int i = 0; i < d.Count; i++)
            {
                int j = i;
                while (j + 1 < d.Count && d[j + 1] == d[j] + 1) j++;
                parts.Add(j - i >= 2 ? n[d[i]] + "–" + n[d[j]] : j > i ? n[d[i]] + ", " + n[d[j]] : n[d[i]]);
                i = j;
            }
            return string.Join(", ", parts.ToArray());
        }

        static string Clock(int min) { return (min / 60).ToString("00") + ":" + (min % 60).ToString("00"); }

        static int Parse(string text)
        {
            Match t = Regex.Match((text ?? "").Trim(), @"^(\d{1,2})(?:[:.h ]?(\d{2}))?$");
            if (!t.Success) return -1;
            int h = int.Parse(t.Groups[1].Value), mi = t.Groups[2].Success ? int.Parse(t.Groups[2].Value) : 0;
            return h <= 24 && mi < 60 && h * 60 + mi <= 1440 ? h * 60 + mi : -1;
        }

        public void AddTime()
        {
            int a = Parse(From.Text), b = Parse(Till.Text);
            if (a < 0 || b < 0) { Say(L.T("type.bad")); return; }
            if (b <= a) { Say(L.T("type.order")); return; }
            if (Array.IndexOf(pick, true) < 0) { Say(L.T("type.day")); return; }
            for (int d = 0; d < 7; d++)
            {
                if (!pick[d]) continue;
                bool[] s = WeekGrid.Day(d, false);
                for (int i = a / 30; i <= (b + 29) / 30 - 1 && i < 48; i++) s[i] = true;   // every half hour it touches
                Zeiten.SetWeek(d, s);
            }
            From.Text = Till.Text = "";
            From.Focus();
            Invalidate();
        }

        void Remove(Block b)
        {
            foreach (int d in b.Days)
            {
                bool[] s = WeekGrid.Day(d, false);
                for (int i = b.From / 30; i < b.To / 30; i++) s[i] = false;
                Zeiten.SetWeek(d, s);
            }
        }

        void Field(Graphics g, TextBox t, Rectangle box)
        {
            Palette p = Theme.P;
            using (GraphicsPath q = Theme.Round(box, Theme.S(12))) using (var b = new SolidBrush(p.Face)) g.FillPath(b, q);
            if (t.BackColor != p.Face) t.BackColor = p.Face;
            if (t.ForeColor != p.Text) t.ForeColor = p.Text;
            int th = t.PreferredHeight;
            var tb = new Rectangle(box.X + Theme.S(10), box.Y + (box.Height - th) / 2, box.Width - Theme.S(20), th);
            if (t.Bounds != tb) t.Bounds = tb;
        }

        // same measures as Xifez (this control starts 10 below the head, 10 from the window edge)
        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.P;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : p.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            spots.Clear();
            int m = Theme.S(10), w = Width, top = 0;
            int fw = (w - 2 * m - Theme.S(30)) / 2;
            Field(g, From, new Rectangle(m - Theme.S(10), top, fw + Theme.S(10), Theme.S(36)));
            TextRenderer.DrawText(g, "–", Theme.Normal, new Rectangle(m + fw, top, Theme.S(30), Theme.S(36)), p.Muted, Theme.Center);
            Field(g, Till, new Rectangle(m + fw + Theme.S(30), top, fw + Theme.S(10), Theme.S(36)));
            string[] n = L.T("times.days").Split(',');
            float cw = (w - 2 * m + Theme.S(20)) / 7f;
            for (int d = 0; d < 7; d++)
            {
                int k = d;
                var r = new Rectangle((int)(m - Theme.S(10) + d * cw), top + Theme.S(46), (int)cw, Theme.S(34));
                spots.Add(new KeyValuePair<Rectangle, Action>(r, delegate { pick[k] = !pick[k]; }));
                float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, rad = Theme.S(14);
                bool h = r.Contains(mouse);
                using (var b = new SolidBrush(pick[d] ? Theme.Led : h ? p.FaceOn : p.Face)) g.FillEllipse(b, cx - rad, cy - rad, 2 * rad, 2 * rad);
                TextRenderer.DrawText(g, n[d], Theme.SmallBold, r, pick[d] ? (Theme.Neutral ? p.Bg : Color.White) : p.Text, Theme.Center);
            }
            int y = top + Theme.S(110);
            List<Block> all = Blocks();
            if (all.Count == 0) TextRenderer.DrawText(g, L.T("type.none"), Theme.Small, new Rectangle(m, y - Theme.S(12), w - 2 * m, Theme.S(24)), p.Muted, Theme.Left);
            foreach (Block b in all)
            {
                if (y > Height - Theme.S(16)) break;
                Block bb = b;
                var minus = new Rectangle(m - Theme.S(10), y - Theme.S(16), Theme.S(30), Theme.S(32));
                spots.Add(new KeyValuePair<Rectangle, Action>(minus, delegate { Remove(bb); }));
                TextRenderer.DrawText(g, "−", Theme.Title, minus, minus.Contains(mouse) ? p.Text : p.Muted, Theme.Center);
                TextRenderer.DrawText(g, Clock(b.From) + "–" + Clock(b.To), Theme.Normal, new Rectangle(m + Theme.S(18), y - Theme.S(16), Theme.S(110), Theme.S(32)), p.Text, Theme.Left);
                TextRenderer.DrawText(g, DayRange(b.Days), Theme.Small, new Rectangle(m + Theme.S(128), y - Theme.S(16), w - 2 * m - Theme.S(128), Theme.S(32)), p.Muted, Theme.Right);
                y += Theme.S(32);
            }
        }
    }

    // ==========================================================================
    // Xifez: "Fokus weckt Xifez" (switch in Etsik). Xifez has its own switch the other way round.
    // ==========================================================================
    static class Partner
    {
        public static bool On { get { return Settings.Get("xifez", "0") == "1"; } }

        public static void Focus(bool on)
        {
            if (!On || !File.Exists(Zeiten.XifezExe)) return;
            // off: only if Xifez runs (it goes back to its plan); never start it just for that
            if (!on && Process.GetProcessesByName("Xifez").Length == 0) return;
            try { Process.Start(new ProcessStartInfo(Zeiten.XifezExe, on ? "--wach" : "--frei") { UseShellExecute = false }); }
            catch (Exception ex) { App.Log("xifez", ex); }
        }
    }

    class NetworkPopup : Form
    {
        public bool Changed;
        readonly string key;
        readonly Dictionary<string, List<string>> rules;

        public NetworkPopup(string key, Rectangle below)
        {
            this.key = key;
            rules = Rules.Load();
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.P.ShadowDark;               // 1 px frame
            Padding = new Padding(1);
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };

            var panel = new Panel();
            panel.Dock = DockStyle.Fill;
            panel.BackColor = Theme.P.Face;
            panel.AutoScroll = true;
            panel.Padding = new Padding(Theme.S(8), Theme.S(6), Theme.S(8), Theme.S(6));
            Controls.Add(panel);

            var selected = rules[key];
            var all = Rules.KnownNetworks();
            foreach (string n in selected) if (!all.Contains(n)) all.Add(n);   // so it can still be removed
            all.Remove(Rules.Times);
            all.Insert(0, Rules.Times);                                        // "Meine Zeiten" immer zuoberst
            int rowH = Theme.S(28), w = below.Width;
            int y = Theme.S(6);

            foreach (string n in all)
            {
                var c = new CheckRow();
                c.Text = n == Rules.Times ? L.T("rules.times") : n;
                c.Checked = selected.Contains(n);
                c.SetBounds(Theme.S(8), y, w - Theme.S(18) - (all.Count > 7 ? SystemInformation.VerticalScrollBarWidth : 0), rowH);
                string name = n;
                c.Click += delegate
                {
                    var list = rules[this.key];
                    list.Remove(name);
                    if (c.Checked) list.Add(name);
                    list.Sort(StringComparer.CurrentCultureIgnoreCase);
                    Rules.Save(rules);
                    Changed = true;
                };
                panel.Controls.Add(c);
                y += rowH;
            }
            if (all.Count == 1)   // only "my times", no Wi-Fi known yet
            {
                var t = new TextLine();
                t.Wrap = true;
                t.LeftText = L.T("rules.none");
                t.SetBounds(Theme.S(10), y, w - Theme.S(22), t.NeededHeight(w - Theme.S(22)));
                panel.Controls.Add(t);
                y += t.Height;
            }
            int h = Math.Min(y + Theme.S(8), Theme.S(230)) + 2;
            Bounds = new Rectangle(below.X, below.Bottom - 1, w, h);
            Deactivate += delegate { Close(); };
        }
    }

    // ==========================================================================
    // Main window
    // ==========================================================================
    class MainForm : Form
    {
        readonly Panel header = new Panel();
        readonly Panel body = new Panel();
        readonly Row quit = new Row();
        readonly Row message = new Row();
        Dial dial;
        Caption focusLabel;
        Mini modeButton, colorButton, closeButton;
        readonly Stat statBattery = new Stat();
        readonly ToolTip tips = new ToolTip() { Active = false };   // no hover texts
        bool batteryShown;
        readonly Caption backLink = new Caption(true), versionLink = new Caption(true), headLink = new Caption(true);
        string view = "main";
        EventHandler messageClick = null;
        bool busy = false;
        readonly Dictionary<string, bool> tasks = new Dictionary<string, bool>();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        bool? lastMute = null;

        public MainForm()
        {
            Text = App.Name;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            DoubleBuffered = true;
            // exactly the taskbar size (24 x scale); otherwise Windows resizes it and it gets blurry
            try { Icon = new Icon(App.InDir("etsik.ico"), Theme.S(24), Theme.S(24)); }
            catch { try { Icon = Icon.ExtractAssociatedIcon(App.Exe); } catch { } }

            // same size and margins as Xifez
            ClientSize = new Size(Theme.S(300), Theme.S(380));
            // content 10 from the edge (row highlights), text and head 20 - exactly as in Xifez
            Padding = new Padding(Theme.S(10), Theme.S(16), Theme.S(10), Theme.S(16));
            PlaceWindow();
            Drag.Attach(this);

            // header: name, white/graphite, colour, numbers, close
            header.Dock = DockStyle.Top;
            header.Height = Theme.S(30);
            header.Paint += PaintHeader;
            Drag.Attach(header);
            modeButton = new Mini("mode", L.T("tip.mode"), tips);
            modeButton.Click += delegate { Theme.ToggleNeutral(); ApplyTheme(); Rebuild(); };
            colorButton = new Mini("color", L.T("tip.color"), tips);
            colorButton.Click += delegate { Theme.NextColor(); ApplyTheme(); Rebuild(); };
            closeButton = new Mini("close", L.T("tip.close"), tips);
            closeButton.Click += delegate { Close(); };
            statBattery.Click += delegate { ShowBattery(); };
            header.Controls.Add(modeButton);
            header.Controls.Add(colorButton);
            header.Controls.Add(statBattery);
            header.Controls.Add(closeButton);
            headLink.TextFont = Theme.SmallBold;
            headLink.Muted = true;
            headLink.Visible = false;
            headLink.Click += delegate { ShowMessage(null); ShowView("calendar"); };
            header.Controls.Add(headLink);
            backLink.TextFont = Theme.SmallBold;
            backLink.Muted = true;   // like Xifez: quiet, text colour on hover
            backLink.Left0 = true;
            backLink.Click += delegate { if (backAction != null) backAction(this, EventArgs.Empty); };
            versionLink.TextFont = Theme.Small;
            versionLink.Muted = true;
            versionLink.Text = "v" + App.Version;
            versionLink.Click += delegate { if (updateVersion != null && versionNote == null) InstallUpdate(); else CheckForUpdateNow(); };
            tips.SetToolTip(versionLink, L.T("tip.update"));
            header.Controls.Add(backLink);
            header.Controls.Add(versionLink);
            header.Resize += delegate { LayoutHeader(); };

            quit.Dock = DockStyle.Bottom;
            quit.Height = Theme.S(38);
            quit.Centered = true;
            quit.Filled = true;
            quit.Click += delegate { Close(); };

            message.Dock = DockStyle.Bottom;
            message.Filled = true;
            message.Visible = false;
            message.Click += delegate { if (messageClick != null) messageClick(this, EventArgs.Empty); };

            body.Dock = DockStyle.Fill;
            Drag.Attach(body);

            Controls.Add(body);
            Controls.Add(message);
            Controls.Add(header);
            body.BringToFront();

            // no keyboard shortcuts: everything by click, like Xifez
            FormClosing += delegate { SavePosition(); };
            Activated += delegate { if (view == "main") Rebuild(); CheckForUpdateInBackground(); };
            jobTimer.Tick += delegate { PollJob(); };
            doneTimer.Tick += delegate { doneTimer.Stop(); if (job != null && job.Finished) FinishJob(); };

            ReadTasks();
            ApplyTheme();
            Settings.Set("opened", (Settings.Int("opened", 0) + 1).ToString());
            ShowView("main");
            AttachRunningJob();

            timer.Interval = 1000;
            timer.Tick += delegate
            {
                // follows Ctrl+Alt+M / Wi-Fi rules while the window is open
                bool? m = Sound.Muted;
                if (m != lastMute) { lastMute = m; UpdateFocusRow(); }
                // colour chosen in Xifez
                if (Theme.TakeShared()) { ApplyTheme(); Rebuild(); }
            };
            timer.Start();

            CheckForUpdateInBackground();
        }

        // --- pictures of every page (automatic test) ----------------------------------
        public void Pictures(string dir)
        {
            Directory.CreateDirectory(dir);
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-5000, -5000);
            ShowInTaskbar = false;
            Show();
            Application.DoEvents();
            hogItems = new List<Hog>();   // examples, not from this PC
            foreach (string s in new[] { "SWSetup|driver|3.4", "Ferienvideo.mp4|file|1.9", "Vivaldi|rest|1.3", "OneNote|backup|1.3", "Setup.exe|installer|0.4" })
            {
                string[] p = s.Split('|');
                hogItems.Add(new Hog { Name = p[0], Kind = p[1], Size = (long)(double.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture) * 1073741824), Place = p[0], Paths = new[] { p[0] } });
            }
            hog = hogItems[2];
            foreach (string look in new[] { "salbei", "graphit", "weiss" })
            {
                Theme.Use(look);
                ApplyTheme();
                foreach (string v in new[] { "main", "settings", "rules", "times", "type", "calendar", "auto", "hogs", "hog", "nach-aufraeumen" })
                {
                    hogsUntil = v == "nach-aufraeumen" ? DateTime.UtcNow.AddMinutes(1) : DateTime.MinValue;
                    ShowView(v == "nach-aufraeumen" ? "main" : v);
                    Application.DoEvents();
                    using (var b = new Bitmap(Width, Height))
                    {
                        DrawToBitmap(b, new Rectangle(0, 0, Width, Height));
                        b.Save(Path.Combine(dir, look + "-" + v + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
            }
            Close();
        }

        // --- position ------------------------------------------------------------
        void PlaceWindow()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            var pos = new Point(wa.Right - Width - Theme.S(12), wa.Bottom - Height - Theme.S(12));
            try
            {
                string[] xy = Settings.Get("window", "").Split(';');
                if (xy.Length == 2)
                {
                    var saved = new Point(int.Parse(xy[0]), int.Parse(xy[1]));
                    foreach (Screen s in Screen.AllScreens)
                        if (s.WorkingArea.Contains(new Rectangle(saved, new Size(Theme.S(120), Theme.S(80))))) { pos = saved; break; }
                }
            }
            catch { }
            Location = pos;
        }

        void SavePosition()
        {
            Settings.Set("window", Left + ";" + Top);
        }

        // --- painting --------------------------------------------------------------
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        bool roundCorners;

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int pref = 2; roundCorners = DwmSetWindowAttribute(Handle, 33, ref pref, 4) == 0; }   // Windows 11: rounded
            catch { roundCorners = false; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.P.Bg);
            if (!roundCorners)
                using (var pen = new Pen(Theme.P.ShadowDark)) e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        void PaintHeader(object sender, PaintEventArgs e)
        {
            Palette p = Theme.P;
            e.Graphics.Clear(p.Bg);
            if (view != "main") return;
            TextRenderer.DrawText(e.Graphics, "loaleo", Theme.Bold, new Rectangle(HeadInset, 0, header.Width, header.Height), p.Text, Theme.Left | TextFormatFlags.NoPadding);
        }

        // main: name, switches, numbers; other pages: "‹ title" (back) and close
        void UpdateHeaderMode()
        {
            bool main = view == "main";
            modeButton.Visible = colorButton.Visible = main;
            // like Xifez: only the version up there, plus the battery (a click opens its history)
            statBattery.Visible = main && batteryShown;
            backLink.Visible = !main;
            backLink.Text = "\u2039  " + (pageTitle ?? "");
            versionLink.Visible = main || versionNote != null;   // version on the main screen; short messages everywhere
            // times: the calendar top right, like Xifez
            headLink.Visible = view == "times" && versionNote == null;
            headLink.Text = Zeiten.Calendar != null ? CalendarName() : L.T("times.calendar");
            UpdateVersionLink();
            LayoutHeader();
            header.Invalidate();
        }

        // top right: "v6.5" muted; a newer version: "6.6 installieren" in the accent; answers appear in place
        string versionNote;
        readonly System.Windows.Forms.Timer versionTimer = new System.Windows.Forms.Timer();
        void UpdateVersionLink()
        {
            versionLink.Visible = view == "main" || versionNote != null;
            headLink.Visible = view == "times" && versionNote == null;
            bool news = updateVersion != null && versionNote == null;
            versionLink.Text = versionNote ?? (news ? L.F("update.head", updateVersion) : "v" + App.Version);
            versionLink.Accent = news;
            versionLink.TextFont = news ? Theme.SmallBold : Theme.Small;
            LayoutHeader();
            versionLink.Invalidate();
        }
        void VersionNote(string text, int seconds)
        {
            versionNote = text;
            versionTimer.Stop();
            if (seconds > 0)
            {
                versionTimer.Interval = seconds * 1000;
                versionTimer.Tick -= VersionNoteDone; versionTimer.Tick += VersionNoteDone;
                versionTimer.Start();
            }
            UpdateVersionLink();
        }
        void VersionNoteDone(object s, EventArgs e) { versionTimer.Stop(); versionNote = null; UpdateVersionLink(); }

        static int HeadInset { get { return Theme.S(10); } }   // head text 20 from the window edge

        void LayoutHeader()
        {
            int h = header.Height, b = Theme.S(26), hx = HeadInset;
            int bw = TextRenderer.MeasureText(backLink.Text ?? "", Theme.SmallBold).Width + Theme.S(10);
            backLink.SetBounds(hx - Theme.S(2), 0, bw, h);
            int vw = TextRenderer.MeasureText(versionLink.Text, versionLink.TextFont).Width + Theme.S(8);
            int left = backLink.Visible ? backLink.Right + Theme.S(8) : hx + Theme.S(90);   // never over the title or the switches
            vw = Math.Min(vw, header.Width - hx - b - left);
            versionLink.SetBounds(header.Width - hx - b - vw, 0, vw, h);
            int kw = TextRenderer.MeasureText(headLink.Text ?? "", Theme.SmallBold).Width + Theme.S(8);
            headLink.SetBounds(header.Width - hx - b - kw, 0, kw, h);
            int x = hx + TextRenderer.MeasureText("loaleo", Theme.Bold, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(4);
            modeButton.SetBounds(x, (h - b) / 2, b, b);
            colorButton.SetBounds(x + b, (h - b) / 2, b, b);
            closeButton.SetBounds(header.Width - hx - b + Theme.S(6), (h - b) / 2, b, b);
            int bwid = statBattery.Needed();
            statBattery.SetBounds(header.Width - hx - b - vw - Theme.S(8) - bwid, 0, bwid, h);
        }

        // the battery in the header (laptops only)
        void UpdateStats()
        {
            batteryShown = false;
            try
            {
                if (Battery.Present)
                {
                    statBattery.Number = Math.Round(SystemInformation.PowerStatus.BatteryLifePercent * 100).ToString();
                    statBattery.Unit = "%";
                    batteryShown = true;
                }
            }
            catch (Exception ex) { App.Log("battery-stat", ex); }
            statBattery.Visible = batteryShown && view == "main";
            LayoutHeader();
            foreach (Control c in header.Controls) c.Invalidate();
        }

        void ApplyTheme()
        {
            BackColor = Theme.P.Bg;
            header.BackColor = body.BackColor = Theme.P.Bg;
            LayoutHeader();
            Invalidate(true);
        }

        void ToggleTheme()
        {
            Theme.ToggleNeutral();
            ApplyTheme();
            Rebuild();
        }

        // --- message line ------------------------------------------------------------
        void ShowMessage(string text, EventHandler onClick)
        {
            messageClick = onClick;
            message.Visible = false;
            // like Xifez: a short word top right next to the close button, then the version again
            if (text == null)
            {
                bool update = versionNote == L.T("msg.update.checking") || versionNote == L.T("msg.update.loading");
                if (versionNote != null && !update) VersionNote(null, 0);
                return;
            }
            VersionNote(text, text.EndsWith("\u2026") ? 0 : 4);
            return;
#pragma warning disable 162
            message.Title = text;
            message.RightText = onClick != null ? L.T("msg.open") : null;
            message.Cursor = onClick != null ? Cursors.Hand : Cursors.Default;
            int avail = message.Width - Theme.S(40) - (onClick != null ? TextRenderer.MeasureText(L.T("msg.open"), Theme.Small).Width + Theme.S(12) : 0);
            message.Height = TextRenderer.MeasureText(text, Theme.Normal).Width > avail ? Theme.S(50) : Theme.S(38);
            message.Visible = true;
            message.Invalidate();
#pragma warning restore 162
        }

        void ShowMessage(string text) { ShowMessage(text, null); }

        // --- views -----------------------------------------------------------------------
        int y;
        string pageTitle;
        EventHandler backAction;

        T Add<T>(T c, int height, int gapAfter) where T : Control
        {
            c.SetBounds(0, y, body.ClientSize.Width, height);
            body.Controls.Add(c);
            y += height + gapAfter;
            return c;
        }

        Row AddRow(string title, string sub, string right, EventHandler click)
        {
            var r = new Row();
            r.Title = title; r.Sub = sub; r.RightText = right;
            r.Click += click;
            if (title == L.T("back")) { backAction = click; return r; }   // shown as "‹ title" in the header
            return Add(r, Theme.S(sub != null ? 52 : 40), Theme.S(4));
        }

        void AddCaption(string text)
        {
            if (view != "main" && pageTitle == null) { pageTitle = text; return; }
            y += Theme.S(8);
            var t = new TextLine();
            t.Caption = true;
            t.LeftText = text;
            Add(t, t.NeededHeight(body.ClientSize.Width), Theme.S(6));
        }

        void AddLine(string left, string right, int gapAfter)
        {
            var t = new TextLine();
            t.LeftText = left;
            t.RightText = right;
            Add(t, t.NeededHeight(body.ClientSize.Width), gapAfter);
        }

        void AddNote(string text, int gapAfter)
        {
            var t = new TextLine();
            t.Wrap = true;
            t.LeftText = text;
            Add(t, t.NeededHeight(body.ClientSize.Width), gapAfter);
        }

        void ShowView(string name)
        {
            view = name;
            Rebuild();
        }

        void Rebuild()
        {
            body.SuspendLayout();
            while (body.Controls.Count > 0) body.Controls[0].Dispose();
            y = Theme.S(10);
            dial = null;
            pageTitle = null;
            backAction = null;
            switch (view)
            {
                case "settings": BuildSettings(); break;
                case "auto": BuildAutomation(); break;
                case "rules": BuildRules(); break;
                case "times": BuildTimes(); break;
                case "calendar": BuildCalendar(); break;
                case "type": BuildType(); break;
                case "winget": BuildWinget(); break;
                case "battery": BuildBattery(); break;
                case "startup": BuildStartup(); break;
                case "hogs": BuildHogs(); break;
                case "hog": BuildHog(); break;
                case "job": BuildJob(); break;
                default: BuildMain(); break;
            }
            body.ResumeLayout();
            UpdateHeaderMode();
            // the focused row may have been removed -> keep the keyboard on the window
            if (ContainsFocus || Form.ActiveForm == this) { ActiveControl = null; Focus(); }
        }

        void BuildMain()
        {
            float used = 0;
            double freeGb = 0;
            try
            {
                var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
                freeGb = d.AvailableFreeSpace / 1073741824.0;
                used = 1f - (float)d.AvailableFreeSpace / d.TotalSize;
            }
            catch { }
            UpdateStats();

            int w = body.ClientSize.Width;
            y = Theme.S(10);
            dial = new Dial();
            dial.Click += delegate { ToggleFocus(); };
            Add(dial, Theme.S(214), -Theme.S(2));

            focusLabel = new Caption(false);
            focusLabel.TextFont = Theme.Title;
            Add(focusLabel, Theme.S(26), -Theme.S(4));

            // quiet hint: restart / C: almost full / days without restart
            bool toCleanup;
            string hint = Hints.Current(freeGb, used, out toCleanup);
            var sub = new Caption(false);
            sub.Muted = true;
            sub.TextFont = Theme.Small;
            sub.Text = hint ?? (Hotkey.Installed ? L.T("focus.key") : "");

            Add(sub, Theme.S(26), 0);

            lastMute = Sound.Muted;
            UpdateFocusRow();
            cancelPill = null;
            if (MainJobActive)
            {
                sub.Text = "";
                UpdateMainJob();
                if (job.Kind == "cleanup" && !job.Finished && !job.Cancelling && job.AnswerPath != null)
                {
                    cancelPill = new Pill();
                    cancelPill.Text = L.T("job.cancel");
                    cancelPill.Click += delegate { job.Cancel(); focusLabel.Text = L.T("job.cancelling"); cancelPill.Enabled = false; };
                    int pw = TextRenderer.MeasureText(cancelPill.Text, Theme.Bold).Width + Theme.S(48), ph = Theme.S(38);
                    cancelPill.SetBounds((w - pw) / 2, body.ClientSize.Height - ph, pw, ph);
                    cancelPill.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
                    body.Controls.Add(cancelPill);
                }
                doneLaidOut = job.Finished;
                if (cancelPill != null || !job.Finished) return;   // nothing else while it runs
            }

            // three quiet links at the bottom
            bool hogs = DateTime.UtcNow < hogsUntil && runQueue.Count == 0;   // just cleaned up: what else takes room?
            string[] names = { L.T("link.check"), L.T(hogs ? "link.hogs" : "link.cleanup"), L.T("link.more") };
            EventHandler[] acts = {
                delegate { StartCheck(); },
                delegate { if (hogs) ShowHogs(); else StartCleanup(); },
                delegate { ShowMessage(null); ShowView("settings"); } };
            // three equal columns across the window, like Xifez
            int col = (ClientSize.Width - Theme.S(30)) / 3, h = Theme.S(30), top = body.ClientSize.Height - h;
            var widths = new int[3];
            for (int n = 0; n < 3; n++) widths[n] = TextRenderer.MeasureText(names[n], Theme.Bold).Width + Theme.S(8);
            for (int n = 0; n < 3; n++)
            {
                var l = new Caption(true);
                l.Muted = true;
                l.TextFont = Theme.Bold;
                l.Text = names[n];
                l.Click += acts[n];
                l.Accent = hogs && n == 1;
                int mid = Theme.S(15) + col / 2 + n * col - Padding.Left;
                l.SetBounds(mid - widths[n] / 2, top, widths[n], h);
                l.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
                body.Controls.Add(l);
            }
        }

        void UpdateFocusRow()
        {
            if (dial == null || dial.IsDisposed) return;
            bool? m = Sound.Muted;
            dial.Available = m != null;
            dial.On = m == true;
            dial.Invalidate();
            if (MainJobActive) return;   // the label shows the job
            focusLabel.Text = m == null ? L.T("focus.nodevice") : m == true ? L.T("main.on") : L.T("main.off");
        }

        void BuildSettings()
        {
            AddCaption(L.T("caption.settings"));
            var hk = AddRow(L.T("set.hotkey"), null, null, delegate { ToggleHotkey(); });
            hk.Seg = Hotkey.Installed ? 1 : 0;
            int n = Rules.ActiveCount();
            AddRow(L.T("set.rules"), null, n > 0 ? L.F("set.rules.active", n) : L.T("set.off"),
                delegate { ShowMessage(null); ShowView("rules"); });
            AddRow(L.T("set.times"), null, Zeiten.Calendar != null ? CalendarName() : Zeiten.HasWeek ? null : L.T("set.off"),
                delegate { ShowMessage(null); ShowView("times"); });
            AddRow(L.T("set.auto"), null, null, delegate { ShowMessage(null); ShowView("auto"); });
            AddRow(L.T("set.lang"), null, L.Code == "en" ? "English" : "Deutsch", delegate { ToggleLanguage(); });
            if (File.Exists(Zeiten.XifezExe))
            {
                Row x = null;
                x = AddRow(L.T("set.xifez"), null, null, delegate { Settings.Set("xifez", Partner.On ? "0" : "1"); x.Seg = Partner.On ? 1 : 0; x.Invalidate(); });
                x.Seg = Partner.On ? 1 : 0;
            }
            else if (Settings.Int("opened", 0) <= 5)
            {
                // the first few times only: a quiet hint at the other app
                var ad = new Row();
                ad.Plain = true;
                ad.Title = L.T("set.xifez.ad");
                ad.Click += delegate { try { Process.Start(new ProcessStartInfo("https://github.com/loaxleo/Xifez#readme") { UseShellExecute = true }); } catch { } };
                y += Theme.S(10);
                Add(ad, Theme.S(26), 0);
            }
            y += Theme.S(6);
            AddRow(L.T("back"), null, null, delegate { ShowMessage(null); ShowView("main"); });
        }

        void BuildAutomation()
        {
            AddCaption(L.T("caption.auto"));
            var c = AddRow(L.T("auto.reminder"), null, null, delegate { ToggleAdminTask(App.CleanupTask, "cleanup", "auto.reminder"); });
            c.Seg = tasks[App.CleanupTask] ? 1 : 0;
            c.Enabled = !busy;
            var u = AddRow(L.T("auto.silent"), null, null, delegate { ToggleSilentUpdates(); });
            u.Seg = tasks[App.UpdateTask] ? 1 : 0;
            u.Enabled = !busy;
            AddRow(L.T("auto.github"), null, L.T("upd.mode." + Updater.Mode), delegate { CycleUpdateMode(); });
            AddRow(L.T("back"), null, null, delegate { ShowMessage(null); ShowView("settings"); });
        }

        List<StartupItem> startupItems = new List<StartupItem>();
        int startupPage;
        const int StartupPerPage = 4;

        void ShowStartup()
        {
            ShowMessage(null);
            startupItems = Startup.List(true);
            startupPage = 0;
            ShowView("startup");
        }

        int StartupPages { get { return Math.Max(1, (startupItems.Count + StartupPerPage - 1) / StartupPerPage); } }

        void BuildStartup()
        {
            int pages = StartupPages;
            if (startupPage >= pages) startupPage = pages - 1;
            AddCaption(L.T("caption.startup"));
            if (startupItems.Count == 0) AddNote(L.T("startup.none"), Theme.S(10));
            else y += Theme.S(4);

            int first = startupPage * StartupPerPage;
            for (int i = first; i < Math.Min(startupItems.Count, first + StartupPerPage); i++)
            {
                StartupItem it = startupItems[i];
                var r = AddRow(it.Display, it.System ? L.T("startup.all") : null, null, delegate { ToggleStartup(it); });
                r.Seg = it.Enabled ? 1 : 0;
                r.Enabled = !busy;
            }
            if (pages > 1)
                AddRow(L.T("startup.more"), null, L.F("startup.page", startupPage + 1, pages), delegate { NextStartupPage(1); });
            AddRow(L.T("back"), null, null, delegate { ShowMessage(null); ShowView("main"); });
        }

        void NextStartupPage(int step)
        {
            int pages = StartupPages;
            startupPage = ((startupPage + step) % pages + pages) % pages;
            Rebuild();
        }

        void ToggleStartupKey(int n)
        {
            int i = startupPage * StartupPerPage + n - 1;
            if (n >= 1 && n <= StartupPerPage && i < startupItems.Count) ToggleStartup(startupItems[i]);
        }

        void ToggleStartup(StartupItem it)
        {
            if (busy) return;
            bool on = !it.Enabled;
            if (!it.System)
            {
                try
                {
                    Startup.SetEnabled(it.Location, it.Name, on);
                    it.Enabled = Startup.IsEnabledNow(it.Location, it.Name);
                    ShowMessage(null);
                }
                catch (Exception ex) { App.Log("startup-set", ex); ShowMessage(L.T("msg.failed")); }
                Rebuild();
                return;
            }
            // all users: change it in a second copy of this app with admin rights (UAC prompt)
            busy = true;
            ShowMessage(L.T("msg.admin"));
            Rebuild();
            var t = new Thread(delegate()
            {
                string result;
                try
                {
                    var psi = new ProcessStartInfo(App.Exe, "--startup-set " + it.Location + " \"" + it.Name.Replace("\"", "") + "\" " + (on ? "on" : "off"));
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    Process p = Process.Start(psi);
                    p.WaitForExit();
                    it.Enabled = Startup.IsEnabledNow(it.Location, it.Name);
                    result = it.Enabled == on ? null : L.T("msg.failed");
                }
                catch (Win32Exception) { result = L.T("msg.declined"); }
                catch (Exception ex) { App.Log("startup-admin", ex); result = L.T("msg.failed"); }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busy = false;
                        ShowMessage(result);
                        Rebuild();
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        // --- space hogs -------------------------------------------------------------------
        List<Hog> hogItems;              // null = still searching
        Hog hog;
        int hogPage, hogScan;
        DateTime hogsUntil;              // after a cleanup the middle link leads here for a while
        bool hogBusy;

        int HogPages { get { return Math.Max(1, ((hogItems == null ? 0 : hogItems.Count) + StartupPerPage - 1) / StartupPerPage); } }
        static string Gb(long size) { return L.F("hog.gb", Math.Max(0.1, size / 1073741824.0).ToString("0.0")); }

        void ShowHogs()
        {
            if (job != null)
            {
                if (!job.Finished) return;
                job = null; jobTimer.Stop(); doneTimer.Stop(); runQueue.Clear();   // the summary is over
            }
            ShowMessage(null);
            hogItems = null;
            hogPage = 0;
            int id = ++hogScan;
            ShowView("hogs");
            var t = new Thread(delegate()
            {
                var found = new List<Hog>();
                try { found = Hogs.Scan(delegate { return hogScan != id; }); }
                catch (Exception ex) { App.Log("hogs", ex); }
                try { BeginInvoke((MethodInvoker)delegate { if (hogScan == id) { hogItems = found; if (view == "hogs") Rebuild(); } }); }
                catch { }
            });
            t.IsBackground = true;
            t.Priority = ThreadPriority.BelowNormal;
            t.Start();
        }

        void LeaveHogs()
        {
            hogScan++;   // stops a search that still runs
            ShowMessage(null);
            ShowView("main");
        }

        void BuildHogs()
        {
            AddCaption(L.T("caption.hogs"));
            AddRow(L.T("back"), null, null, delegate { LeaveHogs(); });
            if (hogItems == null || hogItems.Count == 0)
            {
                y = Theme.S(78);
                var num = new Caption(false);
                num.TextFont = Theme.Big;
                num.Text = hogItems == null ? "" : "0";
                Add(num, TextRenderer.MeasureText("0", Theme.Big).Height, 0);
                var sub = new Caption(false);
                sub.Muted = true;
                sub.Text = L.T(hogItems == null ? "hog.searching" : "link.hogs");
                Add(sub, Theme.S(20), 0);
                return;
            }
            if (hogPage >= HogPages) hogPage = HogPages - 1;
            y += Theme.S(4);
            int first = hogPage * StartupPerPage;
            for (int i = first; i < Math.Min(hogItems.Count, first + StartupPerPage); i++)
            {
                Hog h = hogItems[i];
                AddRow(h.Name, L.T("hog.kind." + h.Kind), Gb(h.Size), delegate { OpenHog(h); });
            }
            if (HogPages > 1) AddRow(L.T("hog.more"), null, L.F("startup.page", hogPage + 1, HogPages), delegate { NextHogPage(1); });
        }

        void NextHogPage(int step)
        {
            hogPage = ((hogPage + step) % HogPages + HogPages) % HogPages;
            Rebuild();
        }

        void OpenHog(Hog h)
        {
            if (hogBusy) return;
            hog = h;
            ShowMessage(null);
            ShowView("hog");
        }

        void BuildHog()
        {
            AddCaption(L.T("caption.hogs"));
            AddRow(L.T("back"), null, null, delegate { ShowMessage(null); ShowView("hogs"); });
            y = Theme.S(46);
            var num = new Caption(false);
            num.TextFont = Theme.Big;
            num.Text = Gb(hog.Size);
            Add(num, TextRenderer.MeasureText("0", Theme.Big).Height, Theme.S(2));
            var name = new Caption(false);
            name.TextFont = Theme.Title;
            name.Text = hog.Name;
            Add(name, Theme.S(24), Theme.S(14));
            AddHint(L.T("hog.text." + hog.Kind), Theme.S(8), Theme.Normal, false);
            var place = new Caption(false);
            place.Muted = true;
            place.TextFont = Theme.Small;
            place.Text = hog.Place;
            Add(place, Theme.S(20), 0);

            // two equal halves at the bottom; what is not recognised can only be opened
            int w = body.ClientSize.Width, h = Theme.S(40), gap = Theme.S(10), top = body.ClientSize.Height - h;
            int half = hog.CanBin ? (w - gap) / 2 : w;
            Hog it = hog;
            var open = new Pill();
            open.Text = L.T("hog.open");
            open.Click += delegate { Hogs.Open(it); };
            open.SetBounds(0, top, half, h);
            open.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            body.Controls.Add(open);
            if (!hog.CanBin) return;
            var bin = new Pill();
            bin.Text = L.T("hog.bin");
            bin.Primary = true;
            bin.Enabled = !hogBusy;
            bin.Click += delegate { BinHog(it); };
            bin.SetBounds(half + gap, top, half, h);
            bin.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            body.Controls.Add(bin);
        }

        void BinHog(Hog h)
        {
            if (hogBusy) return;
            hogBusy = true;
            Rebuild();
            IntPtr owner = Handle;
            var t = new Thread(delegate()
            {
                string result;
                try { result = Hogs.ToBin(h, owner); }
                catch (Exception ex) { App.Log("hogs-bin", ex); result = "msg.failed"; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        hogBusy = false;
                        if (result == null && hogItems != null) hogItems.Remove(h);
                        if (view == "hog" && result == null) ShowView("hogs");
                        else if (view == "hog") Rebuild();
                        ShowMessage(result == null ? L.T("hog.binned") : result == "" ? null : L.T(result));
                    });
                }
                catch { }
            });
            t.SetApartmentState(ApartmentState.STA);   // the Windows shell needs it
            t.IsBackground = true;
            t.Start();
        }

        bool batteryLoading;

        void ShowBattery()
        {
            ShowMessage(null);
            Battery.Load();
            if (!Battery.CheckedToday && !batteryLoading)
            {
                batteryLoading = true;
                var t = new Thread(delegate()
                {
                    Battery.Refresh();
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            batteryLoading = false;
                            if (view == "battery") Rebuild();
                        });
                    }
                    catch { }
                });
                t.IsBackground = true;
                t.Start();
            }
            ShowView("battery");
        }

        void BuildBattery()
        {
            var nf = System.Globalization.CultureInfo.CurrentCulture;
            AddCaption(L.T("caption.battery"));
            AddLine(L.T("bat.charge"), Battery.Present ? Battery.ChargeText() : L.T("bat.unknown"), Theme.S(8));
            string health = L.T(batteryLoading ? "bat.reading" : "bat.unknown");
            if (Battery.Design > 0)
                health = L.F("bat.health.val", Math.Round(Battery.Full / Battery.Design * 100),
                             (Battery.Full / 1000).ToString("0.0", nf), (Battery.Design / 1000).ToString("0.0", nf));
            AddLine(L.T("bat.health"), health, Theme.S(8));
            AddLine(L.T("bat.cycles"), Battery.Cycles > 0 ? Battery.Cycles.ToString() : L.T(batteryLoading ? "bat.reading" : "bat.unknown"), Theme.S(18));

            AddNote(L.T("caption.bathistory"), Theme.S(6));   // only head titles are in capitals
            var chart = new HistoryChart();
            FillChart(chart);
            if (chart.Values.Count >= 2)
            {
                Add(chart, Theme.S(92), Theme.S(8));
                chart.SetBounds(Theme.S(10), chart.Top, body.ClientSize.Width - Theme.S(20), chart.Height);
            }
            else AddNote(L.T(batteryLoading ? "bat.loading" : "bat.nohistory"), Theme.S(14));

            var r = AddRow(L.T("bat.report"), null, null, delegate { OpenBatteryReport(); });
            r.Enabled = !busy;
            AddRow(L.T("back"), null, null, delegate { ShowMessage(null); ShowView("main"); });
        }

        // one bar per month (last 12); while the history is short, one bar per entry
        static void FillChart(HistoryChart chart)
        {
            var h = Battery.History;
            var culture = new System.Globalization.CultureInfo(L.Code == "en" ? "en-GB" : "de-CH");
            var months = new List<BatteryPoint>();
            foreach (BatteryPoint bp in h)
            {
                if (months.Count > 0 && months[months.Count - 1].Date.Year == bp.Date.Year && months[months.Count - 1].Date.Month == bp.Date.Month)
                    months[months.Count - 1] = bp;
                else months.Add(bp);
            }
            bool byMonth = months.Count >= 3;
            var src = byMonth ? months : h;
            int start = Math.Max(0, src.Count - 12);
            for (int i = start; i < src.Count; i++)
            {
                chart.Values.Add(src[i].Health);
                chart.Labels.Add(src[i].Date.ToString(byMonth ? "MMM yy" : "d. MMM", culture));
            }
        }

        void OpenBatteryReport()
        {
            if (busy) return;
            busy = true;
            ShowMessage(L.T("msg.bat.report"));
            Rebuild();
            var t = new Thread(delegate()
            {
                bool ok = false;
                try { ok = Battery.OpenReport(); } catch (Exception ex) { App.Log("battery-html", ex); }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busy = false;
                        ShowMessage(ok ? null : L.T("msg.failed"));
                        if (view == "battery") Rebuild();
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        void BuildWinget()
        {
            AddCaption(L.T("winget.caption"));
            AddHint(L.T("winget.why"), Theme.S(14));
            AddPills(new[] { L.T("winget.install"), L.T("winget.later") },
                     new EventHandler[] { delegate { InstallWinget(); }, delegate { ShowMessage(null); ShowView("auto"); } }, 0);
            AddRow(L.T("back"), null, null, delegate { ShowMessage(null); ShowView("auto"); });
        }

        void BuildRules()
        {
            AddCaption(L.T("caption.rules"));
            var rules = Rules.Load();
            foreach (string key in Rules.Keys)
            {
                string k = key;
                var list = rules[k];
                Row r = null;
                r = AddRow(L.T("rule." + k), list.Count > 0 ? Rules.Show(list) : null,
                    L.T("rules.choose"), delegate { OpenNetworks(k, r); });
            }
            y += Theme.S(6);
            AddRow(L.T("back"), null, null, delegate { ShowView("settings"); });
        }

        // --- times (shared with Xifez, see Zeiten.cs) ------------------------------------------
        static string CalendarName()
        {
            string n = Zeiten.CalendarName;
            return n == "Kalender" ? L.T("times.calendar") : L.F("cal.name", n);
        }

        void BuildTimes()
        {
            AddCaption(L.T("caption.times"));
            Zeiten.RefreshSoon();
            bool linked = Zeiten.Calendar != null;
            var grid = new WeekGrid();
            grid.ReadOnly = linked;
            Add(grid, WeekGrid.Needed, Theme.S(4));
            var note = new Caption(false);
            note.Muted = true;
            note.TextFont = Theme.Small;
            note.Text = linked ? L.F("times.from", CalendarName()) : L.T("times.drag");
            Add(note, Theme.S(24), 0);
            // calendar: top right in the head (like Xifez); below: type in, reset
            if (!linked)
                BottomLinks(new[] { L.T("times.type"), L.T("times.reset") }, new EventHandler[] {
                    delegate { ShowMessage(null); ShowView("type"); },
                    delegate { for (int i = 0; i < 7; i++) { var s = new bool[48]; if (i < 5) for (int k = 16; k < 34; k++) s[k] = k < 24 || k >= 26; Zeiten.SetWeek(i, s); } Rebuild(); } });
            AddRow(L.T("back"), null, null, delegate { ShowMessage(null); ShowView("settings"); });
        }

        // links at the bottom, in equal columns like the main screen (and like Xifez)
        void BottomLinks(string[] names, EventHandler[] acts)
        {
            int n = names.Length, col = (ClientSize.Width - Theme.S(30)) / 3, h = Theme.S(30), top = body.ClientSize.Height - h;
            int start = Theme.S(15) + (3 - n) * col / 2;
            for (int i = 0; i < n; i++)
            {
                var l = new Caption(true);
                l.Muted = true;
                l.TextFont = Theme.Bold;
                l.Text = names[i];
                l.Click += acts[i];
                int lw = TextRenderer.MeasureText(names[i], Theme.Bold).Width + Theme.S(8);
                int mid = start + col / 2 + i * col - Padding.Left;
                l.SetBounds(mid - lw / 2, top, lw, h);
                l.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
                body.Controls.Add(l);
            }
        }

        // the main action at the bottom, in the accent - like "Link einfügen" in Xifez
        void BottomPills(string[] names, EventHandler[] acts, int primary)
        {
            int w = body.ClientSize.Width, h = Theme.S(40), each = (w - Theme.S(20)) / names.Length;
            for (int i = 0; i < names.Length; i++)
            {
                var pl = new Pill();
                pl.Text = names[i];
                pl.Primary = i == primary;
                pl.Click += acts[i];
                pl.SetBounds(Theme.S(10) + i * each, body.ClientSize.Height - h, each, h);
                pl.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
                body.Controls.Add(pl);
            }
        }

        void BuildType()
        {
            AddCaption(L.T("caption.type"));
            var t = new TypeTimes();
            t.Say = delegate(string m) { ShowMessage(m); };
            Add(t, body.ClientSize.Height - Theme.S(10) - Theme.S(50), 0);
            BottomPills(new[] { L.T("type.add") }, new EventHandler[] { delegate { t.AddTime(); } }, 0);
            AddRow(L.T("back"), null, null, delegate { ShowMessage(null); ShowView("times"); });
        }

        void BuildCalendar()
        {
            AddCaption(L.T("caption.calendar"));
            if (Zeiten.Calendar != null)
            {
                DateTime? f = Zeiten.Fetched;
                string when = f == null ? L.T("cal.never") : L.F("cal.fetched", f.Value.Date == DateTime.Today ? L.F("cal.today", f.Value.ToString("HH:mm")) : f.Value.ToString("dd.MM. HH:mm"));
                AddLine(L.F("cal.linked", CalendarName()), null, Theme.S(2));
                AddNote(when + " · " + L.T("cal.auto"), Theme.S(10));
                BottomPills(new[] { L.T("cal.refresh"), L.T("cal.unlink") },
                         new EventHandler[] { delegate { Connect(Zeiten.Calendar); }, delegate { Zeiten.Disconnect(); ShowView("times"); } }, -1);
            }
            else
            {
                AddNote(L.T("cal.intro"), Theme.S(8));
                foreach (string k in new[] { "cal.google", "cal.apple", "cal.outlook", "cal.own" })
                {
                    var t = new TextLine();
                    t.Wrap = true;
                    t.Muted = true;
                    t.LeftText = L.T(k);
                    Add(t, t.NeededHeight(body.ClientSize.Width), Theme.S(4));
                }
                // the main action at the bottom in the accent, like Xifez; above it, small and grey: a table
                BottomPills(new[] { L.T("cal.paste") }, new EventHandler[] { delegate
                {
                    string text = null;
                    try { text = Clipboard.GetText(); } catch { }
                    Connect(text);
                } }, 0);
                var table = new Row();
                table.Plain = true;
                table.Title = L.T("cal.table");
                table.Click += delegate { ImportTable(); };
                table.SetBounds(0, body.ClientSize.Height - Theme.S(40) - Theme.S(26), body.ClientSize.Width, Theme.S(22));
                table.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
                body.Controls.Add(table);
            }
            AddRow(L.T("back"), null, null, delegate { ShowMessage(null); ShowView("times"); });
        }

        bool connecting;
        void Connect(string text)
        {
            if (connecting) return;
            if (Zeiten.CleanLink(text) == null) { ShowMessage(L.T("cal.nolink")); return; }
            connecting = true;
            ShowMessage(L.T("cal.connecting"));
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                try { err = Zeiten.Connect(text); } catch (Exception ex) { Zeiten.LastError = ex.Message; err = "unreadable"; }
                if (err != null) App.Log("calendar " + err, new Exception(Zeiten.LastError));
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        connecting = false;
                        string msg = err == null ? L.F("cal.done", CalendarName()) : L.T("cal.err." + err);
                        ShowMessage(msg);
                        if (err == null) { SyncBackground(); ShowView("times"); }
                    });
                }
                catch { }
            });
        }

        void ImportTable()
        {
            using (var d = new OpenFileDialog())
            {
                d.Filter = L.T("table.filter") + " (*.xlsx;*.csv;*.txt)|*.xlsx;*.csv;*.txt";
                d.Title = L.T("table.title");
                if (d.ShowDialog(this) != DialogResult.OK) return;
                int n = 0;
                try { n = Zeiten.Import(d.FileName); } catch (Exception ex) { App.Log("table", ex); }
                ShowMessage(n > 0 ? L.F("table.done", n) : L.T("table.none"));
                if (n > 0) { SyncBackground(); ShowView("times"); }
            }
        }

        // --- actions ------------------------------------------------------------------------
        void ToggleFocus()
        {
            bool? r = Sound.Toggle();
            if (r != null) Partner.Focus(r.Value);
            lastMute = r;
            UpdateFocusRow();
            if (r != null) ShowMessage(null);
        }

        void ToggleHotkey()
        {
            try
            {
                bool on = !Hotkey.Installed;
                Hotkey.Set(on);
                ShowMessage(null);   // the switch shows it
            }
            catch (Exception ex) { App.Log("hotkey", ex); ShowMessage(L.T("msg.failed")); }
            Rebuild();
        }

        void ToggleLanguage()
        {
            string code = L.Code == "en" ? "de" : "en";
            Settings.Set("lang", code);
            L.Load(code);
            if (Hotkey.Installed) { try { Hotkey.Set(true); } catch { } }   // shortcut name in the new language
            ApplyTheme();
            ShowMessage(null);
            Rebuild();
        }

        void CycleUpdateMode()
        {
            string next = Updater.Mode == "notify" ? "auto" : Updater.Mode == "auto" ? "off" : "notify";
            Settings.Set("update", next);
            SyncBackground();
            Rebuild();
        }

        void ReadTasks()
        {
            tasks[App.CleanupTask] = Tasks.Exists(App.CleanupTask);
            tasks[App.UpdateTask] = Tasks.Exists(App.UpdateTask);
        }

        // silent app updates need winget -> ask first if it is missing
        void ToggleSilentUpdates()
        {
            if (busy) return;
            if (!tasks[App.UpdateTask] && !Winget.Installed()) { ShowMessage(null); ShowView("winget"); return; }
            ToggleAdminTask(App.UpdateTask, "updates", "auto.silent");
        }

        void InstallWinget()
        {
            if (busy) return;
            busy = true;
            ShowMessage(L.T("msg.winget.working"));
            Rebuild();
            var t = new Thread(delegate()
            {
                bool ok = Winget.TryRegister();
                if (!ok) Winget.OpenStore();
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busy = false;
                        ShowView("auto");
                        if (ok) ToggleAdminTask(App.UpdateTask, "updates", "auto.silent");
                        else ShowMessage(L.T("msg.winget.store"));
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        void ToggleAdminTask(string task, string what, string labelKey)
        {
            if (busy) return;
            bool on = !tasks[task];
            string actions = (on ? "install-" : "remove-") + what;
            busy = true;
            ShowMessage(L.T("msg.admin"));
            Rebuild();
            var t = new Thread(delegate()
            {
                string result;
                try
                {
                    var psi = new ProcessStartInfo(App.PsExe, "-NoProfile -ExecutionPolicy Bypass -File \"" +
                        App.InDir("Admin.ps1") + "\" -Actions " + actions);
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                    Process p = Process.Start(psi);
                    p.WaitForExit();
                    bool ok = Tasks.Exists(task) == on;
                    result = ok ? null : L.T("msg.failed");   // the switch shows it
                }
                catch (Win32Exception) { result = L.T("msg.declined"); }
                catch (Exception ex) { App.Log("admin", ex); result = L.T("msg.failed"); }
                BeginInvoke((MethodInvoker)delegate
                {
                    busy = false;
                    ReadTasks();
                    ShowMessage(result);
                    Rebuild();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        void OpenNetworks(string key, Row row)
        {
            Rectangle r = row.RectangleToScreen(row.ClientRectangle);
            var popup = new NetworkPopup(key, r);
            popup.FormClosed += delegate
            {
                if (!popup.Changed) return;
                SyncBackground();
                ShowMessage(null);
                Rebuild();
            };
            popup.Show(this);
        }

        // registers / removes the background tasks and applies the Wi-Fi rules now - without waiting
        void SyncBackground()
        {
            try { App.RunHidden("Background.ps1", "-Sync -Apply"); }
            catch (Exception ex) { App.Log("sync", ex); }
        }

        // --- updates -----------------------------------------------------------------------------
        DateTime lastUpdateCheck = DateTime.MinValue;
        void CheckForUpdateInBackground()
        {
            if (Updater.Mode == "off") return;
            if ((DateTime.UtcNow - lastUpdateCheck).TotalMinutes < 10) return;
            lastUpdateCheck = DateTime.UtcNow;
            var t = new Thread(delegate()
            {
                string v = null;
                try { v = Updater.CheckDaily(); } catch { }
                if (v == null) return;
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        AskUpdate(v);
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        string updateVersion;

        // ---------------------------------------------------------------- jobs
        Job job;
        bool doneShown;
        readonly System.Windows.Forms.Timer doneTimer = new System.Windows.Forms.Timer();
        Ring jobRing;
        Caption jobLabel, jobSub;
        readonly System.Windows.Forms.Timer jobTimer = new System.Windows.Forms.Timer();

        void BeginJob(Job j)
        {
            job = j;
            doneShown = false;
            ShowMessage(null);
            ShowView("main");
            jobTimer.Interval = 300;
            jobTimer.Start();
        }

        void PollJob()
        {
            if (job == null) { jobTimer.Stop(); return; }
            bool changed = job.Poll();
            if (!job.Seen && !job.Finished && (DateTime.UtcNow - job.Started).TotalSeconds > 90)
            {
                job.Failed = true; changed = true;   // the script never started
            }
            if (dial != null && !dial.IsDisposed && dial.Spin >= 0) { dial.Spin = (dial.Spin + 1) % 24; dial.Invalidate(); }
            if (job.Finished) jobTimer.Stop();
            if (!changed) return;
            if (job.Done && job.Kind == "check") { ShowMessage(null); ShowView("job"); return; }   // the result list
            if (job.Failed)
            {
                if (!string.IsNullOrEmpty(job.Error)) App.Log(job.Kind, new Exception(job.Error));   // details in the log
                string why = L.T("job.error");
                job = null;
                runQueue.Clear();
                ShowMessage(why);
                if (view == "main") Rebuild();
                return;
            }
            if (job.Done && !doneShown)
            {
                // the summary stays a moment, then the button is back to normal
                doneShown = true;
                if (job.Kind == "cleanup" && job.R("cancelled") != "1") hogsUntil = DateTime.UtcNow.AddMinutes(10);
                doneTimer.Interval = runQueue.Count > 0 ? 3000 : 7000;
                doneTimer.Start();
            }
            if (view == "main") { if (!UpdateMainJob()) Rebuild(); }
        }

        // the page is rebuilt only when its layout changes (question, done); otherwise just the texts

        string JobStepText()
        {
            if (job.Cancelling) return L.T("job.cancelling");
            if (!job.Seen) return L.T(job.Kind == "check" ? "job.starting" : "job.waiting");
            if (job.StepText != "") return job.StepText;
            return L.T(job.Kind == "updates" ? "upd.searching" : "job.starting");
        }

        void UpdateJobInPlace()
        {
            if (jobRing == null || jobRing.IsDisposed) { Rebuild(); return; }
            bool spin = !job.Seen || job.Total == 0;
            jobRing.Fraction = job.Total > 0 ? (float)job.Step / job.Total : 0f;
            if (spin && jobRing.Spin < 0) jobRing.Spin = 0;
            if (!spin) jobRing.Spin = -1;
            jobRing.Center = spin ? "" : job.Percent + " %";
            jobRing.Invalidate();
            if (jobLabel != null) jobLabel.Text = JobStepText();
            if (jobSub != null) jobSub.Text = job.Total > 0 ? L.F("job.step", job.Step, job.Total) : "";
        }

        // ---------------------------------------------------------------- start
        void StartCheck()
        {
            if (job != null && !job.Finished) return;
            try
            {
                var j = new Job("check", App.InState("progress-check.txt"), null);
                try { File.Delete(j.ProgressPath); } catch { }
                App.RunHidden("Check.ps1", "-Progress \"" + j.ProgressPath + "\"");
                BeginJob(j);
            }
            catch (Exception ex) { App.Log("check", ex); ShowMessage(L.T("msg.failed")); }
        }

        void StartCleanup()
        {
            if (job != null && !job.Finished) return;
            var j = new Job("cleanup", Path.Combine(App.SecureDir, "progress\\cleanup.txt"), App.InState("answers-cleanup.txt"));
            StartElevated(j, "--run Clean-CDrive.ps1 -Progress -Auto -Answers \"" + j.AnswerPath + "\"", null);
        }

        void StartUpdates()
        {
            if (job != null && !job.Finished && job.Kind != "check") return;
            if (!Winget.Installed()) { ShowMessage(L.T("upd.nowinget")); return; }
            var j = new Job("updates", Path.Combine(App.SecureDir, "progress\\updates.txt"), null);
            StartElevated(j, "--run Update-Apps.ps1", Tasks.Exists(App.UpdateTask) ? App.UpdateTask : null);
        }

        // with the silent task: no prompt; otherwise one admin prompt, then no window
        void StartElevated(Job j, string args, string task)
        {
            BeginJob(j);
            var t = new Thread(delegate()
            {
                string error = null;
                try
                {
                    if (task != null) Tasks.Run(task);
                    else
                    {
                        var psi = new ProcessStartInfo(App.Exe, args);
                        psi.Verb = "runas";
                        psi.UseShellExecute = true;
                        psi.WindowStyle = ProcessWindowStyle.Hidden;
                        Process.Start(psi);
                    }
                    j.Started = DateTime.UtcNow;
                }
                catch (Win32Exception) { error = L.T("msg.declined"); }
                catch (Exception ex) { App.Log("start-" + j.Kind, ex); error = L.T("msg.failed"); }
                if (error == null) return;
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (job != j) return;
                        job = null;
                        jobTimer.Stop();
                        runQueue.Clear();   // "do it all" stops too
                        ShowView("main");
                        ShowMessage(error);
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        // a cleanup started by the monthly reminder is still running -> show it
        void AttachRunningJob()
        {
            foreach (string kind in new[] { "cleanup", "updates" })
            {
                string path = Path.Combine(App.SecureDir, "progress\\" + kind + ".txt");
                try
                {
                    if (!File.Exists(path)) continue;
                    DateTime w = File.GetLastWriteTimeUtc(path);
                    if ((DateTime.UtcNow - w).TotalMinutes > 3) continue;
                    var j = new Job(kind, path, null);
                    j.Started = w.AddMinutes(-60);
                    j.Poll();
                    if (j.Seen && !j.Finished) { BeginJob(j); return; }
                }
                catch (Exception ex) { App.Log("attach", ex); }
            }
        }

        // ---------------------------------------------------------------- page
        void BuildJob()
        {
            if (job == null) { view = "main"; BuildMain(); return; }
            AddCaption(L.T("job.title." + job.Kind));
            AddRow(L.T("back"), null, null, delegate { if (job != null && job.Finished) FinishJob(); else ShowView("main"); });
            jobRing = null; jobLabel = jobSub = null;

            if (job.Done && job.Kind == "check") { BuildCheckResult(); return; }

            y = Theme.S(12);
            jobRing = new Ring();
            Add(jobRing, Theme.S(220), Theme.S(12));
            jobLabel = new Caption(false);
            jobLabel.TextFont = Theme.Title;
            Add(jobLabel, Theme.S(28), Theme.S(2));

            if (job.Failed)
            {
                jobRing.Fraction = 0;
                jobLabel.Text = L.T("job.error");
                AddHint(job.Error ?? "", Theme.S(24));
                AddPills(new[] { L.T("job.done") }, new EventHandler[] { delegate { FinishJob(); } }, 0);
                return;
            }
            if (job.Done)
            {
                jobRing.Done = true;
                BuildDoneText();
                AddPills(new[] { L.T("job.done") }, new EventHandler[] { delegate { FinishJob(); } }, 0);
                return;
            }

            jobSub = new Caption(false);
            jobSub.Muted = true;
            jobSub.TextFont = Theme.Small;
            Add(jobSub, Theme.S(20), Theme.S(18));
            UpdateJobInPlace();

            if (job.AskId != null && !job.Cancelling)
            {
                jobSub.Text = "";
                AddHint(job.AskText, Theme.S(14), Theme.Normal, false);
                if (job.AskKind == "choice" && job.AskOptions.Count > 0)
                {
                    var names = new List<string>(); var acts = new List<EventHandler>();
                    foreach (string[] o in job.AskOptions) { string key = o[0]; names.Add(o[1]); acts.Add(delegate { job.Answer(key); Rebuild(); }); }
                    AddPills(names.ToArray(), acts.ToArray(), -1);   // a choice: none looks recommended
                }
                else
                    AddPills(new[] { L.T("job.yes"), L.T("job.no") },
                             new EventHandler[] { delegate { job.Answer("yes"); Rebuild(); }, delegate { job.Answer("no"); Rebuild(); } }, 0);
            }

            // cancel: at the bottom, outlined
            if (job.Kind != "updates" && job.AnswerPath != null && !job.Cancelling && job.Seen)
            {
                var c = new Pill();
                c.Text = L.T("job.cancel");
                c.Click += delegate { job.Cancel(); Rebuild(); };
                int w = TextRenderer.MeasureText(c.Text, Theme.Bold).Width + Theme.S(48), h = Theme.S(38);
                c.SetBounds((body.ClientSize.Width - w) / 2, body.ClientSize.Height - h, w, h);
                c.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
                body.Controls.Add(c);
            }
        }

        void BuildDoneText()
        {
            double v;
            if (job.Kind == "cleanup")
            {
                double freed = double.TryParse(job.R("freed"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : 0;
                double free = double.TryParse(job.R("free"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : 0;
                jobLabel.Text = job.R("cancelled") == "1" ? L.T("job.cancelled")
                              : freed >= 0.1 ? L.F("job.cleanup.freed", freed.ToString("0.0")) : L.T("job.cleanup.nothing");
                AddHint(L.F("job.cleanup.free", free.ToString("0.0")), Theme.S(14));
                if (job.Lines.Count > 0)
                {
                    AddCaption(L.T("job.large"));
                    for (int i = 0; i < Math.Min(5, job.Lines.Count); i++) AddNote(job.Lines[i], Theme.S(2));
                    y += Theme.S(12);
                }
                else y += Theme.S(10);
            }
            else
            {
                int n; int.TryParse(job.R("apps"), out n);
                jobLabel.Text = n > 0 ? L.F("job.updates.done", n) : L.T("job.updates.none");
                AddHint(n > 0 && job.R("code") != "0" ? L.T("job.updates.some") : "", Theme.S(24));
            }
        }

        // only what can be done from here, in the order it gets done; Windows Update is opt-in
        static readonly string[] TodoOrder = { "cleanup", "apps", "av", "disk", "startup", "wu" };

        void BuildCheckResult()
        {
            var todos = new List<string[]>();
            foreach (string id in TodoOrder)
                foreach (string[] td in job.Todos) if (td[0] == id) { todos.Add(td); break; }
            y = Theme.S(4);
            var num = new Caption(false);
            num.TextFont = Theme.Big;
            num.Text = todos.Count.ToString();
            Add(num, TextRenderer.MeasureText("0", Theme.Big).Height, 0);
            var sub = new Caption(false);
            sub.Muted = true;
            sub.Text = todos.Count == 0 ? L.T("job.check.ok") : todos.Count == 1 ? L.T("job.check.one") : L.T("job.check.issues");
            Add(sub, Theme.S(20), Theme.S(12));
            ResultLine wuLine = null;
            foreach (string[] td in todos)
            {
                var r = new ResultLine();
                r.Level = "WARN";
                string v = td[1];
                switch (td[0])
                {
                    case "cleanup": r.Label = L.T("todo.cleanup"); r.Value = L.F("todo.cleanup.value", v); break;
                    case "apps": r.Label = L.T("todo.apps"); r.Value = v; break;
                    case "av": r.Label = L.T(v == "off" ? "todo.av.off" : "todo.av.old"); r.Value = ""; break;
                    case "disk": r.Label = L.T("todo.disk"); r.Value = L.T("todo.disk.value"); break;
                    case "startup": r.Label = L.T("todo.startup"); r.Value = v; break;
                    case "wu":
                        r.Label = L.T("todo.wu"); r.Value = v == "restart" ? L.T("todo.wu.restart") : v;
                        r.Box = todos.Count == 1 ? 1 : 0; r.Cursor = Cursors.Hand; wuLine = r;
                        break;
                }
                Add(r, r.Needed(body.ClientSize.Width), Theme.S(todos.Count > 4 ? 2 : 8));   // up to six fit
            }
            if (todos.Count == 0) return;
            y += Theme.S(todos.Count > 4 ? 6 : 16);
            ResultLine wu = wuLine;
            AddPills(new[] { L.T("todo.run") }, new EventHandler[] { delegate
            {
                runQueue.Clear();
                foreach (string[] td in todos)
                    if (td[0] != "wu" || (wu != null && wu.Box == 1)) runQueue.Add(td[0]);
                job = null; jobTimer.Stop();
                RunNext();
            } }, 0);
        }

        // "do it all": one after the other; the jobs run on the main screen
        readonly List<string> runQueue = new List<string>();

        static void OpenUri(string uri) { try { Process.Start(uri); } catch (Exception ex) { App.Log("open", ex); } }

        void RunNext()
        {
            bool startup = false;
            while (runQueue.Count > 0)
            {
                string id = runQueue[0];
                runQueue.RemoveAt(0);
                switch (id)
                {
                    case "cleanup": StartCleanup(); return;
                    case "apps": if (Winget.Installed()) { StartUpdates(); return; } break;
                    case "av": OpenUri("windowsdefender:"); break;
                    case "disk": OpenUri("ms-settings:backup"); break;
                    case "wu": OpenUri("ms-settings:windowsupdate-action"); break;
                    case "startup": startup = true; break;
                }
            }
            ShowView(startup ? "startup" : "main");   // the startup list needs choices, so it comes last
        }

        void FinishJob()
        {
            bool goOn = job != null && job.Done && job.R("cancelled") != "1" && !job.Cancelling;
            job = null;
            jobTimer.Stop();
            doneTimer.Stop();
            if (goOn && runQueue.Count > 0) { RunNext(); return; }
            runQueue.Clear();
            ShowView("main");
        }

        // the job on the main screen: scale, step text, cancel instead of the links
        bool MainJobActive { get { return job != null && job.Kind != "check" ? !job.Failed : job != null && !job.Finished; } }

        string MainJobText()
        {
            if (job.Done)
            {
                if (job.Kind == "cleanup")
                {
                    double v, freed = double.TryParse(job.R("freed"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : 0;
                    if (job.R("cancelled") == "1") return L.T("job.cancelled");
                    return freed >= 0.1 ? L.F("job.cleanup.freed", freed.ToString("0.0")) : L.T("job.cleanup.nothing");
                }
                int n; int.TryParse(job.R("apps"), out n);
                return n > 0 ? L.F("job.updates.done", n) : L.T("job.updates.none");
            }
            return JobStepText();
        }

        // updates texts and scale in place; false when the layout must change
        bool UpdateMainJob()
        {
            if (dial == null || dial.IsDisposed || focusLabel == null) return false;
            if (!MainJobActive) return false;
            bool spin = !job.Finished && (!job.Seen || job.Total == 0);
            dial.Progress = job.Done ? 1f : job.Total > 0 ? (float)job.Step / job.Total : 0f;
            if (spin && dial.Spin < 0) dial.Spin = 0;
            if (!spin) dial.Spin = -1;
            dial.Invalidate();
            focusLabel.Text = MainJobText();
            return !job.Finished || doneLaidOut;
        }

        bool doneLaidOut;
        Pill cancelPill;

        // pills in one row, centred; "primary" is the filled one (-1: none)
        void AddPills(string[] names, EventHandler[] acts, int primary)
        {
            int w = body.ClientSize.Width, gap = Theme.S(10), h = Theme.S(40);
            var widths = new int[names.Length];
            int total = -gap;
            int padX = Theme.S(names.Length >= 3 ? 26 : 40), minW = Theme.S(names.Length >= 3 ? 90 : 110);
            if (names.Length >= 3) gap = Theme.S(8);
            for (int i = 0; i < names.Length; i++) { widths[i] = Math.Max(minW, TextRenderer.MeasureText(names[i], Theme.Bold).Width + padX); total += widths[i] + gap; }
            bool stack = total > w - Theme.S(20);
            int x = (w - total) / 2;
            for (int i = 0; i < names.Length; i++)
            {
                var pill = new Pill();
                pill.Text = names[i];
                pill.Primary = i == primary;
                pill.Click += acts[i];
                if (stack) { int pw = w - Theme.S(20); pill.SetBounds(Theme.S(10), y, pw, h); y += h + Theme.S(8); }
                else { pill.SetBounds(x, y, widths[i], h); x += widths[i] + gap; }
                body.Controls.Add(pill);
            }
            if (!stack) y += h + Theme.S(8);
        }

        // a quiet hint: centred grey text, no hover, not clickable
        void AddHint(string text, int gapAfter) { AddHint(text, gapAfter, Theme.Small, true); }

        void AddHint(string text, int gapAfter, Font font, bool muted)
        {
            if (string.IsNullOrEmpty(text)) { y += gapAfter; return; }
            var c = new Caption(false);
            c.TextFont = font;
            c.Muted = muted;
            c.Text = text;
            int h = TextRenderer.MeasureText(text, font, new Size(body.ClientSize.Width - Theme.S(20), 1000), Theme.Wrap).Height + Theme.S(4);
            c.Wrap = true;
            c.SetBounds(Theme.S(10), y, body.ClientSize.Width - Theme.S(20), h);
            body.Controls.Add(c);
            y += h + gapAfter;
        }

        // "Version x is here - install now?" as its own small page
        void AskUpdate(string v)
        {
            if (v == null) return;
            bool fresh = v != updateVersion;
            updateVersion = v;
            if (fresh) UpdateVersionLink();   // top right, in the accent
        }

        void CheckForUpdateNow()
        {
            VersionNote(L.T("msg.update.checking"), 0);
            var t = new Thread(delegate()
            {
                string v = null;
                bool failed = false;
                try { v = Updater.Check(true); } catch (Exception ex) { App.Log("update-check", ex); failed = true; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        versionNote = null;
                        if (v != null) { updateVersion = v; UpdateVersionLink(); }
                        else VersionNote(L.T(failed ? "msg.update.offline.short" : "msg.update.latest.short"), 4);
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        void InstallUpdate()
        {
            VersionNote(L.T("msg.update.loading"), 0);
            var t = new Thread(delegate()
            {
                try
                {
                    Updater.Install();
                    BeginInvoke((MethodInvoker)delegate { Close(); });
                }
                catch (Exception ex)
                {
                    App.Log("update", ex);
                    try { BeginInvoke((MethodInvoker)delegate { VersionNote(L.T("msg.update.offline.short"), 6); }); } catch { }
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        // --- keyboard ------------------------------------------------------------------------------
        void OnKey(object sender, KeyEventArgs e)
        {
            Keys k = e.KeyCode;
            string key = null;
            if (k >= Keys.D0 && k <= Keys.D9) key = ((int)(k - Keys.D0)).ToString();
            else if (k >= Keys.NumPad0 && k <= Keys.NumPad9) key = ((int)(k - Keys.NumPad0)).ToString();
            else if (k == Keys.Escape) key = "esc";
            else if (k == Keys.Right || k == Keys.PageDown) key = "right";
            else if (k == Keys.Left || k == Keys.PageUp) key = "left";
            else if (k >= Keys.A && k <= Keys.Z) key = k.ToString().ToLower();
            if (key == null) return;

            bool handled = true;
            switch (view)
            {
                case "main":
                    if (key == "1") ToggleFocus();
                    else if (key == "2") StartCheck();
                    else if (key == "3") StartCleanup();
                    else if (key == "4") { ShowMessage(null); ShowView("settings"); }
                    else if (key == "t") ToggleTheme();
                    else if (key == "f") { Theme.NextColor(); ApplyTheme(); Rebuild(); }
                    else if (key == "b" && Battery.Present) ShowBattery();
                    else if (key == "a") ShowStartup();
                    else if (key == "p") ShowHogs();
                    else if (key == "0" || key == "esc") Close();
                    else handled = false;
                    break;
                case "settings":
                    if (key == "1") ToggleHotkey();
                    else if (key == "2") { ShowMessage(null); ShowView("rules"); }
                    else if (key == "3") { ShowMessage(null); ShowView("auto"); }
                    else if (key == "4") ToggleLanguage();
                    else if (key == "0" || key == "esc") { ShowMessage(null); ShowView("main"); }
                    else handled = false;
                    break;
                case "startup":
                    if (key.Length == 1 && key[0] >= '1' && key[0] <= '4') ToggleStartupKey(key[0] - '0');
                    else if (key == "right") NextStartupPage(1);
                    else if (key == "left") NextStartupPage(-1);
                    else if (key == "0" || key == "esc") { ShowMessage(null); ShowView("main"); }
                    else handled = false;
                    break;
                case "job":
                    if (key == "0" || key == "esc") { if (job != null && job.Finished) FinishJob(); else ShowView("main"); }
                    else handled = false;
                    break;
                case "hogs":
                    if (key.Length == 1 && key[0] >= '1' && key[0] <= '4')
                    {
                        int hi = hogPage * StartupPerPage + key[0] - '1';
                        if (hogItems != null && hi < hogItems.Count) OpenHog(hogItems[hi]);
                    }
                    else if (key == "right") NextHogPage(1);
                    else if (key == "left") NextHogPage(-1);
                    else if (key == "0" || key == "esc") LeaveHogs();
                    else handled = false;
                    break;
                case "hog":
                    if (key == "0" || key == "esc") { ShowMessage(null); ShowView("hogs"); }
                    else handled = false;
                    break;
                case "battery":
                    if (key == "r") OpenBatteryReport();
                    else if (key == "0" || key == "esc") { ShowMessage(null); ShowView("main"); }
                    else handled = false;
                    break;
                case "winget":
                    if (key == "j" || key == "y") InstallWinget();
                    else if (key == "0" || key == "esc") { ShowMessage(null); ShowView("auto"); }
                    else handled = false;
                    break;
                case "calendar":
                    if (key == "0" || key == "esc") { ShowMessage(null); ShowView("times"); }
                    else handled = false;
                    break;
                default:   // rules, auto, times
                    if (key == "0" || key == "esc") { ShowMessage(null); ShowView("settings"); }
                    else handled = false;
                    break;
            }
            if (handled) { e.Handled = true; e.SuppressKeyPress = true; }
        }
    }

    // ==========================================================================
    // Start
    // ==========================================================================
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] static extern uint GetDpiForSystem();

        [STAThread]
        static int Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "";

            // --run <script> [args]: start a script without a window (background tasks)
            if (mode == "--run")
            {
                if (args.Length < 2) return 2;
                var rest = new StringBuilder();
                for (int i = 2; i < args.Length; i++)
                    rest.Append(args[i].IndexOf(' ') >= 0 ? " \"" + args[i].Replace("\"", "") + "\"" : " " + args[i]);
                try { App.RunHidden(args[1], rest.ToString()); return 0; } catch { return 1; }
            }

            // --startup-set <location> <name> on|off: started with admin rights for entries of all users
            if (mode == "--startup-set")
            {
                if (args.Length < 4 || !Startup.IsSystem(args[1])) return 2;
                try { Startup.SetEnabled(args[1], args[2], args[3] == "on"); return 0; }
                catch (Exception ex) { App.Log("startup-set-admin", ex); return 1; }
            }

            // same as Xifez: per-monitor aware, everything sized with the Windows scale (125 % -> 375 x 475)
            bool dpi = false;
            try { dpi = SetProcessDpiAwarenessContext((IntPtr)(-4)); } catch { }
            if (!dpi) try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = g.DpiX / 96f;
            try { uint sys = GetDpiForSystem(); if (sys > 0) Theme.Scale = Math.Max(Theme.Scale, sys / 96f); } catch { }
            Theme.MakeFonts();
            L.Load(Settings.Get("lang", "de"));
            Theme.Load();

            if (mode == "--toggle")
            {
                bool? r = Sound.Toggle();
                if (r != null) Partner.Focus(r.Value);
                string text = r == null ? L.T("focus.nodevice") : L.T(r == true ? "main.on" : "main.off");
                Application.Run(new Notice(text, null, 1400, null));
                return 0;
            }

            // --notice "title" "text": small notice in the app's look (used by background scripts)
            if (mode == "--notice")
            {
                string a1 = args.Length > 1 ? args[1] : "", a2 = args.Length > 2 ? args[2] : "";
                Application.Run(new Notice(a2.Length > 0 ? a2 : a1, null, 5000, null));
                return 0;
            }

            if (mode == "--hotkey")
            {
                try { Hotkey.Set(args.Length > 1 && args[1] == "on"); return 0; }
                catch (Exception ex) { App.Log("hotkey", ex); return 1; }
            }

            // --zeiten: background task every half hour while a Wi-Fi rule uses "my times":
            // fetch the calendar if it is due, then apply the rules
            if (mode == "--zeiten")
            {
                try { Zeiten.Refresh(false); } catch (Exception ex) { App.Log("zeiten", ex); }
                try { App.RunHidden("Background.ps1", "-Apply"); return 0; } catch { return 1; }
            }

            // --kalender <link>: connect without the window (automatic test on GitHub); exit 0 = connected
            if (mode == "--kalender")
            {
                string err = args.Length > 1 ? Zeiten.Connect(args[1]) : "nolink";
                if (err != null) App.Log("calendar " + err, new Exception(Zeiten.LastError));
                return err == null ? 0 : 1;
            }

            // --fokus on|off: from Xifez ("Etsik-Fokus mitschalten"); off only undoes what Xifez turned on
            if (mode == "--fokus")
            {
                string mark = App.InState("fokus-xifez");
                try
                {
                    bool? m = Sound.Muted;
                    if (args.Length > 1 && args[1] == "on") { if (m == false) { Sound.SetMuted(true); Directory.CreateDirectory(App.StateDir); File.WriteAllText(mark, "1"); } }
                    else if (File.Exists(mark)) { if (m == true) Sound.SetMuted(false); File.Delete(mark); }
                    return 0;
                }
                catch (Exception ex) { App.Log("fokus", ex); return 1; }
            }

            // --platzfresser <file> [name]: writes what the search finds; on GitHub also throws one of them away (automatic test)
            if (mode == "--platzfresser" && args.Length > 1)
            {
                var lines = new List<string>();
                foreach (Hog h in Hogs.Scan(delegate { return false; }))
                {
                    string binned = "";
                    if (args.Length > 2 && h.Name == args[2] && Environment.GetEnvironmentVariable("LOALEO_CI") == "1") binned = Hogs.ToBin(h, IntPtr.Zero) ?? "binned";
                    lines.Add(h.Kind + "|" + h.Name + "|" + h.Size / 1048576 + "|" + h.Place + "|" + binned);
                }
                File.WriteAllLines(args[1], lines.ToArray());
                return 0;
            }

            // --bilder <folder>: a picture of every page in three looks (automatic test on GitHub)
            if (mode == "--bilder" && args.Length > 1)
            {
                using (var f = new MainForm()) f.Pictures(args[1]);
                return 0;
            }

            if (mode == "--check-update")
            {
                string v = null;
                try { v = Updater.CheckDaily(); } catch (Exception ex) { App.Log("update-check", ex); }
                if (v == null) return 0;
                if (Updater.Mode == "auto")
                {
                    try { Updater.Install(); } catch (Exception ex) { App.Log("update", ex); }
                    return 0;
                }
                Application.Run(new Notice(L.F("msg.update", v), L.T("msg.open"), 12000,
                    delegate { try { Updater.Install(); } catch (Exception ex) { App.Log("update", ex); try { Process.Start(App.Exe); } catch { } } }));
                return 0;
            }

            // window: only one at a time - a second start brings the open one to the front
            bool created;
            using (var mutex = new Mutex(true, "Local\\loaleoEtsik", out created))
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\loaleoEtsik.show"))
            {
                if (!created) { signal.Set(); return 0; }
                var form = new MainForm();
                var listener = new Thread(delegate()
                {
                    while (true)
                    {
                        signal.WaitOne();
                        try
                        {
                            form.BeginInvoke((MethodInvoker)delegate
                            {
                                if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
                                form.Activate();
                            });
                        }
                        catch { return; }
                    }
                });
                listener.IsBackground = true;
                listener.Start();
                Application.Run(form);
                GC.KeepAlive(mutex);
            }
            return 0;
        }
    }
}
