# 开发说明与技术选型

## 0.7.3 点击失效保护

旧版把副屏鼠标模拟按下保存在 penButtons，只在收到同一路径释放时清除。缺少该消息时，即使独立压力保护过期，左右键仍可能被拦截，滚轮继续单独转发。另一路径中，系统指针回到主屏但偏离记忆点也可能让点击继续走转交分支。

- 原生切换模式在钩子之外核对状态。按下满 600 ms，近期没有笔接触，且 Windows 确认对应鼠标按钮未按住时，解除过期的笔锁定。鼠标按下满 250 ms 后，只有 Windows 和选中设备均未报告按住才清理相应鼠标状态。只查询左右鼠标键，不查询键盘。悬停标志优先于残余压力。
- 没有笔接触和未配对按键时，系统指针回到主屏可以重新对齐，即使它和上次记忆点不同。主屏原生按下优先放行。清理状态不会模拟点击。
- 未检测到近期接触时，累计被拦截且未转交的完整按下与松开。连续三次失败且相邻间隔不超过 4 秒，面板停止分离并发出托盘通知。正常放行或转交重置计数。此保护不检测应用实际响应，也不恢复会话计时器。

## 0.7.2 应用图标

源码包 assets 目录包含生成的透明底原图 XueYuSha.png 与多尺寸图标 XueYuSha.ico。更新原图后，在项目根目录执行 `./assets/Build-Icon.ps1` 重新生成 ICO。常规构建直接使用已生成的图标。编译器将它写入 Windows 图标资源和程序集资源，主面板、托盘分别按系统的大图标和小图标尺寸加载。运行时不依赖外部素材。

## 0.7.0 常驻和托盘

Panel 将会话结束时间设为 long.MaxValue，不再使用倒计时。保留设备检查、输入失联检测、指针争用保护和紧急恢复。采集、输入分离和位置记忆逻辑沿用 0.6。

只有用户关闭主面板时才取消关闭并隐藏，保留原始输入和热键的窗口句柄。真正退出、系统关机和任务管理器关闭走清理路径。隐藏时暂停设备列表重绘，继续处理原始输入和异常。TrayHost 管理通知图标、菜单和 ShortcutBadge 的生命周期。提示块按主屏工作区与 DPI 排布，使用不激活且可穿透的置顶窗口。

退出键在助手运行时注册。紧急恢复键在分离期间单独注册。退出键冲突时显示托盘退出方式，不改用其他全局组合键。预览模式不注册热键、托盘或设备采集。

## 0.6.0 窗口、菜单和拖动

见 [MouseMux 3.0.59 本机组件和公开行为分析](MOUSEMUX.md)。保留 0.5 主屏原生鼠标通路，增加以下独立实现。

- 系统指针在副屏时，实体鼠标按下先被拦截。要求 60 ms 内收到活动罗技相对接口的同一按下、对应键仍按住、笔未接触、粉色箭头可见且与记忆点相符。若指针已在主屏其他位置、目标是本程序或定位前后窗口句柄不一致则取消。校验成功时用带本程序标记的 [SendInput](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput) 发送一枚鼠标按下。系统权限限制保持不变，失败不重试。只转交正在发生的按下，禁止延迟重放整个点击。
- 由物理松开结束转交。发送期间发生重入并已吞掉物理松开时，配对发送一次释放。停止时仅尝试释放仍由本程序转交的按键。若被强制终止不能保证执行清理，真实松开由系统接收。程序没有能力锁住窗口内容，窗口重排与驱动竞争仍可造成误点。
- 用 [GUITHREADINFO](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-guithreadinfo) 读取前台菜单标志，右键释放后另给自绘菜单 2.5 秒保护。操作中发现共享位置进入绘王屏且没有笔接触时尝试回到主屏。250 ms 内第 5 次需要纠正则停止。笔画期间独立累计每个罗技相对包，避免多个包共用一个移动标记时丢失位移。切回首包和粉色箭头位移仍按原始计数，未重建 Windows 加速曲线。

## 0.5.0 原生切换

用户实测 0.4.0 点击后窗口未升到前面，标题栏三个按钮失效。旧路径使用 ClientRoute.Local 排除了非客户区。向客户区投递按键也不会自动完成 [WM_MOUSEACTIVATE](https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-mouseactivate) 与 [WM_NCHITTEST](https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-nchittest) 流程。强制切换还受到 [SetForegroundWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setforegroundwindow) 的限制。

