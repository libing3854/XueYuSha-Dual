# 开发说明与技术选型

## 0.8.2 双向失配复核

- InputHealth.Stream 在移动发生时记录当时是否按住按键。到期检查不再用后来按下的按键推断旧移动属于拖动。超时阈值保持不变。健康检查用于决定何时放行，永远不能批准代点。
- InputHealth.OnlyNativeEdges 只允许可确认已交给 Windows 的主屏按键序列。独立的原生按下、已确认原生按下后的释放均可卸钩等待。NativeSwitch.CanYieldNative 排除助手拦下或转交的按键、落笔和指针争用。Gate.PauseIdle 先卸钩再清空失配记录，移交原生拖动时只清除本地跟踪，不调用模拟松开。
- ProbeMouse 在无钩子的阶段比较选中设备的两次新移动与系统指针的实际位置变化，坐标只用于内存相等性检查。按键、滚轮、笔接触或不可读桌面中断采样。位置变化只能证明系统有响应，不能单独确认设备身份。复核不定位、不转交输入。重新挂接前仍要检查按键状态、会话和两次布局。
- GapLimit 从首次允许复核起使用 30 秒固定窗口，三次移动最小跨度分别为 12、100、250 ms。第四次直接停止，避免持续失联时循环挂接。每次复核有单独的 30 秒截止时间。取消、锁屏或退出不能重新启动。

## 0.8.1 输入恢复

- InputHealth 仍以 350 / 450 ms 识别单向失配。只对系统侧等待原始包超时开放复核。必须为原生切换、已知布局、没有当前按键或笔画。若队列里有按键，只允许逐对核实已直接放行的主屏原生按下与释放。拒绝未配对、被拦截、转交、时序错乱和反向失配。
- Panel.InputMismatch 将取消旧意图并复用 Gate.PauseIdle 卸钩。等待期间不创建转交，不回放旧动作。用 [GetMessageTime](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getmessagetime) 判断投递时间，跳过暂停后前 100 ms 的输入以及滞留超过 100 ms 的包。已选设备的两次纯相对移动需相隔 12 至 750 ms，按钮或滚轮打断采样。比较时使用进程内对象身份。
- 之后至少间隔 150 ms 复核两次布局。等待总期限 30 秒，不随重复通知延期。恢复后 30 秒内再次失配直接停止，防止循环挂接。出现 pause mouse-check 后查找同一 run 的 resume mouse-confirmed 或 stop。只写分类、耗时和计数，不获取新开应用名或窗口标题。

## 0.8.0 位置记忆与桌面复核

