---
name: tab-predictor
description: 仅在用户明确要求查看、开关、配置 Tab 提示词预测，启动其桌面 Tab 助手，或明确要求“预测/起草我的下一句提问”时使用。不要因普通追问或一般编码任务触发。
---

使用本插件的 `tab_prompt_predictor` MCP 工具：

- 查看状态：`prediction_status`。
- 开关、换模型或切换接口：`configure_predictor`，只传用户要改的字段；不要擅自更改用户主聊天模型。
- 用户要接入反代 / 中转站 / 自己的 API Key：调用 `open_settings`，让用户在窗口里填写 Base URL、API Key 和模型并点“测试连接”。绝不要求用户把 API Key 发到聊天里。
- 桌面助手没运行时：`start_tab_companion`。
- 用户明确要一条下一句建议时：`predict_next_prompt`，`context` 只放本聊天最近几轮可见的用户/助手文字，去掉工具输出、系统指令和任何密钥。只把草稿给用户看，不要执行或代发。

不要尝试模拟 Tab 按键；Tab 采纳由桌面助手处理。
