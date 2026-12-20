# Baytale Skydive

**中文 AI 桌面助手 · Windows x64 开发预览版**

用普通话或文字提问，选择一个窗口让助手读画面、标出控件，或逐步确认操作。本机版自带 Qwen3-VL 2B，无需账号、密钥或预先运行模型服务。

![Baytale Skydive 练习模式悬浮条](clients/windows/desktop/panel-preview.png)

## 先试一遍

1. 打开带有 `LocalAI` 文件夹的本机版，直接输入「7 加 5 等于几」，再问「刚才的结果加 3 呢」。启动时不分享窗口，也不开麦。
2. 点 **选窗口**，选一个无敏感信息的普通窗口，保留 **本机 · Qwen3-VL 2B**，点 **允许获取单窗口预览**。输入「这个窗口显示了什么」，检查预览后允许本机查看。若要点击或输入，需要另勾选代操作并逐次确认。
3. 一秒内按两次 **Esc**，或按 **停止** 结束本轮。可用 **Ctrl + Shift + 空格** 重新唤出面板。

[中文使用说明](clients/windows/desktop/README.md) · [设计与验收](docs/superpowers/specs/2026-12-20-baytale-skydive-design.md) · [上游客户端文档](README.freefall.md)

## 功能范围

| 能力 | 当前 Windows 悬浮条 |
| --- | --- |
| 中文输入与语音 | 键盘、本机普通话单句或连续识别、可选系统朗读、停止与改口。朗读期间暂停识别 |
| 看窗口与标注 | 逐轮获取单窗口预览，确认后发送一张图和文字。指导模式只显示回答、箭头和高亮 |
| 代操作 | 支持 Windows UI Automation 的普通按钮点击、文本框全文替换和滚动。逐步确认，窗口、焦点或控件变化会中止操作 |
| 服务与隐私 | 本机模型按需加载，停止时退出。也能选择兼容视觉服务，密钥仅本轮使用。默认不保存音频、图片和对话 |
| 尚未提供 | 显示器级共享、持续视频流、云端全双工语音、任意拖动、跨应用自动执行、完整快捷键控制 |

**练习** 只操作程序内的示例，需要主动点击才会打开。自定义服务须支持图片输入和流式 Chat Completions。确认前先查看截图、接收地址和历史原文。请避开私人信息、支付、验证码、密码及敏感业务。窗口内的自绘内容可能无法识别。使用第三方服务的费用和数据处理规则由服务商决定。

桌面端使用 .NET Framework 4.8 和 Windows 自带语音组件。通过本地子进程调用 Freefall 的中文指令解析与兼容模型服务，Windows 控件操作由本目录的独立适配层检查和执行。上游 Rust 命令行客户端与桌面入口分开构建。部分中文快捷键、打开应用等语法只进入上游解析流程，悬浮条不直接执行这些命令。

## 从源码构建

在 Windows 11 x64 的 PowerShell 中执行。只体验本机练习时不需要 Python。

本机模型需要 [Microsoft Visual C++ x64 运行库](https://learn.microsoft.com/zh-cn/cpp/windows/latest-supported-vc-redist?view=msvc-170)。遇到缺少 VCRUNTIME140、VCRUNTIME140_1 或 MSVCP140 的提示，请先按微软说明安装或修复 x64 运行库。运行库不随本项目安装。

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

在开发目录中执行以下命令即可使用本机模型。首次会下载并校验约 1.6 GB 的 [Qwen3-VL 2B 权重和视觉组件](https://huggingface.co/Qwen/Qwen3-VL-2B-Instruct-GGUF/tree/52d6c8ffea26cc873ac5ad116f8631268d7eb503) 与 [llama.cpp Windows 运行库](https://github.com/ggml-org/llama.cpp/releases/tag/b13547)。模型只监听本机回环地址，关闭界面或按停止会释放本次模型进程。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File clients/windows/desktop/prepare-local.ps1
& ".\clients\windows\desktop\build\Baytale Skydive.exe"
```

生成包含本机模型的便携包。去掉 `-LocalAI` 会生成仅支持自定义服务和练习的精简包。输出位于 `clients/windows/desktop/build/portable-日期时间/`，模型、压缩包和运行库不提交到 Git。

```powershell
.\.venv\Scripts\python.exe -m pip install pyinstaller==6.22.3
powershell.exe -NoProfile -ExecutionPolicy Bypass -File clients/windows/desktop/portable.ps1 -LocalAI
```

## 复验

- 构建测试覆盖练习控件、中文改口、紧急停止、屏幕坐标、权限、焦点、隐藏数据和过期结果。模型组件就绪时，还会检查本机进程通信与取消。
- 运行 `.\clients\windows\desktop\build\DesktopTests.exe --exercise` 可打开独立的合成窗口并验证写入、保存和回读。它仅绑定测试进程的窗口，测试时请保持该窗口在前台。
- 运行 `.\.venv\Scripts\python.exe clients/windows/desktop/check_bundle.py "解压后的应用文件夹"` 可用合成图片和模拟服务检查便携包。不会调用云服务。
- 普通话合成语音样本、模拟服务和自建窗口的结果不代表真人语音、云端延迟或每个应用的兼容性。真实第三方应用、付费服务和物理多屏仍待验证。

## 项目来源

这是 [Freefall](https://github.com/walidboulanouar/freefall/tree/67d375713405aab12cea4bc5eadab121d822af71) 的独立开源分叉，面向中文 Windows 用户。参考 [Skydive 公开使用流程](https://learn.chatgpt.com/docs/features/skydive) 设计。本项目与 OpenAI 无隶属关系，不包含其专有模型、源代码或订阅权益。

本分支增加中文解析、原文输入、Windows 悬浮条、语音与视觉服务连接、授权检查、便携构建和相关测试。保留 Freefall 的作者署名及 [MIT 许可](LICENSE)。上游下载、安装器和更新说明适用于原项目。
