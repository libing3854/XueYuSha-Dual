# 雪玉纱 · 双光标助手　0.8 改进方案

2027-01-01 复核，基线为 Windows x64 便携版 0.7.4。下文保留当时的故障分析和验收计划。0.7.5 与 0.8.0 已完成首轮实现，见[测试记录](TESTS.md)，真机长测待完成。调研依据为厂商文档、上游源码、项目历史试画记录与本地只读检查，未安装或实测第三方软件。

## 建议先做什么

**先发 0.7.5 稳定性版，再做 0.8 的位置记忆和双屏设置。** 主屏鼠标日常使用交给 Windows，笔在绘王屏由原厂驱动直接交给 Krita。继续允许用笔期间移动主屏记忆位置和尝试滚动网页。抬笔后，鼠标可从原位继续。无须选择应用。

产品区分三件事。记住两个位置、交替使用系统指针、在两个程序同时按下是不同的能力。当前只承诺前两项的改进。真正同时拖动与落笔作为独立研究项，不能用两个图形或消息发送成功代替应用验收。

## 一　为什么先处理停止问题

| 证据 | 可以确认 | 仍需验证 |
| --- | --- | --- |
| 旧版运行记录 | 0.7.3.1 目录后续有两次显示布局改变、一次系统事件未匹配罗技原始包。另有退出清理记录 | 旧日志没有运行编号，不能据此计算会话时长、确认触发者，或推断新版也发生了相同故障 |
| 当前本地版本 | 0.7.4 的 EXE 与上次打包校验值一致，该目录未见运行日志。0.7.3.1 和更早的根目录 EXE 仍存在 | 无法认定平时从哪个快捷方式启动。缺日志也可能是写入环境或运行位置不同 |
| [Panel.cs](../dual/Panel.cs) 的 Drain 和 WndProc | 没有固定会话时限。收到 WM_DISPLAYCHANGE 立即停止，未先比较相关屏幕。某些事件时间差持续存在也会停止 | 是屏幕真的变化、设备漏报、事件合并、界面繁忙还是其他输入介入，需要分项诊断 |
| [NativeSwitch.cs](../dual/NativeSwitch.cs) 与 [历史实测](TESTS.md) | 原生切换跟踪系统事件与活动罗技包。曾经真笔有效压力来自虚拟 Tablet 03。物理接口曾声明支持压感，未在同轮收到有效笔包 | 本轮没有真实笔鼠并用。多个 HID 集合不能按数量推断设备数，不能永久绑定 Tablet 03 或按厂商号猜测唯一鼠标 |

**可复现的边界情况。** 在内存中调用 0.7.4 的 Filter，输入时间为 1200 ms 的主屏普通移动，LastPhysical 更新为 1200。按 Drain 源码复算，若上次原始包在 1000 ms，之后没有新事件，按 10 ms 步长检查，会在 1660 ms 满足停止条件。改为 1350 ms 有匹配包则不触发。这里模拟了检查条件，没有安装钩子、运行完整消息循环或确认真实停用原因。关键问题是反复检查同一对旧时间戳，不能表示持续出现新的异常。

## 二　同类产品和复用判断

