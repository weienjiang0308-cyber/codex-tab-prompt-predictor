using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

static class Native {
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] public static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint count, Input[] inputs, int size);
    [StructLayout(LayoutKind.Sequential)] public struct KeyInfo { public uint Vk, Scan, Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] public struct MouseInput { public int X, Y; public uint Data, Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] public struct KeyboardInput { public ushort Vk, Scan; public uint Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Explicit)] public struct InputUnion { [FieldOffset(0)] public MouseInput Mouse; [FieldOffset(0)] public KeyboardInput Keyboard; }
    [StructLayout(LayoutKind.Sequential)] public struct Input { public uint Type; public InputUnion Data; }

    public static void TypeText(string text) {
        var inputs = new List<Input>();
        foreach (char unit in text) {
            foreach (uint flags in new uint[] { 4, 4 | 2 }) {
                var input = new Input { Type = 1 };
                input.Data.Keyboard = new KeyboardInput { Vk = 0, Scan = unit, Flags = flags };
                inputs.Add(input);
            }
        }
        for (int index = 0; index < inputs.Count; index += 64) {
            var batch = inputs.Skip(index).Take(64).ToArray();
            SendInput((uint)batch.Length, batch, Marshal.SizeOf(typeof(Input)));
            Thread.Sleep(4);
        }
    }
}

sealed class Snapshot {
    public IntPtr Window;
    public string Title;
    public AutomationElement Edit;
    public bool Empty, Focused, OtherFocused;
    public Rectangle Box;
    public int LineHeight;
    public string Family = "Segoe UI";
    public double Points = 10.5;
}

sealed class Predictor : Form {
    static readonly string[] Hosts = { "ChatGPT", "Codex" };
    const int TypingQuietMs = 1200;
    readonly EventWaitHandle stop;
    readonly Engine engine = new Engine();
    readonly GhostWindow ghost = new GhostWindow();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly HashSet<string> finished = new HashSet<string>();
    readonly Native.HookProc hookProc;
    IntPtr hook;
    volatile string pollTitle;
    volatile bool pollPredict, forceNext, closing;
    volatile bool ghostVisible, swallowTabUp;
    IntPtr ghostTarget;
    long typedAt = -TypingQuietMs;
    bool reading;
    Snapshot snap;
    string draft, draftTurn, draftTitle, lastState, lastProblem;
    AutomationElement cachedEdit;
    IntPtr cachedWindow;
    long cachedAt;
    ToolStripMenuItem enabledItem;
    SettingsForm settingsWindow;

    public Predictor(EventWaitHandle stopEvent) : this(stopEvent, false) { }

    Predictor(EventWaitHandle stopEvent, bool demo) {
        stop = stopEvent;
        ShowInTaskbar = false;
        if (demo) return;
        hookProc = OnKey;
        BuildTray();
        timer.Interval = 150;
        timer.Tick += (sender, args) => Tick();
        timer.Start();
        hook = Native.SetWindowsHookEx(13, hookProc, Native.GetModuleHandle(null), 0);
        Log(hook == IntPtr.Zero ? "键盘钩子安装失败" : "桌面助手启动：" + Application.ExecutablePath);
        new Thread(PollLoop) { IsBackground = true, Name = "poll" }.Start();
        Application.ApplicationExit += (sender, args) => {
            closing = true;
            timer.Stop();
            if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
            ghost.Dispose();
            tray.Visible = false;
            tray.Dispose();
        };
    }

    static Icon MakeIcon() {
        using (var bitmap = new Bitmap(32, 32)) {
            using (var graphics = Graphics.FromImage(bitmap)) {
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                graphics.Clear(Color.Transparent);
                using (var brush = new SolidBrush(Color.FromArgb(16, 163, 127))) graphics.FillEllipse(brush, 1, 1, 30, 30);
                using (var pen = new Pen(Color.White, 3.2f)) {
                    graphics.DrawLine(pen, 8, 16, 21, 16);
                    graphics.DrawLine(pen, 16, 10, 22, 16);
                    graphics.DrawLine(pen, 16, 22, 22, 16);
                    graphics.DrawLine(pen, 24, 9, 24, 23);
                }
            }
            return Icon.FromHandle(bitmap.GetHicon());
        }
    }