- 0.7.5 的 Drain 在一次 [GetCursorPos](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getcursorpos) 失败后立即停止。该调用要求当前桌面为输入桌面。旧日志没有具体错误码，无法由此确定触发场景。现在立即保存 Win32 错误码，进入 LayoutReview，不尝试切换或访问安全桌面。
- 第一次失败后先沿用空闲检查及卸钩流程。普通布局通知仍限两秒。由桌面读取失败发起的复核上限 30 秒，首次等待 180 ms，继续不可读时每 250 ms 重试并清除已匹配次数。两次可读且相隔至少 150 ms 的一致结果才可继续。重复通知不延长期限。
- 面板向 [WTSRegisterSessionNotification](https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtsregistersessionnotification) 注册当前会话。收到[锁定、控制台或远程断开](https://learn.microsoft.com/en-us/windows/win32/termserv/wm-wtssession-change)立即停止，不在解锁时重新启动。注册结果写入 enabled 的 sessionEvents。系统未提供通知时，仍受桌面可读性和超时限制。
- Mode.Remember 采用被动 Gate，Start 跳过鼠标钩子，不创建窗口投递路由。只允许相对移动触发 RememberMove。再次核对鼠标键及屏幕范围后才调用 SetCursorPos。操作系统下发原始包和读取真实位置的时序仍可能不同，最终定位前的检查并非原子操作。
- PenSources 使用当次 Device 实例分别记录笔接触，忽略没有新有效坐标的报告。默认保留近期接触的保护窗口。严格模式与位置记忆要求已确认笔源明确释放，不接受其他集合的悬停。设备通过相对移动或接触确认，不把描述符可读等同于有效笔输入。
- Setup 和 Devices 负责界面和绑定。只有 Windows 主屏和已识别的扩展绘王屏可分配，防止助手映射与原厂驱动不一致。多块候选屏时需要手动选择。Bindings 使用同目录临时文件替换设置，不保存输入轨迹或原始路径。

## 0.7.5 误停修复

- `dual/Stability.cs` 的 InputHealth 区分原始包与低级鼠标事件。移动及垂直滚轮各有一条待确认记录，左右按键按顺序匹配，最多 32 条。移动允许合并。原始包单边等待上限 350 ms，系统侧 450 ms。到期时若没有按住鼠标且单边移动跨度小于 100 ms，计入一次 isolatedMoves 后清空。按键、滚轮、持续单向移动及拖动异常保持保护。计时只判断通路状态，不提供来源身份或点击授权。
- `dual/NativeSwitch.cs` 丢弃超过 100 ms 的移动和滚轮意图。待转交按下仍限 60 ms，必须核对当前罗技设备、按下、粉色标记、精确落点和目标窗口。按键队列未配完时不批准转交。坐标核对和系统发送仍非原子操作。
- `dual/DisplayState.cs` 通过 [QueryDisplayConfig](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-querydisplayconfig) 查询活动路径。两个 x64 数组由调用方持有，按有效返回长度读取。比较路径、旋转、缩放、显示接口、主副屏位置和 DPI，以及所选鼠标对象和笔集合。设备路径仅在内存比较。不能建立基准时，后续变化通知直接触发停止。
- 原生切换空闲时暂停 Gate 并卸钩。LayoutReview 等最后一次通知后 180 ms 读取，再间隔至少 150 ms 复核。总期限从第一条通知算起两秒，不续期。恢复前重查同一会话、热键和按键状态。停止时取消复核，已销毁的 Gate 不能再次启动。系统通知到达前的硬件变化仍有竞争窗口。
- `dual/Session.cs` 以会话内命名事件唤回同版本。另查同名进程提示冲突，不结束进程。重命名的旧版无法可靠发现。常规日志限后台队列 128 条，退出最多等 500 ms，内存导出独立保留最近 128 条。诊断只传入固定类别、时间、版本、随机编号、状态和计数。不要添加窗口标题、路径、序列号、坐标或输入内容。

## 0.7.4 转交和恢复

- NativeSwitch 在实体按下时判断两秒暂停是否结束。暂停中拦下的按下和松开仍配对丢弃，不能创建 pendingButton 或增加失败计数。冷却不阻止实际主屏点击。提示块优先显示落笔保护。
- Gate.ReturnMouse 仅允许主屏内移动每轴偏差不超过两像素。TransferPress 在定位后读取实际坐标、重新查询目标窗口、再次读取位置，CompletePress 最后检查落点、窗口、按键和时效。检查与系统接收按下无法做到原子操作，仍有竞争风险。
- 松开后菜单保护期内，250 ms 窗口内第 5 次纠偏需求改为放弃纠偏，记住主屏位置并等待鼠标切回。拖动时持续争用仍停止。拒绝转交按下只丢弃本次动作。若已经转交按下且需要模拟释放时失败，设置故障标记，回调直接放行，停止时提示用户检查按键。不跨窗口重试。
- 日志记录 launch、enable-request、stop 和 exit。enable-request 在安装钩子前写入，不能作为开启成功的凭证。stop 在卸钩后写入，elapsedMs 从请求开始计算。missedMoves 表示回定位失败，refusedDowns 表示系统拒绝模拟按下，cooldowns、repairs 和 menuYields 分别表示暂停、纠偏成功和菜单让出次数。仅使用进程内随机编号关联日志。只读目录可能没有日志。

## 0.7.3.1 转交冷却

连续点击转交失败改为暂停两秒，指针定位与按键转交失败只放弃本次操作。当时两像素容差也用于点击，且暂停可能被重复延长，见 0.7.4 修订。钩子异常、队列溢出、指针持续争用、设备失联和显示布局变化等仍可触发保护。

## 0.7.3 点击失效保护

旧版把副屏鼠标模拟按下保存在 penButtons，只在收到同一路径释放时清除。缺少该消息时，即使独立压力保护过期，左右键仍可能被拦截，滚轮继续单独转发。另一路径中，系统指针回到主屏但偏离记忆点也可能让点击继续走转交分支。

- 原生切换模式在钩子之外核对状态。按下满 600 ms，近期没有笔接触，且 Windows 确认对应鼠标按钮未按住时，解除过期的笔锁定。鼠标按下满 250 ms 后，只有 Windows 和选中设备均未报告按住才清理相应鼠标状态。只查询左右鼠标键，不查询键盘。悬停标志优先于残余压力。
- 没有笔接触和未配对按键时，系统指针回到主屏可以重新对齐，即使它和上次记忆点不同。主屏原生按下优先放行。清理状态不会模拟点击。
- 未检测到近期接触时，累计被拦截且未转交的完整按下与松开。连续三次失败且相邻间隔不超过 4 秒，重置计数并暂停转交两秒，托盘提示后自动恢复，不停止分离。正常放行或转交重置计数。此保护不检测应用实际响应，也不恢复会话计时器。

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
