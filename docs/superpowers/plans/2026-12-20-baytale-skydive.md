# Baytale Skydive 实施计划

> 逐项执行可选用 superpowers:executing-plans 或 superpowers:subagent-driven-development。每项先写测试，再实现并复核。

**目标**　让 Windows 用户用普通话或文字指导和操作自己的应用，随时接管，所有公开承诺可复验。

**架构**　Freefall 保留协议、模型、动作解析与授权边界。中文短指令进入同一条安全检查路径。独立的 Windows 悬浮条提供快捷键、模式、授权和练习窗口，离线练习只作用于练习窗口。真实服务与练习分开验收。

**技术**　Python 3.13、Freefall Rust 客户端、Windows 11 x64、.NET Framework 4.8 WPF、C# 5。

**设计**　[设计与验收](../specs/2026-12-20-baytale-skydive-design.md)

## 全局约束

- 项目中英文统一叫 Baytale Skydive。只向自己的同名 GitHub 分叉的 Baytale-Skydive 分支提交。保留上游 MIT 署名。
- 默认停用采集，指导不执行操作，服务改变后重新同意。停止时清空本轮待执行动作。外发、支付、删除、发布须逐次确认。真实屏幕、声音、配置与密钥不入库。

## 重点复核

1. 否定句、多步骤语句不能误触单个动作。引号里的内容保留空格、标点、表情。
2. 分辨率、缩放或目标窗口改变后旧位置不能被点击。
3. 真实输入、双按 Esc 或用户改口后，迟到的模型回复不能重新启动任务。
4. 凭据、受保护的控件和未授权窗口不能被自动操作。
5. 新安装无密钥、无麦克风或离线时仍能启动、练习、停止和退出。

### Task 1: 中文命令

- [ ] 在 `tests/test_instant_zh.py` 比较 `match("向下滚动两页") == match("scroll down 2 pages")`，检查否定句、浏览器范围及原文输入。运行 `python -m pytest tests/test_instant_zh.py -q` 确认失败。
- [ ] 在 `src/freefall/instant.py` 的 `match(text, *, last_scroll, now, platform, app) -> Intent | None` 中加入中文识别，沿用 `plan` 与动作检查。复杂任务保留给模型。
- [ ] 运行 `python -m pytest tests/test_instant*.py -q` 和离线回归，全部通过后提交中文指令。

### Task 2: Windows 面板与操作

- [ ] 在 `clients/windows/desktop/Tests.cs` 测初始无分享、只指导、目标改变拒绝、重复停止、双击 Esc 和拒绝旧回复。运行 `powershell -NoProfile -ExecutionPolicy Bypass -File clients/windows/desktop/build.ps1 -Tests`，确认缺少实现时失败。
- [ ] 在 `clients/windows/desktop/` 实现 `Session`、`Desktop` 和 `Overlay`，提供中文悬浮条、快捷键、托盘、权限预览、练习窗口、清除标记、速度与偏好。仅在操作授权和目标匹配时调用执行端，失效则暂停并丢弃旧动作。
- [ ] 重跑构建测试并用合成控件测缩放和目标变化。确认无凭据也能完成「指出保存 → 改标题 → 停止」的离线练习。单独提交可运行面板。

### Task 3: 语音、模型与持续会话

- [ ] 在 `clients/windows/desktop/Tests.cs` 验证晚到结果、中文纠正、“停止”和缺少语音设备。先验证测试失败。
- [ ] 在 `clients/windows/desktop/` 接入普通话识别、文字请求、授权后的会话与动作反馈，支持中断、重新观察和独立静音。使用 Freefall 可配置的服务，本地测试只用合成数据。
- [ ] 重跑前两组测试、服务模拟与中文样本。逐个记录真实服务可用情况，提交通过的功能。

### Task 4: 发布

- [ ] 检查 `README.md`、`LICENSE`、Windows 构建命令、第三方声明和未通过项。用干净目录编译和试运行，核对退出行为和输出文件。
- [ ] 运行 `git diff --check upstream/main`，检查新增文件与完整历史差异。仅推送到 `origin Baytale-Skydive`，比对远端提交号、公开来源和中文说明。