| 工具 | 公开能力和限制 | 对雪玉纱的取舍 |
| --- | --- | --- |
| [MouseMux V3](https://www.mousemux.com/pages/faq/) · 商业 | Switched 可分别移动，按住期间其他用户的点击受限。Multiplex 支持分别在窗口中并发交互，存在应用兼容性限制。[价格表](https://www.mousemux.com/pricing/)列免费版两用户、单次 45 分钟，Core 49 美元不含笔，Advanced 含笔和屏幕锁定，页面并列 79 与 99 美元，最终价格以结算为准 | 参考 [3.0.59 的窗口、拖动及速度处理](https://www.mousemux.com/pages/releases/)。不使用其程序组件、素材、授权或试用机制 |
| [MonMouse](https://github.com/melon-masou/MonMouse) · [MIT](https://github.com/melon-masou/MonMouse/blob/master/LICENSE) | 单用户切换，记忆相对鼠标位置，绝对定位笔沿用原映射。部分数位板支持，不承诺同时使用两个鼠标 | 最贴近单人双屏绘画。[源码](https://github.com/melon-masou/MonMouse/blob/master/src/windows/wm_dispatch.rs)遇屏幕或 DPI 变化会请求重查。[无来源事件的匹配](https://github.com/melon-masou/MonMouse/blob/master/src/input_control/mouse_event_device_matcher.rs)可供诊断参考，不用于授权点击 |
| [openMouse](https://github.com/alstonmendonca/openMouse) · [Apache-2.0](https://github.com/alstonmendonca/openMouse/blob/main/LICENSE) | 用户态多鼠标，点击交接、按住保护、分位置滚动。作者说明仅在一台机器验证 | 对照其拖动归属和滚轮策略。未证明绘王压感可用，不引入键盘处理 |
| [Multi-Mouse](https://github.com/AragornDaoZhen/Multi-Mouse) · [MIT](https://github.com/AragornDaoZhen/Multi-Mouse/blob/main/LICENSE) | 多鼠标、悬停接管、指针样式、全局拦截和合成，文档注明部分窗口限制 | 参考设置页、区分悬停与按住。不默认接管全部鼠标事件 |
| [PolyPoint](https://github.com/TonyWoo/PolyPoint) · 未确认代码复用许可 | 绑定鼠标和显示器，用共享指针送出按下，明确排除笔和触摸 | 借鉴直观的屏幕选择和单独输入线程设计，不复制代码，不隐藏真实系统箭头 |
| [EitherMouse](https://eithermouse.com/) · [免费使用许可](https://eithermouse.com/eula.txt) | 按鼠标切换速度、左右键等设置，有 MultiCursor 功能。公开脚本不代表可以纳入 MIT 项目 | 参考单设备设置和托盘操作。保留 G HUB 与系统原设置 |
| [Ghost Pen](https://github.com/iretional/ghost-pen) · [MIT](https://github.com/iretional/ghost-pen/blob/main/LICENSE) | 展示笔压、倾斜等状态。[作者验证环境](https://github.com/iretional/ghost-pen/blob/main/docs/NOTES.md)为 Wacom | 参考无焦点的压力反馈。预览数据不能证明 Krita 收到压感 |
| [OpenTabletDriver](https://github.com/OpenTabletDriver/OpenTabletDriver) · [LGPL-3.0](https://github.com/OpenTabletDriver/OpenTabletDriver/blob/0.6.x/LICENSE) | 用户态数位板驱动。[支持清单](https://opentabletdriver.net/Tablets)的通用 Kamvas 12 条目不能证明 Gen 3 适配 | 保留绘王驱动，不作为软件依赖 |
| [Pluralinput](https://pluralinput.com/) | 官网警告其配套驱动可能使部分鼠标或键盘无法使用 | 排除驱动替换路线，不在工作机试装 |

绘王 [Gen 3 手册](https://driverdl.huion.com/instruction/Kamvas12-Gen3/User_Manual_Kamvas_12%20_Gen3_EN.pdf)标注 GS1163。OpenTabletDriver 0.6.x 的 [Kamvas 12 配置](https://github.com/OpenTabletDriver/OpenTabletDriver/blob/0.6.x/OpenTabletDriver.Configurations/Configurations/Huion/Kamvas%2012.json)列出 256C:006D、最大压力值 8191。本机历史物理接口为 256C:2017、描述符上限 16383。两者不匹配，只能排除直接套用这份配置，不能推断所有分支均不支持。产品型号、显示器 EDID 和输入集合分别识别。

## 三　0.7.5 稳定性版

### P0　区分单次漏包和真正失联

- 在 [Panel.cs](../dual/Panel.cs) 提取可独立测试的配对判断。分别记移动、按下、释放、滚轮的事件序号、时间与来源可信度。定时器再次读到同一事件不新增失败，无输入时不累计次数。移动允许合并，按键保留顺序。
- 新出现的孤立移动失配只取消该次待转交，清除陈旧移动意图。未确认来源时不合成按下、移动或补点。若处于被拦截的按下、已转交拖动、可疑释放等状态，不等待计数，按现有保护路径配对清理并停止。
- 持续单向有包、另一实体相对鼠标介入、设备断开、队列溢出、钩子异常或释放失败，立即或在现有安全时限内放行并提示。现有 350/450 ms 用作初始上限，配合新事件计数验证。禁止靠无限放宽超时掩盖故障。
- [Raw Input](https://learn.microsoft.com/en-us/windows/win32/inputdev/about-raw-input)提供设备来源。[低级事件](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-msllhookstruct)没有设备句柄。不能将时间相邻或模拟标志视作绘王身份。不得因为会上报相似坐标就合并两台设备的按键。

### P0　屏幕变动时先保证落点安全

1. 收到 [WM_DISPLAYCHANGE](https://learn.microsoft.com/en-us/windows/win32/gdi/wm-displaychange)、DPI 或设备变化时，立即冻结转交、废弃旧坐标请求。若正在拖动、落笔或存在未配对按键，直接安全停止并提示。不能把上一布局的按下送到新布局。
2. 空闲时先进入原生放行状态。在回调外用 [QueryDisplayConfig](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-querydisplayconfig) 和 [Layout.cs](../src/Layout.cs) 复核活动显示路径、主副屏身份、位置、旋转和缩放。短时重复通知合并处理。
3. 仅在同一手动开启会话、设备和布局两次复核完全一致、无按键按住、没有新的停止请求时继续，保留主屏记忆位置。布局确实变化、屏幕缺失、状态未知或超时均停止，面板给出重新绑定入口。按 F10、退出、睡眠或设备移除必须使旧回调失效，禁止自动重启。

### P0　让用户知道助手为何停下

- 面板、托盘和提示块显示同一版本、状态和最近原因。第二次打开同一版本唤回已有面板。发现其他版本时提示路径和版本冲突，不替用户结束进程。旧程序未实现单实例协议，需另行测试。
- 记录开启请求、实际启用成功、暂缓、停止、退出。只保存版本、随机运行号、时长、原因分类及汇总数量。无权限写入时显示内存摘要。诊断导出采取白名单，不收集键盘、原始报告、轨迹、窗口标题或设备序列号。
- 保留 Ctrl + Alt + F10 恢复输入、Ctrl + Alt + F9 退出。关闭窗口进入托盘，中键和侧键不退出。先放行，再写日志。原生输入恢复不能依赖界面刷新。

## 四　0.8 双屏体验版

| 入口 | 具体行为 | 限制 |
| --- | --- | --- |
| 原生切换，保留默认 | 延续 0.7.4。抬笔后移动切回，符合来源、坐标和窗口校验时可直接转交按下。主屏原生窗口交互不改 | 仍为共享系统指针。窗口在最终检查与按下之间变化，仍有误点风险 |
| 仅记位置，可选 | 仅在确认罗技相对移动、笔已抬起、没有按钮按住时尝试恢复主屏记忆点。首版不装抑制钩子，不合成点击 | 必须先移动再点。直接点击由 Windows 送到真实系统箭头处，可能落在画布上。滚轮也跟随系统，不能保证笔悬停不移走系统箭头 |
| 绘画保护，原生切换中的可选设置 | 只跟踪确认的活动笔来源。落笔时不切焦点、不定位、不转交左右键。仅尝试向主屏记忆点下的可见窗口投递滚轮 | 确认旧窗口仍有效，拒绝就丢弃，禁止退回到画布滚动。支持情况以实际页面滚动及笔画结果为准 |

**主面板布局。** 上方显示版本和四种用户能理解的状态，包括“未开启”“运行中”“暂停转交”“已停止及原因”。中间按实际方位绘制两块显示器，分别标出鼠标、数位笔、缩放、当前活动和绑定可信度。下方是“移动鼠标识别”“悬停并轻压验笔”“开启双光标”。常用模式不要求选应用，旧版固定窗口、后台选窗和试画区移到高级实验。拖拽绑定只在分离关闭时允许。

**设备识别。** 从当前按厂商筛选、首个 Kamvas 屏和多个笔集合共享接触状态，改为分别确认活动鼠标、绘王屏与笔报告来源。物理接口和虚拟笔来源分开显示。一个无关集合的悬停不得消除另一来源仍有效的落笔保护。重插先验证再提示恢复。复用现有 Prefs 的本地设置思路，不保存启用同意，不硬编码接收器、屏幕序号或 MouseMux 用户号。

**速度和延迟。** 主屏系统指针沿用 Windows 和 G HUB。独立显示切回首包、粉色标记的相对移动设置，不改系统速度。先测 125 至 1000 Hz 模拟输入和界面阻塞。按 [微软建议](https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelmouseproc)评估专用消息线程，界面只读状态快照，回调禁止文件访问和设备枚举。低级钩子可能因超时被静默移除，不能把句柄非空当作健康证明。线程拆分和批量读取分开做，验证停止与重入顺序后再启用。

## 五　验收与回退

| 阶段 | 测试与通过标准 |
| --- | --- |
| 0.7.5 自动化 | 保留现有规则与窗口回归。孤立移动失配后静置 10 分钟模拟时间不误停。持续分流失效按时放行。布局重查期间零转交，F10 后零自动重启，错屏及重放点击均为零 |
| 0.7.5 真机 | 同版本连续运行至少 2 小时，切回主屏 100 次，记录首次成功、漏点、误点和停止原因。错屏点击、卡键、无解释停止均为零。真实拔屏、睡眠、改布局导致的保护停止另列 |
| 0.8 绘画 | 在空白测试文件中分别验证 [Krita WinTab 和 Windows Ink](https://docs.krita.org/en/reference_manual/preferences/tablet_settings.html)，先测助手关闭的基线。每种可用通道至少 20 条渐变笔画，比较压力、倾斜、侧键、悬停和连续性。落笔时试滚主屏浏览器 20 次，记录实际滚动、失焦、画布误操作与断笔。不能只数发出的消息 |
| 0.8 桌面 | 主屏 100% 与副屏 125%、副屏在左侧的负坐标、换主屏及热插拔。检查浏览器链接、右键菜单、标题栏、最大化、关闭、Maya 中键导航、G HUB DPI 和侧键。与助手关闭时对照，记录 CPU、内存、句柄趋势和输入延迟 |

**回退。** 所有实验默认关闭。首次真实系统级试验前保存作品，确认恢复热键有效。出现错点先按 Ctrl + Alt + F10，随后用 Ctrl + Alt + F9 退出，单独运行保留的 0.7.4。禁止同时开启两个版本。未经授权不改驱动、注册表、启动项、Krita 或 G HUB 设置，不发布。

**后续研究。** 如确实需要持续落笔时同时点击另一窗口，优先验证自有测试窗口或用户明确选择的应用扩展。分别记录窗口实际响应、前台焦点和 Krita 笔画连续性。[SendInput](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput)受权限边界限制，不保证目标程序接收。独立应用验证通过也不外推到全桌面，不承诺任意两个软件同时拖动。