参考下文 openMouse 交替使用共享指针的思路。C# 实现见 dual/NativeSwitch.cs。Gate 在低级事件回调中只做状态判断，不定位窗口或调用外部进程。主屏已对齐时放行真实按键，由 Windows 决定激活、双击、捕获和非客户区操作。原生切换模式不会发送合成点击、系统命令或置顶目标应用。除后台滚轮外不经过客户区消息分发。

- 主屏位置只从普通主屏鼠标事件和经过来源检查的罗技相对移动更新。识别到副屏笔活动或轮询发现系统光标离开主屏时，标记为等待切回。鼠标按下期间保护拖动，鼠标活动后 180 ms 内尝试减少副屏模拟悬停干扰。带模拟标记的输入也可能来自其他软件。
- 笔按钮按下到释放期间保护笔画，独立 HID 接触或压力提供最长 250 ms 的补充保护。判断基于能收到的事件，无法覆盖所有驱动路径。系统允许驱动和其他应用直接改变共享位置，窗口切换也可能让 Krita 失焦。
- 仅在收到对应的鼠标移动且 100 ms 内取得活动设备原始包后，尝试用 [SetCursorPos](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setcursorpos) 还原位置并回读。计时器、笔抬起、单独的按键或滚轮均不会触发定位。切换前被拦截的按键配对丢弃。该机制无法建立两个独立的系统焦点。
- 定位失败、系统事件和原始输入持续失配、桌面不可用或其他相对鼠标参与时停止。退出无需恢复驱动或系统设置。新模式仍与旧版共享热键、时间上限和停止路径。

## 0.4.0 自动选窗