    void BuildTray() {
        tray.Icon = MakeIcon();
        tray.Text = "Tab 提示词预测 · 启动中";
        var menu = new ContextMenuStrip();
        var open = new ToolStripMenuItem("设置（接口 / API Key / 模型）…", null, (sender, args) => OpenSettings());
        open.Font = new Font(open.Font, FontStyle.Bold);
        menu.Items.Add(open);
        enabledItem = new ToolStripMenuItem("自动预测", null, (sender, args) => { SetSetting("enabled", !Settings.Flag(Settings.Load(), "enabled")); RefreshMenu(); });
        menu.Items.Add(enabledItem);
        menu.Items.Add("重新预测当前聊天", null, (sender, args) => { if (draftTurn != null) finished.Remove(draftTurn); draft = null; forceNext = true; });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("打开日志", null, (sender, args) => { if (File.Exists(Settings.LogPath)) Process.Start("notepad.exe", "\"" + Settings.LogPath + "\""); });
        menu.Items.Add("打开设置文件夹", null, (sender, args) => { Directory.CreateDirectory(Settings.Dir); Process.Start("explorer.exe", "\"" + Settings.Dir + "\""); });
        menu.Items.Add("退出", null, (sender, args) => Application.Exit());
        menu.Opening += (sender, args) => RefreshMenu();
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += (sender, args) => OpenSettings();
        tray.Visible = true;
    }

    void OpenSettings() {
        if (settingsWindow != null && !settingsWindow.IsDisposed) { settingsWindow.Activate(); return; }
        settingsWindow = new SettingsForm();
        settingsWindow.FormClosed += (sender, args) => {
            if (settingsWindow.DialogResult == DialogResult.OK) draft = null;
            settingsWindow = null;
        };
        settingsWindow.Show();
        settingsWindow.Activate();
    }

    void SetSetting(string key, object value) {
        try { Settings.Set(key, value); } catch (Exception error) { Log("设置保存失败：" + error.Message); return; }
        draft = null;
        Log("设置已更新：" + key);
    }

    void RefreshMenu() {
        enabledItem.Checked = Settings.Flag(Settings.Load(), "enabled");
    }

    static void Log(string message) { global::Log.Write(message); }

    void Status(string text) {
        string value = "Tab 提示词预测 · " + text;
        tray.Text = value.Length > 63 ? value.Substring(0, 63) : value;
    }

    void PollLoop() {
        while (!closing) {
            string title = pollTitle;
            if (String.IsNullOrEmpty(title)) { Thread.Sleep(300); continue; }
            try {
                bool force = forceNext;
                forceNext = false;
                var result = engine.Poll(title, pollPredict || force, force);
                if (!closing && IsHandleCreated) BeginInvoke(new Action(() => OnWorker(title, result)));
            } catch (Exception error) {
                if (!closing && IsHandleCreated) BeginInvoke(new Action(() => OnWorker(title, new PollResult("error") { Message = error.Message })));
                Thread.Sleep(2000);
            }
            Thread.Sleep(350);
        }
    }

    void OnWorker(string title, PollResult result) {
        if (snap == null || snap.Title != title) return;
        string state = result.State;
        if (state == "ready") {
            draft = result.Draft;
            draftTurn = result.Turn;
            draftTitle = title;
        } else {
            draft = null;
        }
        string problem = result.Message;
        if (state != lastState || problem != lastProblem) {
            Log("状态：" + state + (problem != null ? "（" + problem + "）" : ""));
            lastState = state;
            lastProblem = problem;
        }
        if (!ghostVisible) {
            Status(state == "ready" ? "建议已就绪" : state == "predicting" ? "正在预测…" : state == "running" ? "等待回复结束" :
                   state == "skip" ? "本轮没有建议" : state == "no_chat" ? "未匹配到聊天" : state == "disabled" ? "已暂停" :
                   state == "error" ? "出错：" + (problem ?? "未知") : "待命");
        }
    }

    static bool IsComposer(AutomationElement element) {
        if (element == null) return false;
        var current = element.Current;
        return current.ControlType == ControlType.Edit && current.IsEnabled && !current.IsOffscreen && !current.IsPassword
            && (current.ClassName ?? "").Split(' ').Contains("ProseMirror");
    }

