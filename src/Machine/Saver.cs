// Ultra Saver: NJ-Flush's own power plan. On by its button (1.5), or by itself with Windows Energy saver (1.4); off -> the plan that was active before.
// Replaces Nader's ultra-saver.ps1 (2026-12-16). That watcher started powercfg.exe every 2 s, on a CPU its own plan had just slowed down:
// measured 2026-12-30, one powercfg call went from 25 ms to 400-775 ms and one switch took 2 min 18 s to confirm. Here everything is a
// powrprof.dll call in the widget process, and the thread sleeps until Windows reports a change.
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

static class Saver {
    public static readonly Guid HighPerf = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"), Balanced = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");   // Balanced exists on every PC
    // the plan ids live in their own file: Settings.Save() rewrites settings.ini from whichever process saves
    static readonly string File_ = Path.Combine(App.Dir, "saver.txt");
    static readonly object Gate = new object();
    static readonly AutoResetEvent Wake = new AutoResetEvent(false);
    static volatile int mode = -1, energy = -1;   // the last values Windows reported; -1 = none yet, or not on this Windows
    static Guid ultra, restore;
    static Thread thread;
    static bool quitting;
    static int asked;                             // a press waiting for the thread: 1 on, -1 off
    static volatile int manual;                   // the button overrides the automatic switch: 1 on, -1 off, 0 no override
    public static volatile bool Busy;             // a press is being carried out
    public static volatile string Failed;         // why the last press failed, or null
    public static bool Manual { get { return manual != 0; } }
    public static bool Running { get { return thread != null; } }
    static int writtenCap = -1;
    static string lastError;
    public static volatile bool Active;           // the Ultra Saver plan is on now

    delegate void ModeProc(int mode, IntPtr ctx);
    delegate uint SettingProc(IntPtr ctx, uint type, IntPtr setting);
    [StructLayout(LayoutKind.Sequential)] struct Subscribe { public IntPtr Callback, Context; }
    [DllImport("powrprof.dll")] static extern int PowerRegisterForEffectivePowerModeNotifications(uint version, ModeProc cb, IntPtr ctx, out IntPtr h);
    [DllImport("powrprof.dll")] static extern int PowerSettingRegisterNotification(ref Guid setting, uint flags, ref Subscribe to, out IntPtr h);
    [DllImport("powrprof.dll")] static extern int PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")] static extern int PowerSetActiveScheme(IntPtr root, ref Guid scheme);
    [DllImport("powrprof.dll")] static extern int PowerDuplicateScheme(IntPtr root, ref Guid source, ref IntPtr copy);
    [DllImport("powrprof.dll")] static extern int PowerDeleteScheme(IntPtr root, ref Guid scheme);
    [DllImport("powrprof.dll")] static extern int PowerWriteFriendlyName(IntPtr root, ref Guid scheme, IntPtr sub, IntPtr setting, byte[] name, int bytes);
    [DllImport("powrprof.dll")] static extern int PowerReadFriendlyName(IntPtr root, ref Guid scheme, IntPtr sub, IntPtr setting, byte[] name, ref int bytes);
    [DllImport("powrprof.dll")] static extern int PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] static extern int PowerWriteDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] static extern int PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern int PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
    static readonly ModeProc OnMode = (m, c) => { mode = m; Wake.Set(); };   // static: they must outlive the native registration
    static readonly SettingProc OnEnergy = (c, type, p) => { if (p != IntPtr.Zero) { energy = Marshal.ReadInt32(p, 20); Wake.Set(); } return 0; };   // POWERBROADCAST_SETTING.Data
    static Subscribe energySub;

    const string Cpu = "54533251-82be-4824-96c1-47b60b740d00", Video = "7516b95f-f776-4464-8c53-06167f40cc99";
    const string CapP = "bc5038f7-23e0-4960-96da-33abaf5935ec", CapE = "bc5038f7-23e0-4960-96da-33abaf5935ed";
    // subgroup, setting, value; written for plugged in and battery (Energy saver also runs plugged in). A setting this PC lacks is skipped.
    static readonly string[][] Values = {
        new[] { Cpu, "893dee8e-2bef-41e0-89c6-b55d0929964c", "0" }, new[] { Cpu, "893dee8e-2bef-41e0-89c6-b55d0929964d", "0" },       // CPU minimum, both core types
        new[] { Cpu, "be337238-0d82-4146-a960-4f3749d470c7", "0" },                                                                   // turbo off
        new[] { Cpu, "36687f9e-e3a5-4dbf-b1dc-15eb381c6863", "100" }, new[] { Cpu, "36687f9e-e3a5-4dbf-b1dc-15eb381c6864", "100" },   // prefer efficiency
        new[] { Cpu, "94d3a615-a899-4ac5-ae2b-e4d8f634367f", "0" },                                                                   // passive cooling (quiet fan)
        new[] { Video, "3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e", "120" }, new[] { Video, "fbd9aa66-9553-4097-ba44-ed6e9d65eab8", "1" }, // screen off after 2 min, adaptive brightness
        new[] { Video, "aded5e82-b909-4619-9949-f5d71dac0bcb", "40" },                                                                // brightness
        new[] { "0012ee47-9041-4b5d-9b77-535fba8b1442", "6738e2c4-e8a5-4a42-b16a-e040e769756e", "60" },                               // disk off after 1 min
        new[] { "501a4d13-42af-4429-9fd1-a8218c268e20", "ee12f906-d277-404b-b6da-e5fa1a576df5", "2" },                                // PCI Express link saving
        new[] { "19cbb8fa-5279-450e-9fac-8a3d5fedd0c1", "12bbebe6-58d6-4636-95bb-3217ef867c1a", "3" },                                // Wi-Fi
        new[] { "2a737441-1930-4402-8d77-b2bebba308a3", "48e6b7a6-50f5-4782-a5d4-53bb8f07e226", "1" },                                // USB selective suspend
        new[] { "44f3beca-a7c0-460e-9df2-bb8b99e0cba6", "3619c3f2-afb2-4afc-b0e9-e7fef372de36", "2" } };                              // Intel graphics

    // ---- the decisions (tests: tests/NJFlush.Tests) ----
    // energy: Windows' Energy saver status, 0 off, 1 or 2 on. mode: the effective power mode, 0 = battery saver. 1 (better battery) means
    // Energy saver only under High performance or its copy, Ultra Saver; under other plans it can be just the power slider.
    public static bool IsOn(int energy, int mode, Guid active, Guid ultra) {
        return energy > 0 || mode == 0 || (mode == 1 && (active == HighPerf || (ultra != Guid.Empty && active == ultra)));
    }
    // the plan to switch to, or Guid.Empty to leave things as they are
    public static Guid Target(bool want, Guid active, Guid ultra, Guid restore) {
        if (ultra == Guid.Empty || want == (active == ultra)) return Guid.Empty;
        return want ? ultra : restore == Guid.Empty || restore == ultra ? Balanced : restore;
    }
    // the override after a press (1 on, -1 off, 0 none). It ends as soon as the automatic switch wants the same, so Energy saver is followed again
    public static int NextManual(int manual, int press, bool auto) {
        int m = press != 0 ? press : manual;
        return m != 0 && (m > 0) == auto ? 0 : m;
    }
    public static bool Want(int manual, bool auto) { return manual != 0 ? manual > 0 : auto; }
    public static void Parse(string text, out Guid ultra, out Guid restore, out int manual) {
        var p = (text ?? "").Split('|');
        Guid.TryParse(p[0], out ultra); restore = Guid.Empty;
        if (p.Length > 1) Guid.TryParse(p[1], out restore);
        manual = p.Length > 2 && p[2] == "1" ? 1 : p.Length > 2 && p[2] == "-1" ? -1 : 0;
    }

    // ---- the widget process only ----
    public static void Start() {
        if (thread != null) return;
        try { Load(); Active = ultra != Guid.Empty && GetActive() == ultra; Rank(); }   // left on by a flush: ahead of the queue from the first moment
        catch (Exception e) { Log("start: " + e.Message); }
        // above normal work: the switch back must run while the plan holds the CPU down
        thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "NJ-Flush saver" };
        thread.Start();
    }
    public static void Poke() { Wake.Set(); }   // a setting changed
    // the button, the menu and the shortcut; answered at once through Busy, done by the thread
    public static void Press(bool on) { if (Busy || !Running) return; Failed = null; Busy = true; Interlocked.Exchange(ref asked, on ? 1 : -1); Wake.Set(); }

    static void Loop() {
        IntPtr h;
        try { PowerRegisterForEffectivePowerModeNotifications(2, OnMode, IntPtr.Zero, out h); } catch (EntryPointNotFoundException) { /* before Windows 10 1809: the other signal is used */ }
        try {
            energySub = new Subscribe { Callback = Marshal.GetFunctionPointerForDelegate(OnEnergy) };
            var g = new Guid("550e8400-e29b-41d4-a716-446655440000");   // GUID_ENERGY_SAVER_STATUS, Windows 11 24H2 and later
            PowerSettingRegisterNotification(ref g, 2, ref energySub, out h);
        } catch (EntryPointNotFoundException) { /* before Windows 8: the mode signal is used */ }
        while (true) {
            // both signals change together and the plan switch itself moves the mode: let them settle, then decide once
            if (Wake.WaitOne(15000) && asked == 0) Thread.Sleep(400);   // 15 s: a plan changed by hand sends no signal. A press needs no settling
            int press = Interlocked.Exchange(ref asked, 0);
            try { lock (Gate) { if (quitting) return; if (ultra == Guid.Empty) Load(); 
                    bool auto = Settings.Saver && IsOn(energy, mode, GetActive(), ultra);
                    int next = NextManual(manual, press, auto);
                    if (next != manual) { manual = next; Store(); }   // kept on disk: a flush restarts the widget
                    Step(Want(manual, auto)); }
                lastError = null; }
            catch (Exception e) { if (press != 0) { manual = 0; Failed = e.Message; } if (e.Message != lastError) Log("failed: " + e.Message); lastError = e.Message; }   // once, not every 15 s
            if (press != 0) Busy = false;
        }
    }

    static void Step(bool want) {
        if (ultra == Guid.Empty) Load();
        if (want) EnsurePlan();
        Guid active = GetActive(), to = Target(want, active, ultra, restore);
        if (to != Guid.Empty) {
            if (want) { restore = active; Store(); }   // before the switch, so a crash in between still knows the way back
            CopyThreshold(active, to);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int rc = PowerSetActiveScheme(IntPtr.Zero, ref to);
            if (rc != 0 && !want && to != Balanced) { to = Balanced; rc = PowerSetActiveScheme(IntPtr.Zero, ref to); }   // the old plan was deleted
            active = GetActive();
            if (active != to) throw new InvalidOperationException("wanted " + to + ", active is " + active + " (error " + rc + ")");
            Log((want ? "on" : "off, previous plan restored") + " in " + clock.ElapsedMilliseconds + " ms (energy " + energy + ", mode " + mode + ")");
            var w = Widget.Current; if (w != null) w.Notify(Tx.T(want ? "saver.on" : "saver.off"), Tx.T(want ? "saver.on_d" : "saver.off_d"));
        }
        Active = active == ultra && ultra != Guid.Empty;
        Rank();
    }

    // the way back must stay quick: with the CPU held down on a busy PC the panel and the menu wait behind every other app
    static void Rank() {
        using (var me = System.Diagnostics.Process.GetCurrentProcess()) {
            var pc = Active ? System.Diagnostics.ProcessPriorityClass.AboveNormal : System.Diagnostics.ProcessPriorityClass.Normal;
            if (me.PriorityClass != pc) me.PriorityClass = pc;
        }
    }

    // back to the previous plan now: Quit and /uninstall
    public static void Restore() { try { lock (Gate) { quitting = true; Load(); if (manual != 0) { manual = 0; Store(); } Step(false); } } catch (Exception e) { Log("failed: " + e.Message); } }
    public static void Remove() {
        Restore();
        lock (Gate) if (ultra != Guid.Empty && GetActive() != ultra) { PowerDeleteScheme(IntPtr.Zero, ref ultra); ultra = Guid.Empty; try { File.Delete(File_); } catch (IOException) { /* a stale id is harmless: EnsurePlan checks that the plan exists */ } }
    }

    static void EnsurePlan() {
        uint v; Guid sub = new Guid(Cpu), cap = new Guid(CapP);
        if (ultra == Guid.Empty || PowerReadACValueIndex(IntPtr.Zero, ref ultra, ref sub, ref cap, out v) != 0) {
            // a copy of High performance on purpose: a copy of Power saver reports mode 1 by itself and would hide Energy saver going off
            Guid src = HighPerf; IntPtr p = IntPtr.Zero;
            int rc = PowerDuplicateScheme(IntPtr.Zero, ref src, ref p);
            if (rc != 0) throw new InvalidOperationException("cannot create the plan (error " + rc + ")");
            ultra = Take(p); writtenCap = -1; Store();
            byte[] name = Encoding.Unicode.GetBytes("Ultra Saver\0");
            PowerWriteFriendlyName(IntPtr.Zero, ref ultra, IntPtr.Zero, IntPtr.Zero, name, name.Length);
            Log("created the plan " + ultra);
        }
        if (writtenCap == Settings.SaverCap) return;
        int now = Settings.SaverCap;
        foreach (var x in Values) Write(x[0], x[1], uint.Parse(x[2]));
        if (!Write(Cpu, CapP, (uint)now)) throw new InvalidOperationException("cannot set the CPU limit");
        Write(Cpu, CapE, (uint)now);   // the second core type, where there is one
        writtenCap = now;
        if (GetActive() == ultra) PowerSetActiveScheme(IntPtr.Zero, ref ultra);   // new values count from the next activation
    }
    static bool Write(string sub, string setting, uint value) {
        Guid s = new Guid(sub), k = new Guid(setting);
        return PowerWriteACValueIndex(IntPtr.Zero, ref ultra, ref s, ref k, value) == 0 & PowerWriteDCValueIndex(IntPtr.Zero, ref ultra, ref s, ref k, value) == 0;
    }
    // the battery level that turns Energy saver on is stored per plan: without the same value on both sides, a switch would itself turn
    // Energy saver off (or on again) and the two plans would alternate for ever
    static void CopyThreshold(Guid from, Guid to) {
        Guid s = new Guid("de830923-a562-41af-a086-e3a2c6bad2da"), k = new Guid("e69653ca-cf7f-4f05-aa73-cb833fa90ad4"); uint v;
        if (PowerReadACValueIndex(IntPtr.Zero, ref from, ref s, ref k, out v) == 0) PowerWriteACValueIndex(IntPtr.Zero, ref to, ref s, ref k, v);
        if (PowerReadDCValueIndex(IntPtr.Zero, ref from, ref s, ref k, out v) == 0) PowerWriteDCValueIndex(IntPtr.Zero, ref to, ref s, ref k, v);
    }
    static Guid GetActive() {
        IntPtr p; int rc = PowerGetActiveScheme(IntPtr.Zero, out p);
        if (rc != 0) throw new InvalidOperationException("cannot read the active plan (error " + rc + ")");
        return Take(p);
    }
    // the name of the plan that is on, or that comes back afterwards; null when Windows does not say
    public static string PlanName() {
        if (Live.Demo) return Tx.T("saver.demo_plan");
        try {
            Guid g = Active && restore != Guid.Empty ? restore : GetActive(); int size = 512; var b = new byte[size];
            return PowerReadFriendlyName(IntPtr.Zero, ref g, IntPtr.Zero, IntPtr.Zero, b, ref size) == 0 && size > 2 ? Encoding.Unicode.GetString(b, 0, size).TrimEnd('\0') : null;
        } catch (InvalidOperationException) { return null; }
    }
    static Guid Take(IntPtr p) { try { return (Guid)Marshal.PtrToStructure(p, typeof(Guid)); } finally { LocalFree(p); } }
    static void Load() { if (File.Exists(File_)) { int m; Parse(File.ReadAllText(File_), out ultra, out restore, out m); manual = m; } }   // unreadable now: throws, and the loop tries again rather than make a second plan
    static void Store() { Directory.CreateDirectory(App.Dir); File.WriteAllText(File_, ultra + "|" + restore + "|" + manual); }
    static void Log(string s) { try { File.AppendAllText(Flush.LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  Ultra Saver " + s + "\r\n"); } catch (Exception) { /* the log is busy (a flush writes it too): losing a line must not stop a switch */ } }
}
