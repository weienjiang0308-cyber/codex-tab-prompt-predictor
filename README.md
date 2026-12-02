# Tab 提示词预测（Codex 插件）

Codex 回复结束、输入框为空时，输入框里会出现一行以绿色 ✦ 开头、末尾带 `Tab` 标签的灰字建议，预测你下一句可能会问什么：

- **Tab**：把建议填进输入框（不会自动发送）。
- **Esc**：忽略本轮建议。
- **直接打字**：灰字立即隐藏；清空输入框并停顿约 1.2 秒后会重新出现。

纯 C# 原生实现，用 Windows 自带的 .NET Framework 和 `winsqlite3.dll`，**不需要 Python、Node 或任何运行库**。

## 安装

### 需要

- Windows 10 / 11（x64）
- Codex 桌面版
- 一个预测接口，二选一：
  - **Magpie**（本机反代，已登录 Codex 账号，用你自己的 Codex 额度，不需要 Key）；
  - **任意 OpenAI 兼容接口**：中转站、自建反代或官方 API，需要 Base URL + API Key + 模型 ID。

### 步骤

1. 打开 [Releases](https://github.com/weienjiang0308-cyber/codex-tab-prompt-predictor/releases/latest)，下载 **Source code (zip)**，解压到一个长期保留的文件夹（不要放在临时目录或下载后就删）。也可以 `git clone https://github.com/weienjiang0308-cyber/codex-tab-prompt-predictor.git`。
2. 先打开 Codex 桌面版，再双击 `install.cmd`（或在 PowerShell 里运行 `powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1`）。Windows 自带的 PowerShell 5.1 和 PowerShell 7 都可以，不需要管理员权限。
3. 重启 Codex。右键托盘里的绿色图标 → **设置**，选择接口并点 **测试连接**。

安装脚本会：用系统自带的 `csc.exe` 编译两个小程序 → 把本仓库注册成 Codex 本地插件市场并安装插件 → 创建开机自启项 → 启动桌面助手。

### 卸载

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\uninstall.ps1
```

设置和日志保留在 `%LOCALAPPDATA%\TabPromptPredictor\`；API Key 在 Windows 凭据管理器里，条目名以 `TabPromptPredictor/` 开头，可手动删除。

## 设置与接口

双击托盘图标，或右键 → **设置（接口 / API Key / 模型）**；也可以在 Codex 里说“打开 Tab 预测设置”。

| 接口 | 要填什么 | 说明 |
| --- | --- | --- |
| Magpie 本机反代 | 端口（0 = 自动）、模型、推理强度 | Magpie 在本机把请求转发到你登录的 Codex 账号，所以用的是 Codex 额度，不需要 Key |
| 自定义 OpenAI 兼容接口 | Base URL、API Key、模型 ID、推理强度（可不发送） | 中转站 / 反代 / 官方 API 都行，只要支持 `POST {Base URL}/chat/completions` |

**反代是怎么接入的？** 反代（或中转站）本质上就是一个兼容 OpenAI 格式的 HTTP 接口：它给你一个地址和一个 Key，你把请求发过去，它再转发给真正的模型。所以接入只需要三样东西：

1. **Base URL**：填到 `/v1` 为止，例如 `https://api.example.com/v1`。不小心多填了 `/chat/completions` 会自动去掉。远程地址必须是 HTTPS；本机反代可以用 `http://127.0.0.1:端口/v1`。
2. **API Key**：反代或中转站后台生成的 Key（通常是 `sk-` 开头）。保存在 Windows 凭据管理器里，按地址分开存，不会写进配置文件，也不能通过聊天传给插件。
3. **模型 ID**：对方支持的模型名。可以点 **获取模型列表**（调用 `GET {Base URL}/models`），也可以手动填。

点 **测试连接** 会用一段示例对话真实请求一次，并显示耗时和样例建议。

## MCP 工具

| 工具 | 作用 |
| --- | --- |
| `prediction_status` | 当前接口、模型、开关、桌面助手是否运行、Magpie 是否在线 / Key 是否已保存（不显示 Key） |
| `configure_predictor` | 修改 `enabled`、`provider`（magpie / custom）、`model`、`base_url`、`custom_model`、`reasoning`、`autostart` |
| `open_settings` | 在桌面打开设置窗口 |
| `start_tab_companion` | 启动桌面助手（Codex 加载插件时也会自动拉起） |
| `predict_next_prompt` | 根据给定摘录起草下一句提问 |

## 隐私与用量

- 每轮回复结束后最多请求一次（失败 20 秒后最多重试一次），只发送当前聊天最近 4 条可见消息（≤ 4000 字符），发送前会脱敏常见的密钥、Token 和密码。
- 只有输入框为空时才会触发预测；你已经开始打字的那一轮不会请求。
- 日志只记录状态，不记录对话内容。
- 生成建议会消耗少量额度，不论你最后有没有采纳。

## 工作原理

1. 只读打开 Codex 本地的聊天索引（`~/.codex/state_*.sqlite`），增量读取聊天记录（`~/.codex/sessions/*.jsonl`），检测这一轮是否“回复完成”。
2. 取最近几轮对话，让模型只写一句“用户最可能接着说的话”。
3. 用 Windows UI Automation 找到 Codex 输入框的位置和字体，在上面盖一层不抢焦点、鼠标可穿透的浮层画出建议。
4. 低层键盘钩子只在灰字可见时拦截 Tab，再用 Unicode 按键把文字逐字输入（和输入法的方式一样，支持撤销）。

## 项目结构

| 路径 | 作用 |
| --- | --- |
| `src/Core.cs` | 设置、日志、脱敏、凭据管理器、读取聊天索引与记录、调用 Magpie / 自定义接口 |
| `src/Desktop.cs` | `TabPredictor.exe`：托盘、读取输入框、键盘钩子、填入文字 |
| `src/SettingsForm.cs` | 设置窗口 |
| `src/GhostWindow.cs` | 灰字浮层 |
| `src/Mcp.cs` | `TabPredictorMcp.exe`：stdio MCP 服务端 |
| `plugins/tab-prompt-predictor/` | Codex 插件包（清单、`.mcp.json`、技能；编译产物 `bin/` 不入库） |
| `.agents/plugins/marketplace.json` | 本地插件市场清单 |

## 排错

- 日志：托盘菜单 → 打开日志，或 `%LOCALAPPDATA%\TabPromptPredictor\log.txt`。
- `Magpie 未运行或请求超时`：启动 Magpie 并确认已登录 Codex 账号。
- `HTTP 401/403`：Key 错了；`HTTP 404`：Base URL 没填到 `/v1` 或模型名不对；`HTTP 429`：额度用完或请求太频繁。
- `no_chat`：没匹配到聊天标题，通常是新聊天还没生成标题，等一会儿即可。
- 只读检查某个聊天：`plugins\tab-prompt-predictor\bin\TabPredictorMcp.exe --probe "聊天标题"`。
- 浮层自检：`plugins\tab-prompt-predictor\bin\TabPredictor.exe --demo 截图.png`，会在 Codex 输入框上显示 1.5 秒演示建议并截图。