    AutomationElement FindComposer(IntPtr hwnd, AutomationElement focused) {
        if (IsComposer(focused)) return focused;
        long now = clock.ElapsedMilliseconds;
        if (cachedEdit != null && cachedWindow == hwnd && now - cachedAt < 2000) {
            try { if (IsComposer(cachedEdit)) return cachedEdit; } catch (ElementNotAvailableException) { }
        }
        var root = AutomationElement.FromHandle(hwnd);
        var edits = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ClassNameProperty, "ProseMirror"))
            .Cast<AutomationElement>().Where(IsComposer).ToArray();
        cachedEdit = edits.OrderByDescending(edit => edit.Current.BoundingRectangle.Bottom).FirstOrDefault();
        cachedWindow = hwnd;
        cachedAt = now;
        return cachedEdit;
    }

    static bool IsEmpty(AutomationElement edit) {
        object pattern;
        if (!edit.TryGetCurrentPattern(ValuePattern.Pattern, out pattern)) return false;
        var value = (ValuePattern)pattern;
        if (value.Current.IsReadOnly) return false;
        string raw = (value.Current.Value ?? "").Trim();
        if (raw.Length == 0) return true;
        string hint = (edit.Current.Name ?? "").Trim();
        if (raw != hint) return false;
        var child = TreeWalker.RawViewWalker.GetFirstChild(edit);
        return child != null && (child.Current.ClassName ?? "").Contains("placeholder");
    }

    Snapshot Read() { return Read(Native.GetForegroundWindow()); }

    Snapshot Read(IntPtr hwnd) {
        if (hwnd == IntPtr.Zero) return null;
        uint pid;
        Native.GetWindowThreadProcessId(hwnd, out pid);
        try { using (var process = Process.GetProcessById((int)pid)) if (!Hosts.Contains(process.ProcessName, StringComparer.OrdinalIgnoreCase)) return null; } catch (ArgumentException) { return null; }
        AutomationElement focused = null;
        try { focused = AutomationElement.FocusedElement; } catch { }
        var edit = FindComposer(hwnd, focused);
        if (edit == null) return null;
        var root = AutomationElement.FromHandle(hwnd);
        var walker = TreeWalker.ControlViewWalker;
        string title = null;
        for (var node = walker.GetParent(edit); node != null && !Automation.Compare(node, root); node = walker.GetParent(node)) {
            if (title == null && node.Current.ControlType == ControlType.Document) title = node.Current.Name;
        }
        if (String.IsNullOrWhiteSpace(title)) return null;
        var snapshot = new Snapshot { Window = hwnd, Title = title.Trim(), Edit = edit };
        snapshot.Focused = edit.Current.HasKeyboardFocus;
        if (!snapshot.Focused && focused != null) {
            var info = focused.Current;
            snapshot.OtherFocused = info.ControlType == ControlType.Edit || info.ControlType == ControlType.ComboBox || info.IsPassword;
        }
        snapshot.Empty = IsEmpty(edit);
        var bounds = edit.Current.BoundingRectangle;
        snapshot.Box = new Rectangle((int)Math.Round(bounds.Left), (int)Math.Round(bounds.Top), (int)Math.Round(bounds.Width), (int)Math.Round(bounds.Height));
        if (snapshot.Empty) {
            var box = edit.Current.BoundingRectangle;
            var child = TreeWalker.RawViewWalker.GetFirstChild(edit);
            if (child != null) {
                var line = child.Current.BoundingRectangle;
                if (!line.IsEmpty && line.Height >= 8 && line.Height <= box.Height) snapshot.LineHeight = (int)Math.Round(line.Height);
            }
            object pattern;
            if (edit.TryGetCurrentPattern(TextPattern.Pattern, out pattern)) {
                var range = ((TextPattern)pattern).DocumentRange;
                var font = range.GetAttributeValue(TextPattern.FontNameAttribute) as string;
                var size = range.GetAttributeValue(TextPattern.FontSizeAttribute);
                if (!String.IsNullOrWhiteSpace(font)) snapshot.Family = font;
                if (size is double && (double)size >= 6 && (double)size <= 40) snapshot.Points = (double)size;
            }
        }
        return snapshot;
    }

    static Color Sample(int x, int y) {
        using (var pixel = new Bitmap(1, 1)) {
            using (var graphics = Graphics.FromImage(pixel)) graphics.CopyFromScreen(x, y, 0, 0, new Size(1, 1));
            return pixel.GetPixel(0, 0);
        }
    }

    void HideGhost() {
        if (ghostVisible) Status("待命");
        ghostVisible = false;
        ghost.Conceal();
    }

    void ShowGhost(Snapshot view) {
        double scale = 1;
        try { uint dpi = Native.GetDpiForWindow(view.Window); if (dpi >= 72) scale = dpi / 96.0; } catch (EntryPointNotFoundException) { }
        float pixels = (float)(view.Points * 96 / 72 * scale);
        int lineHeight = view.LineHeight > 0 ? view.LineHeight : (int)Math.Ceiling(pixels * 1.45);
        int caret = Math.Max(2, (int)Math.Round(2 * scale));
        lineHeight = Math.Min(view.Box.Height, lineHeight);
        var bounds = new Rectangle(view.Box.Left + caret, view.Box.Top, view.Box.Width - caret, Math.Max(lineHeight, Math.Min(view.Box.Height, lineHeight * 6)));
        if (bounds.Width < 40 || bounds.Height < 8) { HideGhost(); return; }
        bool resample = !ghost.Painted;
        Color paper = resample ? Sample(view.Box.Right - 3, view.Box.Top + lineHeight / 2) : Color.Empty;
        ghost.Present(bounds, lineHeight, draft, paper, view.Family, pixels, resample);
        if (!ghostVisible) { Status("建议已显示 · Tab 采纳，Esc 忽略"); Log("显示建议"); }
        if (resample) Log("浮层 bounds=" + bounds + " paper=" + paper.R + "," + paper.G + "," + paper.B + " font=" + view.Family + " " + pixels.ToString("0.0") + "px dpi=" + (int)(scale * 96));
        ghostVisible = true;
        ghostTarget = view.Window;
    }

    static void Demo(string png, EventWaitHandle stopEvent) {
        using (var app = new Predictor(stopEvent, true)) {
            var handle = app.Handle;
            IntPtr hwnd = Process.GetProcessesByName("ChatGPT").Concat(Process.GetProcessesByName("Codex"))
                .Select(process => process.MainWindowHandle).FirstOrDefault(window => window != IntPtr.Zero);
            var view = app.Read(hwnd);
            if (view == null) { Log("演示：没找到 Codex 输入框"); return; }
            Log("演示：title=" + view.Title + " empty=" + view.Empty + " focused=" + view.Focused + " box=" + view.Box + " line=" + view.LineHeight);
            app.draft = "这是一条演示灰字建议，按 Tab 填入";
            app.ShowGhost(view);
            var until = DateTime.UtcNow.AddMilliseconds(1500);
            while (DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(20); }
            var area = Rectangle.Inflate(view.Box, 40, 30);
            using (var shot = new Bitmap(area.Width, area.Height)) {
                using (var graphics = Graphics.FromImage(shot)) graphics.CopyFromScreen(area.Location, Point.Empty, area.Size);
                shot.Save(png, System.Drawing.Imaging.ImageFormat.Png);
            }
            app.HideGhost();
        }
    }

    async void Tick() {
        if (stop.WaitOne(0)) { Application.Exit(); return; }
        if (closing || reading) return;
        reading = true;
        try {
            Snapshot view = null;
            try { view = await Task.Run(() => Read()); } catch (ElementNotAvailableException) { } catch (COMException) { }
            snap = view;
            pollTitle = view == null ? null : view.Title;
            pollPredict = view != null && view.Empty;
            if (view != null && draftTitle != null && view.Title != draftTitle) draft = null;
            bool want = view != null && draft != null && view.Empty && !view.OtherFocused && !finished.Contains(draftTurn)
                && clock.ElapsedMilliseconds - Interlocked.Read(ref typedAt) > TypingQuietMs && Native.GetForegroundWindow() == view.Window;
            if (want) ShowGhost(view); else HideGhost();
        } catch (Exception error) {
            HideGhost();
            Log("刷新失败：" + error.GetType().Name + " " + error.Message);
        } finally { reading = false; }
    }

    void Finish(string turn) {
        if (turn == null) return;
        finished.Add(turn);
        if (finished.Count > 512) finished.Clear();
    }

    void Accept() {
        var view = snap;
        string text = draft, turn = draftTurn;
        if (view == null || text == null) return;
        Finish(turn);
        HideGhost();
        Log("采纳建议");
        Task.Run(() => {
            try {
                if (!view.Edit.Current.HasKeyboardFocus) { view.Edit.SetFocus(); Thread.Sleep(80); }
                if (Native.GetForegroundWindow() != view.Window || !IsEmpty(view.Edit)) return;
                Native.TypeText(text);
            } catch (Exception error) { Log("填入失败：" + error.Message); }
        });
    }

    void Dismiss() { Finish(draftTurn); HideGhost(); Log("忽略建议"); }

    static bool Held(int key) { return Native.GetAsyncKeyState(key) < 0; }

    static bool Modifier(uint key) { return key == 0x10 || key == 0x11 || key == 0x12 || (key >= 0xA0 && key <= 0xA5) || key == 0x5B || key == 0x5C || key == 0x14; }

    IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam) {
        if (code >= 0) {
            var info = (Native.KeyInfo)Marshal.PtrToStructure(lParam, typeof(Native.KeyInfo));
            int message = wParam.ToInt32();
            bool down = message == 0x100 || message == 0x104, up = message == 0x101 || message == 0x105;
            if ((info.Flags & 0x10) == 0) {
                if (up && info.Vk == 9 && swallowTabUp) { swallowTabUp = false; return new IntPtr(1); }
                if (down && !Modifier(info.Vk)) {
                    var foreground = Native.GetForegroundWindow();
                    if (ghostVisible && foreground == ghostTarget) {
                        if (info.Vk == 9 && !Held(0x10) && !Held(0x11) && !Held(0x12) && !Held(0x5B) && !Held(0x5C)) {
                            swallowTabUp = true;
                            BeginInvoke(new Action(Accept));
                            return new IntPtr(1);
                        }
                        if (info.Vk == 0x1B) BeginInvoke(new Action(Dismiss));
                        else { Interlocked.Exchange(ref typedAt, clock.ElapsedMilliseconds); BeginInvoke(new Action(HideGhost)); }
                    } else {
                        var view = snap;
                        if (view != null && foreground == view.Window) Interlocked.Exchange(ref typedAt, clock.ElapsedMilliseconds);
                    }
                }
            }
        }
        return Native.CallNextHookEx(hook, code, wParam, lParam);
    }

    [STAThread]
    static void Main(string[] args) {
        if (args.Length == 2 && args[0] == "--demo") {
            try { if (!Native.SetProcessDpiAwarenessContext(new IntPtr(-4))) Native.SetProcessDPIAware(); } catch (EntryPointNotFoundException) { Native.SetProcessDPIAware(); }
            using (var stopEvent = new EventWaitHandle(false, EventResetMode.ManualReset)) Demo(args[1], stopEvent);
            return;
        }
        if (args.Length == 1 && args[0] == "--settings") {
            Application.EnableVisualStyles();
            Application.Run(new SettingsForm());
            return;
        }
        if (args.Length == 1 && args[0] == "--stop") {
            try { using (var signal = EventWaitHandle.OpenExisting("Local\\TabPromptPredictorStop")) signal.Set(); } catch (WaitHandleCannotBeOpenedException) { }
            return;
        }
        using (var mutex = new Mutex(false, "Local\\TabPromptPredictorV1")) {
            try { if (!mutex.WaitOne(0)) return; } catch (AbandonedMutexException) { }
            using (var stopEvent = new EventWaitHandle(false, EventResetMode.ManualReset, "Local\\TabPromptPredictorStop")) {
                stopEvent.Reset();
                try { if (!Native.SetProcessDpiAwarenessContext(new IntPtr(-4))) Native.SetProcessDPIAware(); } catch (EntryPointNotFoundException) { Native.SetProcessDPIAware(); }
                Application.EnableVisualStyles();
                using (var app = new Predictor(stopEvent)) {
                    var handle = app.Handle;
                    Application.Run();
                }
            }
        }
    }
}
