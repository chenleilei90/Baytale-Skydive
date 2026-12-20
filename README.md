# Baytale Skydive

**中文 AI 桌面助手 · Windows x64 开发预览版**

可以用普通话或文字询问窗口里的内容，让助手指出位置，也可以逐步确认后操作。直接打开练习文档就能试，不需要模型、账号或麦克风。

![Baytale Skydive 练习模式悬浮条](clients/windows/desktop/panel-preview.png)

## 先试一遍

1. 打开 **Baytale Skydive**，点 **练习**。输入「帮我指出保存位置」，查看绿色标注。
2. 点 **仅指导** 切换成 **代操作**，输入「把标题改成周报」，再说「等等，改成月报」。看清标题后说「点击保存」。
3. 一秒内按两次 **Esc**，或按 **停止** 结束本轮。可用 **Ctrl + Shift + 空格** 重新唤出面板。

[中文使用说明](clients/windows/desktop/README.md) · [设计与验收](docs/superpowers/specs/2026-12-20-baytale-skydive-design.md) · [上游客户端文档](README.freefall.md)

## 功能范围

| 能力 | 当前 Windows 悬浮条 |
| --- | --- |
| 中文输入与语音 | 键盘、本机普通话单句或连续识别、可选系统朗读、停止与改口。朗读期间暂停识别 |
| 看窗口与标注 | 逐轮获取单窗口预览，确认后发送一张图和文字。指导模式只显示回答、箭头和高亮 |
| 代操作 | 支持 Windows UI Automation 的普通按钮点击、文本框全文替换和滚动。逐步确认，窗口、焦点或控件变化会中止操作 |
| 服务与隐私 | 连接自行指定的兼容视觉模型，密钥仅本轮使用。可查看和清除自定义指令，默认不保存音频、图片和对话 |
| 尚未提供 | 显示器级共享、持续视频流、云端全双工语音、任意拖动、跨应用自动执行、完整快捷键控制 |

练习只操作程序内的示例。使用真实窗口时，选择 **选窗口**，填写支持图片输入和流式 Chat Completions 的服务地址和模型名称。确认前先查看截图、接收地址和历史原文。请避开私人信息、支付、验证码、密码及敏感业务。窗口内的自绘内容可能无法识别。使用第三方服务的费用和数据处理规则由服务商决定。

桌面端使用 .NET Framework 4.8 和 Windows 自带语音组件。通过本地子进程调用 Freefall 的中文指令解析与兼容模型服务，Windows 控件操作由本目录的独立适配层检查和执行。上游 Rust 命令行客户端与桌面入口分开构建。部分中文快捷键、打开应用等语法只进入上游解析流程，悬浮条不直接执行这些命令。

## 从源码构建

在 Windows 11 x64 的 PowerShell 中执行。只体验本机练习时不需要 Python。

```powershell
git clone --branch Baytale-Skydive https://github.com/chenleilei90/Baytale-Skydive.git
Set-Location Baytale-Skydive
powershell.exe -NoProfile -ExecutionPolicy Bypass -File clients/windows/desktop/build.ps1 -Tests
& ".\clients\windows\desktop\build\Baytale Skydive.exe"
```

要连接视觉模型，请先准备 Python 3.13 x64，以下命令在仓库根目录创建单独的 Python 环境。桌面端会使用这个目录，无需激活环境。

```powershell
py -3.13 -m venv .venv
.\.venv\Scripts\python.exe -m pip install --require-hashes -r scripts/brain-lock-windows.txt
powershell.exe -NoProfile -ExecutionPolicy Bypass -File clients/windows/desktop/build.ps1 -Tests
```

生成包含模型组件的便携包。输出位于 `clients/windows/desktop/build/portable-日期时间/`，压缩包和运行库不提交到 Git。

```powershell
.\.venv\Scripts\python.exe -m pip install pyinstaller==6.22.3
powershell.exe -NoProfile -ExecutionPolicy Bypass -File clients/windows/desktop/portable.ps1
```

## 复验

- 构建测试覆盖练习控件、中文改口、紧急停止、屏幕坐标、权限、焦点、隐藏数据和过期结果。模型组件就绪时，还会检查本机进程通信与取消。
- 运行 `.\clients\windows\desktop\build\DesktopTests.exe --exercise` 可打开独立的合成窗口并验证写入、保存和回读。它仅绑定测试进程的窗口，测试时请保持该窗口在前台。
- 运行 `.\.venv\Scripts\python.exe clients/windows/desktop/check_bundle.py "解压后的应用文件夹"` 可用合成图片和模拟服务检查便携包。不会调用云服务。
- 普通话合成语音样本、模拟服务和自建窗口的结果不代表真人语音、云端延迟或每个应用的兼容性。真实第三方应用、付费服务和物理多屏仍待验证。

## 项目来源

这是 [Freefall](https://github.com/walidboulanouar/freefall/tree/67d375713405aab12cea4bc5eadab121d822af71) 的独立开源分叉，面向中文 Windows 用户。参考 [Skydive 公开使用流程](https://learn.chatgpt.com/docs/features/skydive) 设计。本项目与 OpenAI 无隶属关系，不包含其专有模型、源代码或订阅权益。

本分支增加中文解析、原文输入、Windows 悬浮条、语音与视觉服务连接、授权检查、便携构建和相关测试。保留 Freefall 的作者署名及 [MIT 许可](LICENSE)。上游下载、安装器和更新说明适用于原项目。
