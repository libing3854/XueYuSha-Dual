# MouseMux 3.0.59 多鼠标行为对照

2026-12-19，本机静态检查与公开资料对照。未启动安装器，未安装或调试 MouseMux，也未访问其授权数据。以下将厂商描述、实测和实现推断分开。

## 本机证据

最初只有下载安装器。用户随后安装了 MouseMux，Windows 已登记 MouseMux V3 3.0.59，安装目录中的 store/3.0.59 包含 32 位和 64 位组件。本次只读分析了程序的 PE 导入表、随包提供的配置字段说明和应用文档。没有调用组件、读取用户配置、附加进程或运行 SDK。未在版本目录找到单独的许可文本，也没有复用其二进制、代码或素材。

### 64 位组件

- mousemux-v3-main.exe 导入 GetRawInputBuffer、GetRawInputData、RegisterRawInputDevices、HID 能力查询、GetGUIThreadInfo、WindowFromPoint、GetCursorPos、SetCursorPos、SendInput、SetForegroundWindow、MoveWindow、SetWindowPlacement 和 SetWindowPos 等。程序具备读取原始输入、系统定位、发送输入和独立窗口管理所需的接口。仅凭导入表不能判断每种模式具体走哪条路径。
- mousemux-v3-winhooks64.dll 导入 SetWindowsHookExW。版本目录另有 device-probe、daemon、service 等程序。存在辅助程序不等于服务已运行。此次安装后没有查到名称、显示名或路径含 MouseMux 的 Windows 驱动和服务。版本目录内未发现 .sys 或 .inf，不能由此排除其他名称的驱动。
- 供以后复核，本机主程序 SHA-256 为 DD1EE3C296309A4A8217CF4767F78AFF3EB1348CF74D9FBB526BA6ABD4424667，winhooks64 为 7C2637D2F81F47748645A95C316D79848C26C0A828CFA765E3F01DDE1B8B96CC。

### 随附的状态和设置说明

在版本目录 data/programs/main/config 下，runtime.mode.flags.json、user.state.flags.json、user.state.button.flags.json 和 user.json 分别描述交互模式、系统指针归属、按键锁定与等待、五个按钮和相对或绝对运动计数。原生指针显示与控制权是不同字段。winject.type.values.json 列出鼠标 SendInput、Windows 合成笔与触控等输出类型。lock.mode.values.json 列出屏幕、矩形、窗口等范围。ballistics.mode.values.json 区分原生速度、禁用加速度和模拟曲线。这些是可用功能说明，不能推断用户使用过的实际配置。

depot/native-chrome/docs/README.md 解释其专用浏览器如何通过捕获设备并绑定窗口隔离焦点。这个说明只涉及对应定制浏览器，不能推断普通 Chrome、Krita 或所有 Switched 窗口采取同一方式。

用户此前报告 V3.0.59 的 Switched 模式能区分绘王笔和罗技鼠标，调整 Ballistics 后速度恢复。没有在本次复现该会话，也没有提取代码或依赖其 SDK。没有反汇编或还原内部算法。

## 公开行为与实现差异

| 环节 | 厂商公开说明 | 雪玉纱 0.5 的差异 |
| --- | --- | --- |
| 授予操作权 | [FAQ](https://www.mousemux.com/pages/faq/) 和[手册](https://www.mousemux.com/pages/manual/)描述 Switched 按住按键期间限制另一用户的点击，移动仍独立 | 只要 Parked 为真，即使笔已释放也会丢弃鼠标按下，必须先移动鼠标 |
| 位置维护 | 手册的 Output Control 介绍系统位置与当前用户坐标的再同步，区分逻辑移动和实际输出 | Observe 只检查离开主屏，原始移动依赖单个 waitingMove 开关，一个布尔值无法代表成批数据 |
| 窗口操作 | [3.0.59 更新说明](https://www.mousemux.com/pages/releases/)单独列出拖动、调整大小、标题栏按钮、窗口操作归属 | 主屏原生操作交给 Windows，后台模式只投客户区消息，无独立的窗口管理器 |
| 同时点击 | 手册将按窗口分别交互归入 Multiplex，并说明可能存在程序差异 | 本项目没有按进程虚拟化输入。Krita 能否持续收到笔事件还依赖绘王驱动和绘图软件 |

这些资料没有给出具体内部函数、线程安排或设备过滤算法。公开描述中的光标渲染后端也不能当作已安装内核过滤驱动的证据。

## 实现约束

只参考可见行为和公开 Windows 接口。保留设备身份、主屏位置、按键归属、系统位置四类独立状态。优先验证抬笔后第一下、按住期间另一设备活动、突发原始包、驱动直接定位、热拔插和退出。需要在无重要内容的独立窗口验证真实输入，模拟断言不能代替笔鼠验收。

## 雪玉纱 0.6 的对应实现

NativeSwitch 持有主屏坐标、真实鼠标持键、笔接触、待匹配的按下、已转交按键和菜单保护状态。WindowInteraction 根据系统菜单标记和前后两次窗口命中处理操作。鼠标进入拖动后采用 Windows 原生捕获，不另写第三方窗口的大小、位置、焦点或标题栏命令。以窗口自身的处理结果为准，未实现 MouseMux 的并行拖窗或应用内输入虚拟化。