核对了 Apache-2.0 项目 [openMouse](https://github.com/alstonmendonca/openMouse) 的 [src/main.cpp](https://github.com/alstonmendonca/openMouse/blob/main/src/main.cpp)，本次查看的文件 Git blob 为 `87b928d2730e2ac6f032650c0ccddd0d6177e4fd`。它按坐标查找窗口，按下时转交共享光标，拖动期间保护持有者，滚轮也可能改变系统指针位置。雪玉纱参考位置命中和拖动归属两项原则，独立实现 C# 路由。没有复制源码、打包其程序或移植键盘处理。

原生指针留给笔。dual/MouseSeat.cs 只累计指定接收器的相对运动。dual/Route.cs 中的 ClientRoute 每次按[WindowFromPoint](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-windowfrompoint)查找当前窗口，校验主屏范围、PID、可见性和客户区。通过窗口消息发送操作，跳过本进程及无法访问的目标。没有隐藏系统指针、全局限制坐标、移动系统光标或强制焦点。

- 移动和点击使用相对客户区的有符号坐标，[滚轮](https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-mousewheel)使用屏幕坐标。双击参考系统时间、距离和[目标窗口类的双击标志](https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-lbuttondblclk)。
- 第一枚按键按下时固定窗口，在窗口外移动也保留拖动归属。全部按键松开后重新命中。目标关闭、禁用或失效时撤销拖动，忽略无配对释放。窗口拒收时保持系统权限限制，不提权重试。
- 未复制系统级焦点、捕获或按键状态。使用当前系统光标坐标或直接查询硬件的应用仍可能不响应。汇总数量只反映消息排队结果。测试通过进程白名单限制命中范围，避免操作其他窗口。

## 决策记录

首版为独立实现，按 MIT 发布，无第三方代码或驱动随包分发。参考资料于 2026-12-18 核对。

| 来源 | 可借鉴之处 | 取舍 |
| --- | --- | --- |
| [openMouse](https://github.com/alstonmendonca/openMouse) | Apache-2.0，多鼠标识别、所有权切换、拖动保护和恢复机制 | 其主路径包含抑制与注入，未确认支持这款绘王的原生压感。不移植到只读进程 |
| [EitherMouse](https://github.com/gwarble/EitherMouse) | AutoHotkey 实现的分鼠标设置 | [脚本头](https://raw.githubusercontent.com/gwarble/EitherMouse/main/EitherMouse.ahk)保留全部权利，未核实到适用的开源许可。仅参考交互 |
| [OpenTabletDriver](https://github.com/OpenTabletDriver/OpenTabletDriver) | LGPL-3.0，用户态数位板驱动 | [设备表](https://opentabletdriver.net/Tablets)列有 Kamvas 12，不能据此确认 Gen 3 的全部功能。[Windows 安装说明](https://opentabletdriver.net/Wiki/Install/Windows)提到部分设备需要 WinUSB。保留官方驱动 |
| [MouseMux 手册](https://www.mousemux.com/pages/manual/) | Switched 下点击权轮流使用，Multiplex 尝试不同窗口同时点击。Ballistics 会改变相对运动手感 | 仅作功能参照，在线手册可能与 3.0.59 有差异。不读取其内部状态、不使用用户编号、不处理其授权 |

## 数据通路

- src/Native.cs 定义 x64 互操作结构。POINTER_INFO 为 96 字节，末尾有对齐填充。POINTER_PEN_INFO 的压力在偏移 104。
- src/Input.cs 用 [Raw Input](https://learn.microsoft.com/en-us/windows/win32/inputdev/about-raw-input) 按设备句柄分流，只注册 01/02 Mouse、0D/02 Pen、0D/01 Digitizer。使用 INPUTSINK 和 DEVNOTIFY。窗口线程先读取 WM_INPUT，再交给默认窗口过程清理。没有注册键盘或整页通配符。
- GetRawInputDeviceInfo 取得预解析数据，按报告 ID 和链接集合用 [HidP_GetUsageValue](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/hidpi/nf-hidpi-hidp_getusagevalue) 读取坐标、笔尖压力和倾角。按钮用 HidP_GetUsages。解析每个 RAWHID 批次，要求同一报告同时有 X 和 Y。HID 倾角显示原始逻辑值，未换算物理角度。独立分包的轴、厂商私有报告、多笔并发关联仍需适配。
- 窗口线程在消息有效期内调用 [GetPointerPenInfo](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getpointerpeninfo)，按 [penMask](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-pointer_pen_info) 判断字段，压力按 1024 归一。窗口无事件不能推出系统关闭了 Windows Ink。此通道不读取其他进程消息。
- src/Layout.cs 在创建窗口前启用 Per Monitor V2 的进程中读取屏幕物理矩形、有效 DPI、显示器 ID 和 EDID 名称。按[虚拟桌面坐标](https://learn.microsoft.com/en-us/windows/win32/gdi/the-virtual-screen)保留负原点，归一化端点乘宽高减一。屏幕变化后延时重枚举。设备路径哈希只用于本机偏好。
- src/Main.cs 管理消息、快捷键、托盘和配置，src/View.cs 负责绘制，src/Diagnostics.cs 生成摘要。输入到达即处理，约 30 Hz 刷新可见面板，最小化不绘制。每个设备保留最新样本和聚合计数，日志只保留 12 条状态。扫描更换和退出释放 HID 缓冲。
- tests/Tests.cs 构造内存报告。测试中固定的 256C:2017 和报告 10 仅标识已知测试夹具。生产解析器从描述符获取字段及范围。

## 真正独立操作的障碍与路线

Raw Input 提供设备来源，没有独立桌面点击目标。传统桌面鼠标共享指针，[SetCapture](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setcapture) 同一时刻只有一个捕获窗口，其他窗口能因点击成为前台。分离笔和鼠标的读数无法自行阻止驱动提升出的鼠标事件。把共享光标挪回去会干扰拖动和笔画。全局 [RegisterPointerInputTarget](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerpointerinputtarget) 需要 UIAccess 并重定向该类指针，不适合作为旁路监听。

[Krita 5.3 数位板设置](https://docs.krita.org/en/reference_manual/preferences/tablet_settings.html)支持 WinTab 和基于 Windows Ink 的指针输入。两者要分别验证。根据 [WinTab 参考](https://developer-docs.wacom.com/docs/icbt/windows/wintab/wintab-reference/)，DLL 由驱动提供。首版未加载 WinTab，也没有创建可能改变上下文优先级的笔上下文。

推荐先验证官方驱动能否保留原始笔流并停用其系统指针输出。若可行，尝试在 Krita 内部把独立笔流分派给画布，保留压力、侧键、倾角与笔画生命周期。必须处理原有驱动事件去重、缩放旋转和失焦。若驱动仍强制移动系统指针，应用内适配只能处理绘画一端。此时需要重新评估厂商接口或独立驱动的兼容性和回滚成本。0.4.0 已验证两个自有进程之间的窗口消息投递，第三方应用兼容性仍需独立验收。
