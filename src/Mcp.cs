using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

static class McpServer {
    const string Version = "1.1.3";
    const int MaxContext = 4000;
    static readonly string[] Protocols = { "2024-11-05", "2025-03-26", "2025-06-18", "2025-11-25" };

    static object Schema(Dictionary<string, object> properties, params string[] required) {
        var schema = new Dictionary<string, object> { { "type", "object" }, { "properties", properties }, { "additionalProperties", false } };
        if (required.Length > 0) schema["required"] = required;
        return schema;
    }

    static object Tool(string name, string description, object schema) {
        return new Dictionary<string, object> { { "name", name }, { "description", description }, { "inputSchema", schema } };
    }

    static readonly object[] Tools = {
        Tool("predict_next_prompt", "根据显式传入的对话摘录，用 Codex 账号额度（经本机 Magpie）起草用户下一句可能的提问。只返回草稿，不发送。会消耗少量额度。",
            Schema(new Dictionary<string, object> { { "context", new Dictionary<string, object> { { "type", "string" }, { "minLength", 1 }, { "maxLength", MaxContext } } } }, "context")),
        Tool("prediction_status", "查看 Tab 提示词预测的开关、模型、Magpie 连通性、桌面助手是否运行，以及设置和日志位置。不含任何密钥或对话内容。",
            Schema(new Dictionary<string, object>())),
        Tool("configure_predictor", "修改 Tab 提示词预测设置，只改传入的字段：enabled 开关；provider 选 magpie（本机反代，用 Codex 额度）或 custom（自定义 OpenAI 兼容接口）；model 为 Magpie 模型；base_url / custom_model 为自定义接口地址和模型。API Key 不能通过这里传，请用 open_settings 打开设置窗口填写。",
            Schema(new Dictionary<string, object> {
                { "enabled", new Dictionary<string, object> { { "type", "boolean" } } },
                { "provider", new Dictionary<string, object> { { "type", "string" }, { "enum", new[] { "magpie", "custom" } } } },
                { "model", new Dictionary<string, object> { { "type", "string" }, { "minLength", 1 }, { "maxLength", 120 } } },
                { "base_url", new Dictionary<string, object> { { "type", "string" }, { "maxLength", 300 } } },
                { "custom_model", new Dictionary<string, object> { { "type", "string" }, { "minLength", 1 }, { "maxLength", 120 } } },
                { "reasoning", new Dictionary<string, object> { { "type", "string" }, { "enum", new[] { "low", "medium" } } } },
                { "autostart", new Dictionary<string, object> { { "type", "boolean" } } } })),
        Tool("open_settings", "在用户桌面打开 Tab 提示词预测的设置窗口（切换 Magpie / 自定义接口、填写 Base URL 和 API Key、选择模型、测试连接）。",
            Schema(new Dictionary<string, object>())),
        Tool("start_tab_companion", "启动（或确认已在运行）Windows 桌面 Tab 助手：Codex 回复结束后在空输入框显示灰字建议，按 Tab 填入，Esc 忽略。",
            Schema(new Dictionary<string, object>()))
    };

    static bool CompanionRunning() {
        Mutex mutex;
        if (!Mutex.TryOpenExisting("Local\\TabPromptPredictorV1", out mutex)) return false;
        mutex.Dispose();
        return true;
    }

    static string StartCompanion() {
        if (CompanionRunning()) return "桌面 Tab 助手已在运行。";
        string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TabPredictor.exe");
        if (!File.Exists(exe)) throw new InvalidOperationException("找不到 TabPredictor.exe，请重新运行 install.ps1。");
        Process.Start(new ProcessStartInfo("explorer.exe", "\"" + exe + "\"") { UseShellExecute = false, CreateNoWindow = true });
        for (int attempt = 0; attempt < 30 && !CompanionRunning(); attempt++) Thread.Sleep(100);
        Log.Write("MCP 启动桌面助手");
        return CompanionRunning() ? "桌面 Tab 助手已启动。" : "已请求启动桌面 Tab 助手，请稍后用 prediction_status 确认。";
    }

    static string Status() {
        var settings = Settings.Load();
        var status = new Dictionary<string, object> {
            { "enabled", Settings.Flag(settings, "enabled") }, { "provider", Settings.Custom(settings) ? "custom" : "magpie" },
            { "model", Settings.ActiveModel(settings) }, { "reasoning", Settings.Custom(settings) ? Settings.CustomReasoning(settings) : Settings.Reasoning(settings) },
            { "autostart", Settings.Flag(settings, "autostart") },
            { "companion", CompanionRunning() ? "running" : "stopped" }, { "settings", Settings.FilePath }, { "log", Settings.LogPath }
        };
        if (Settings.Custom(settings)) {
            status["base_url"] = Settings.BaseUrl(settings);
            bool hasKey = false;
            try { hasKey = !String.IsNullOrEmpty(Credentials.Load(Settings.BaseUrl(settings))); } catch (ArgumentException) { }
            status["api_key_saved"] = hasKey;
        } else {
            status["magpie"] = Magpie.Alive(Settings.Port(settings)) ? "online" : "offline";
        }
        return Json.Create().Serialize(status);
    }

