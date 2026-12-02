using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed class SettingsForm : Form {
    static readonly Color Accent = Color.FromArgb(16, 163, 127);
    static readonly Color Muted = Color.FromArgb(96, 96, 96);
    static readonly Color Danger = Color.FromArgb(196, 43, 28);
    readonly CheckBox enabled = new CheckBox { Text = "自动预测（Codex 回复结束后显示灰字建议）", AutoSize = true };
    readonly CheckBox autostart = new CheckBox { Text = "Codex 加载插件时自动启动桌面助手", AutoSize = true };
    readonly RadioButton magpie = new RadioButton { Text = "Magpie 本机反代（使用你的 Codex 账号额度，不需要 Key）", AutoSize = true };
    readonly RadioButton custom = new RadioButton { Text = "自定义 OpenAI 兼容接口（中转站 / 其他反代 / 官方 API）", AutoSize = true };
    readonly NumericUpDown port = new NumericUpDown { Minimum = 0, Maximum = 65535, Width = 120 };
    readonly ComboBox magpieModel = new ComboBox { Width = 320 };
    readonly ComboBox magpieReasoning = new ComboBox { Width = 120, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly TextBox baseUrl = new TextBox { Width = 420 };
    readonly TextBox apiKey = new TextBox { Width = 420, UseSystemPasswordChar = true };
    readonly CheckBox showKey = new CheckBox { Text = "显示", AutoSize = true };
    readonly ComboBox customModel = new ComboBox { Width = 320 };
    readonly ComboBox customReasoning = new ComboBox { Width = 120, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly Button fetchMagpie = new Button { Text = "获取模型列表", AutoSize = true };
    readonly Button fetchCustom = new Button { Text = "获取模型列表", AutoSize = true };
    readonly Button test = new Button { Text = "测试连接", AutoSize = true, MinimumSize = new Size(110, 34) };
    readonly Button save = new Button { Text = "保存", AutoSize = true, MinimumSize = new Size(96, 34) };
    readonly Button cancel = new Button { Text = "取消", AutoSize = true, MinimumSize = new Size(96, 34) };
    readonly Label status = new Label { AutoSize = true, MaximumSize = new Size(600, 0), ForeColor = Muted };
    readonly GroupBox magpieGroup = new GroupBox { Text = "Magpie", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(12, 8, 12, 10), Margin = new Padding(0, 8, 0, 0) };
    readonly GroupBox customGroup = new GroupBox { Text = "自定义接口", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(12, 8, 12, 10), Margin = new Padding(0, 8, 0, 0) };
    bool hasSavedKey;

    public SettingsForm() {
        Text = "Tab 提示词预测 · 设置";
        Font = new Font("Microsoft YaHei UI", 9.5f);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16, 12, 16, 12);
        ShowIcon = false;

        magpieModel.Items.AddRange(Settings.Models);
        magpieReasoning.Items.AddRange(new object[] { "low", "medium" });
        customReasoning.Items.AddRange(new object[] { "不发送", "low", "medium" });
        AcceptButton = save; CancelButton = cancel;

        var root = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Location = new Point(16, 12) };
        root.Controls.Add(Heading("常规"));
        root.Controls.Add(enabled);
        root.Controls.Add(autostart);
        root.Controls.Add(Heading("预测接口"));
        root.Controls.Add(magpie);
        root.Controls.Add(custom);

        var magpieGrid = Grid();
        Row(magpieGrid, "端口", port, Help("0 = 自动读取 Magpie 设置，默认 3425"));
        Row(magpieGrid, "模型", Inline(magpieModel, fetchMagpie), null);
        Row(magpieGrid, "推理强度", magpieReasoning, Help("low 更快更省；medium 更准但更慢"));
        magpieGroup.Controls.Add(magpieGrid);
        root.Controls.Add(magpieGroup);

        var customGrid = Grid();
        Row(customGrid, "Base URL", baseUrl, Help("填到 /v1 为止，例如 https://api.example.com/v1；本机反代可用 http://127.0.0.1:端口/v1"));
        Row(customGrid, "API Key", Inline(apiKey, showKey), Help("保存在 Windows 凭据管理器，按地址区分，不写进配置文件"));
        Row(customGrid, "模型 ID", Inline(customModel, fetchCustom), Help("例如 gpt-4o-mini、deepseek-chat，或中转站给的模型名"));
        Row(customGrid, "推理强度", customReasoning, Help("普通模型选“不发送”；推理模型可选 low"));
        customGroup.Controls.Add(customGrid);
        root.Controls.Add(customGroup);

        root.Controls.Add(status);
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = false, Size = new Size(600, 46), Margin = new Padding(0, 12, 0, 0) };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(save);
        buttons.Controls.Add(test);
        root.Controls.Add(buttons);
        Controls.Add(root);

        magpie.CheckedChanged += (sender, args) => Toggle();
        custom.CheckedChanged += (sender, args) => Toggle();
        showKey.CheckedChanged += (sender, args) => apiKey.UseSystemPasswordChar = !showKey.Checked;
        baseUrl.Leave += (sender, args) => RefreshKeyHint();
        test.Click += async (sender, args) => await Run("正在测试…", () => { var settings = Draft(); string key = KeyInput(); return () => Magpie.Test(settings, key); });
        fetchMagpie.Click += async (sender, args) => await FetchModels(magpieModel);
        fetchCustom.Click += async (sender, args) => await FetchModels(customModel);
        save.Click += (sender, args) => Save();
        cancel.Click += (sender, args) => Close();
        LoadValues();
    }

    static Label Heading(string text) {
        return new Label { Text = text, AutoSize = true, Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold), Margin = new Padding(0, 10, 0, 4) };
    }

    static Label Help(string text) { return new Label { Text = text, AutoSize = true, ForeColor = Muted, MaximumSize = new Size(440, 0), Margin = new Padding(3, 2, 3, 6) }; }

    static TableLayoutPanel Grid() {
        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Location = new Point(12, 26), Margin = new Padding(0) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        return grid;
    }

    static void Row(TableLayoutPanel grid, string label, Control field, Control help) {
        var name = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Top, Margin = new Padding(0, 7, 6, 0) };
        name.Click += (sender, args) => field.Focus();
        var cell = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 2) };
        cell.Controls.Add(field);
        if (help != null) cell.Controls.Add(help);
        grid.Controls.Add(name);
        grid.Controls.Add(cell);
    }

    static Control Inline(params Control[] controls) {
        var line = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        foreach (var control in controls) { control.Margin = new Padding(3, 3, 6, 3); line.Controls.Add(control); }
        return line;
    }

    static void Pick(ComboBox box, string value, string fallback) {
        string chosen = String.IsNullOrEmpty(value) ? fallback : value;
        int index = box.Items.IndexOf(chosen);
        if (box.DropDownStyle == ComboBoxStyle.DropDownList) box.SelectedIndex = Math.Max(0, index);
        else box.Text = chosen;
    }

    void LoadValues() {
        var settings = Settings.Load();
        enabled.Checked = Settings.Flag(settings, "enabled");
        autostart.Checked = Settings.Flag(settings, "autostart");
        magpie.Checked = !Settings.Custom(settings);
        custom.Checked = Settings.Custom(settings);
        port.Value = Math.Max(0, Math.Min(65535, Settings.Port(settings)));
        Pick(magpieModel, Settings.Model(settings), Settings.Models[0]);
        Pick(magpieReasoning, Settings.Reasoning(settings), "low");
        baseUrl.Text = Settings.BaseUrl(settings);
        Pick(customModel, Settings.CustomModel(settings), "");
        Pick(customReasoning, Settings.CustomReasoning(settings), "不发送");
        RefreshKeyHint();
        Toggle();
    }

    void RefreshKeyHint() {
        hasSavedKey = false;
        try { hasSavedKey = baseUrl.Text.Trim().Length > 0 && !String.IsNullOrEmpty(Credentials.Load(baseUrl.Text)); } catch (ArgumentException) { }
        SetCue(apiKey, hasSavedKey ? "已保存（留空表示不修改）" : "sk-…");
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, string lParam);
    static void SetCue(TextBox box, string cue) { SendMessage(box.Handle, 0x1501, new IntPtr(1), cue); }

    void Toggle() {
        magpieGroup.Enabled = magpie.Checked;
        customGroup.Enabled = custom.Checked;
    }

    string KeyInput() { return apiKey.Text.Trim().Length > 0 ? apiKey.Text.Trim() : null; }

    Dictionary<string, object> Draft() {
        var values = new Dictionary<string, object> {
            { "enabled", enabled.Checked }, { "autostart", autostart.Checked }, { "provider", custom.Checked ? "custom" : "magpie" },
            { "port", (int)port.Value }, { "model", magpieModel.Text.Trim() }, { "reasoning", magpieReasoning.Text },
            { "baseUrl", baseUrl.Text.Trim() }, { "customModel", customModel.Text.Trim() },
            { "customReasoning", customReasoning.SelectedIndex <= 0 ? "" : customReasoning.Text }
        };
        if (custom.Checked) values["baseUrl"] = Endpoint.Normalize(baseUrl.Text);
        var settings = Settings.Load();
        foreach (var pair in values) settings[pair.Key] = pair.Value;
        return settings;
    }

    void Report(string text, bool ok) {
        status.ForeColor = ok ? Accent : Danger;
        status.Text = text;
    }

    async Task Run(string busy, Func<Func<string>> prepare) {
        SetBusy(true);
        status.ForeColor = Muted;
        status.Text = busy;
        try {
            var work = prepare();
            string result = await Task.Run(work);
            Report(result, true);
        } catch (Exception error) {
            Report(error.Message, false);
        } finally { SetBusy(false); }
    }

    async Task FetchModels(ComboBox box) {
        string[] models = null;
        await Run("正在获取模型列表…", () => {
            var settings = Draft();
            string key = KeyInput();
            return () => {
                models = Magpie.ListModels(settings, key);
                return models.Length == 0 ? "接口没有返回模型列表，请手动填写模型 ID。" : "获取到 " + models.Length + " 个模型，可在下拉框里选择。";
            };
        });
        if (models != null && models.Length > 0) {
            string current = box.Text;
            box.Items.Clear();
            box.Items.AddRange(models.Cast<object>().ToArray());
            box.Text = current;
            box.DroppedDown = true;
        }
    }

    void SetBusy(bool busy) {
        foreach (var button in new[] { test, save, fetchMagpie, fetchCustom }) button.Enabled = !busy;
        UseWaitCursor = busy;
    }

    void Save() {
        try {
            var settings = Draft();
            if (custom.Checked) {
                if (Settings.CustomModel(settings).Length == 0) throw new ArgumentException("请填写模型 ID。");
                string key = KeyInput();
                if (key != null) Credentials.Save(Settings.BaseUrl(settings), key);
                else if (String.IsNullOrEmpty(Credentials.Load(Settings.BaseUrl(settings)))) throw new ArgumentException("请填写 API Key。");
            } else if (Settings.Model(settings).Length == 0) throw new ArgumentException("请选择 Magpie 模型。");
            var changed = new Dictionary<string, object>();
            foreach (var key in new[] { "enabled", "autostart", "provider", "port", "model", "reasoning", "baseUrl", "customModel", "customReasoning" }) changed[key] = settings[key];
            Settings.SetMany(changed);
            Log.Write("设置窗口已保存（接口：" + (custom.Checked ? "自定义" : "Magpie") + "）");
            DialogResult = DialogResult.OK;
            Close();
        } catch (Exception error) {
            Report(error.Message, false);
        }
    }
}