    static string Configure(IDictionary<string, object> args) {
        var changes = new Dictionary<string, object>();
        foreach (var pair in args) {
            string text = pair.Value as string;
            if ((pair.Key == "enabled" || pair.Key == "autostart") && pair.Value is bool) changes[pair.Key] = pair.Value;
            else if (pair.Key == "provider" && (text == "magpie" || text == "custom")) changes[pair.Key] = text;
            else if (pair.Key == "model" && !String.IsNullOrWhiteSpace(text)) changes["model"] = text.Trim();
            else if (pair.Key == "custom_model" && !String.IsNullOrWhiteSpace(text)) changes["customModel"] = text.Trim();
            else if (pair.Key == "base_url" && text != null) changes["baseUrl"] = Endpoint.Normalize(text);
            else if (pair.Key == "reasoning" && (text == "low" || text == "medium")) changes[pair.Key] = text;
            else throw new ArgumentException("参数无效：" + pair.Key);
        }
        Settings.SetMany(changes);
        return Status();
    }

    static string OpenSettings() {
        string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TabPredictor.exe");
        if (!File.Exists(exe)) throw new InvalidOperationException("找不到 TabPredictor.exe，请重新运行 install.ps1。");
        Process.Start(new ProcessStartInfo(exe, "--settings") { UseShellExecute = false });
        return "已在桌面打开设置窗口。API Key 请直接在窗口里填写，不要发到聊天里。";
    }

    static object Dispatch(IDictionary<string, object> message) {
        object id;
        if (!message.TryGetValue("id", out id) || id == null) return null;
        string method = Json.Text(message, "method");
        var parameters = Json.Map(message, "params") ?? new Dictionary<string, object>();
        object result;
        if (method == "initialize") {
            string requested = Json.Text(parameters, "protocolVersion");
            result = new Dictionary<string, object> {
                { "protocolVersion", Protocols.Contains(requested) ? requested : Protocols.Last() },
                { "serverInfo", new Dictionary<string, object> { { "name", "tab-prompt-predictor" }, { "version", Version } } },
                { "capabilities", new Dictionary<string, object> { { "tools", new Dictionary<string, object>() } } }
            };
            if (Settings.Flag(Settings.Load(), "autostart")) {
                try { StartCompanion(); } catch (Exception error) { Log.Write("自动启动桌面助手失败：" + error.Message); }
            }
        } else if (method == "ping") {
            result = new Dictionary<string, object>();
        } else if (method == "tools/list") {
            result = new Dictionary<string, object> { { "tools", Tools } };
        } else if (method == "tools/call") {
            string name = Json.Text(parameters, "name");
            var args = Json.Map(parameters, "arguments") ?? new Dictionary<string, object>();
            string text;
            bool failed = false;
            try {
                if (name == "predict_next_prompt") {
                    string context = Json.Text(args, "context");
                    if (String.IsNullOrWhiteSpace(context) || context.Length > MaxContext || args.Count != 1) throw new ArgumentException("请提供 1–" + MaxContext + " 个字符的 context。");
                    text = Magpie.Predict(context, Settings.Load()) ?? "这段对话没有明显的下一步。";
                } else if (name == "prediction_status" && args.Count == 0) {
                    text = Status();
                } else if (name == "configure_predictor") {
                    text = Configure(args);
                } else if (name == "start_tab_companion" && args.Count == 0) {
                    text = StartCompanion();
                } else if (name == "open_settings" && args.Count == 0) {
                    text = OpenSettings();
                } else {
                    return Error(id, -32602, "Unknown tool or invalid arguments");
                }
            } catch (Exception error) {
                text = error.Message;
                failed = true;
            }
            var content = new Dictionary<string, object> { { "content", new object[] { new Dictionary<string, object> { { "type", "text" }, { "text", text } } } } };
            if (failed) content["isError"] = true;
            result = content;
        } else {
            return Error(id, -32601, "Method not found");
        }
        return new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", id }, { "result", result } };
    }

    static object Error(object id, int code, string message) {
        return new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", id }, { "error", new Dictionary<string, object> { { "code", code }, { "message", message } } } };
    }

    static void Main(string[] argv) {
        var json = Json.Create();
        if (argv.Length == 2 && argv[0] == "--probe") {
            Console.OutputEncoding = new UTF8Encoding(false);
            var watch = Stopwatch.StartNew();
            var row = Chats.FindThread(argv[1]);
            Console.WriteLine("thread=" + (row == null ? "未找到" : row[0]) + "  " + watch.ElapsedMilliseconds + "ms");
            if (row == null) return;
            if (!File.Exists(row[1])) {
                Console.WriteLine("rollout=" + (File.Exists(row[1] + ".zst") ? "archived (.jsonl.zst)" : "missing") + "  poll=" + new Engine().Poll(argv[1], false, false).State);
                return;
            }
            var rollout = new Rollout(row[1]);
            rollout.Refresh();
            Console.WriteLine("running=" + rollout.Running + " completed=" + (rollout.Completed ?? "-") + " contextChars=" + rollout.Context.Length + "  " + watch.ElapsedMilliseconds + "ms");
            var poll = new Engine().Poll(argv[1], false, false);
            Console.WriteLine("poll=" + poll.State + "  " + watch.ElapsedMilliseconds + "ms");
            return;
        }
        var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
        string line;
        while ((line = input.ReadLine()) != null) {
            if (line.Trim().Length == 0) continue;
            object reply;
            try {
                var message = json.DeserializeObject(line) as IDictionary<string, object>;
                reply = message == null ? Error(null, -32600, "Invalid request") : Dispatch(message);
            } catch (ArgumentException) {
                reply = Error(null, -32700, "Parse error");
            } catch (Exception error) {
                Log.Write("MCP 内部错误：" + error.Message);
                reply = Error(null, -32603, "Internal error");
            }
            if (reply != null) output.WriteLine(json.Serialize(reply));
        }
    }
}
