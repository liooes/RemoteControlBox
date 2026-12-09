# 远控盒调试工具（RemoteControlBox）

绍兴科飝电气"远控盒"的 Modbus RTU 上位机调试工具。原项目写于 2018 年（.NET Framework 4.8 + WinForms），
2026 年按现代 .NET 桌面应用的做法整体重构：**.NET 10 + WPF + MVVM + 依赖注入 + 结构化日志 + 单元测试 + CI**。

![主界面](docs/screenshot-main.png)

## 1. 能做什么

- 实时显示输出电压、输出电流、运行状态、稳压/稳流状态、通讯状态
- 启动与停止合成一个按钮（运行中红色"停止输出"，停止时蓝色"启动输出"），稳压 / 稳流用分段控件切换
- 写入设定电压、设定电流、软启动时间（带范围校验与协议换算）
- 可改串口参数（端口 / 波特率 / 校验位 / 停止位）与从站地址
- 额定电压、额定电流可标定，修改需密码（防现场误改）
- 通讯异常、CRC 错误、设备异常码都有中文提示，并落盘日志
- 另有命令行版 `rcb`：批量读、写设定值、启停、无硬件自检，适合产线批检与脚本调用（见第 3 节）

### 界面

按 Apple HIG 的思路重做：浅灰底 `#F5F5F7` + 白色圆角卡片、单一强调色 `#0071E3`、无边框自绘标题栏、三级文字层次。
所有过渡走三阶贝塞尔 `cubic-bezier(0.4, 0, 0.2, 1)`（`Themes/CubicBezierEase.cs`，牛顿迭代反解 x，非固定档位的缓动），
启停按钮的蓝↔红是 280 ms 颜色插值，按下缩到 0.97，悬停叠白 13%。

| 快捷键 | 动作 |
| --- | --- |
| `Ctrl` + `,` | 打开设置 |
| `F5` | 刷新串口列表 |
| `Enter` | 焦点在设定值输入框时直接写入 |

系统关闭"在 Windows 中播放动画"时自动跳过首帧入场动效，尊重辅助功能设置。
写设定值这类成功反馈用底部浮层轻提示（2.6 s 自动消失），不再弹模态框打断操作；只有失败才用对话框。
无边框窗口最大化时按显示器工作区钉尺寸（`Views/BorderlessWindowSizer.cs`），不会盖住任务栏。

## 2. 快速开始

### 直接运行

```
RemoteControlBox.exe            # 图形界面，连接真实设备
RemoteControlBox.exe --demo     # 图形界面，连内置模拟器，不需要硬件

rcb.exe demo                    # 命令行版：无硬件自检
rcb.exe read --port COM4        # 命令行版：读一次
```

> `--demo` 会自动连上模拟设备、写入 6 V / 250 A / 10 s 并启动输出，窗口标题带"（演示模式）"。
> 用来给客户演示界面、培训现场人员，或区分"软件问题"还是"接线问题"。

### 从源码构建

```powershell
dotnet build -c Release          # 需要 .NET SDK 10.0 或更高
dotnet test                      # 117 个单元测试
dotnet run --project src/Rcb.App -- --demo
dotnet run --project src/Rcb.Cli -- demo
```

> 用 Visual Studio 直接双击 `RemoteControlBox.sln` 打开，解决方案里已按 `src` / `tests` 分好两个文件夹。
> 目标框架是 .NET 10，需要 **VS 2022 17.14 以上或 VS 2026**，并装好 .NET 10 SDK；老版本 VS 会提示"目标框架不受支持"。

## 3. 命令行版 rcb

产线批检、远程脚本、CI 冒烟都用它：无界面、可管道、可输出 JSON、有明确退出码。

| 命令 | 作用 |
| --- | --- |
| `ports` | 列出本机串口（自然排序，COM2 在 COM10 前） |
| `read` | 读一次电压 / 电流 / 运行状态 |
| `monitor` | 持续读数，`--interval` 控周期，`--json` 输出 JSON Lines |
| `set` | 写设定电压 / 电流 / 软启动时间（可只写其中一项） |
| `start` / `stop` | 启动 / 停止输出 |
| `mode` | 切换 `voltage`（稳压）/ `current`（稳流） |
| `demo` | 用内置模拟设备跑一遍自检脚本，六项断言全通过才返回 0 |

```powershell
# 产线单机点检：读一次，脚本判断 JSON 里的 running / voltage
rcb read --port COM4 --json

# 批量调试：写设定值 → 启动 → 每 500 ms 采一次，采 20 次
rcb set --port COM4 --voltage 6 --current 250 --soft-start 10
rcb start --port COM4
rcb monitor --port COM4 --interval 500 --count 20 --json

# 上位机 + 通讯链路体检（不需要接设备）
rcb demo --count 5
```

JSON 输出（`read --json`）：

```json
{
  "ok": true,
  "device": "COM4 (9600,8,None,Two)",
  "slaveAddress": 1,
  "voltage": 6.02,
  "current": 250.19,
  "running": true,
  "state": "运行",
  "timestamp": "2026-12-09T11:06:06.973+08:00"
}
```

退出码约定，脚本据此分流：

| 码 | 含义 |
| --- | --- |
| 0 | 成功 |
| 2 | 参数错误（命令不存在、缺 `--port`、取值越界） |
| 3 | 串口打不开 / 被占用 |
| 4 | 通讯失败（超时、CRC、帧结构不符） |
| 5 | 设备返回异常应答（非法地址、非法数据值） |
| 6 | 本地 IO 错误 |
| 130 | 被 Ctrl+C 中断 |

`--verbose` 把逐帧十六进制收发写进 `%LOCALAPPDATA%\Rcb\logs`，与界面版共用同一个日志目录。

## 4. 架构

```
┌──────────────────────────────┐
│  Rcb.App  (net10.0-windows)  │  WPF + MVVM：View / ViewModel / DI / 日志 / 设置 / 凭据
└───────────────┬──────────────┘
                │ 只依赖抽象
┌───────────────┴──────────────┐
│  Rcb.Core (net10.0)          │  协议编解码 + 事务客户端 + 设备模拟器，零硬件依赖、可单测
└───────────────▲──────────────┘
                │ IRcbTransport
┌───────────────┴──────────────┐
│  Rcb.Serial (net10.0)        │  System.IO.Ports 实现：端口生命周期、帧切分、超时
└──────────────────────────────┘
```

依赖方向永远向下：**App / Cli → Core ← Serial**，Core 不知道串口存在，所以协议逻辑可以脱离硬件测试。
图形界面和命令行共用同一套协议与串口实现，不存在"两个版本行为不一致"的老问题。

| 目录 | 内容 |
| --- | --- |
| `src/Rcb.Core/Protocol` | CRC16、请求构造、应答校验、帧长判定、异常类型 |
| `src/Rcb.Core/Devices` | `RcbClient`（事务 + 重试）、`RcbScaling`（工程量换算）、`RcbDeviceSimulator` |
| `src/Rcb.Serial` | `SerialPortTransport`（`IRcbTransport` 的串口实现）、`SerialConnectionSettings` |
| `src/Rcb.App/ViewModels` | `MainViewModel`、`SettingsViewModel`（CommunityToolkit.Mvvm 源生成器） |
| `src/Rcb.App/Services` | `DeviceSession`（连接生命周期 + 轮询）、`DeviceState`（界面绑定状态） |
| `src/Rcb.Cli` | `rcb` 命令行：参数解析、命令执行、文本 / JSON 渲染，全部逻辑可被测试注入输出流 |
| `tests` | xUnit：协议、换算、客户端重试策略、串口参数校验、模拟器端到端、命令行端到端 |

厂家给的原始文档（《远控盒通讯协议》《远控盒设计文档》）保留在 `docs/reference/`，`docs/PROTOCOL.md` 即由这两份整理而来；两份原件里的矛盾之处见 `PROTOCOL.md` 第 6 节。

## 5. 与原版（2018）的逐条对照

原版不是"写得烂"，而是**在 UI 线程上用轮询和 `Thread.Sleep` 拼出来的**。下面每条都对应到现在的实现。

### 稳定性

| 原版问题 | 现在 |
| --- | --- |
| 三个按钮里 `while(i==0){ if(!rcb.isBusy) ... }` 在 UI 线程空转，与两个 100 ms 轮询线程抢一个非原子 `isBusy` | 全部改成 `async/await` 命令，`RelayCommand` 的 `CanExecute` 自动禁用按钮，不再有忙等 |
| 未打开串口就点按钮 → `rcb` 为 `null` → `NullReferenceException` → 进程直接退出 | 未连接时命令不可执行；`DeviceSession` 对未连接调用抛明确异常并提示 |
| `getBoxCommState()` 开头 `strspRevData[0] = 255`，首次调用数组为 `null` → 后台线程未捕获异常 → 进程结束 | 接收缓冲由 `List<byte>` 累积，长度由协议推算，不存在"先假设数组非空" |
| `getBoxState()` 直接 `brev[3]`，无长度判断 | `RcbResponse.Validate` 依次校验长度、从站地址、CRC、异常位、功能码，全部有明确异常类型 |
| 轮询线程收到数据后 `Dispatcher.Invoke` 回 UI，与空转主线程互相等待 | 后台任务只更新标量属性，WPF 自动把绑定更新编组到 UI 线程；命令刷新显式 `SynchronizationContext.Post` |
| 通篇 `catch { }` | 异常按类型分流：超时/CRC/帧错可重试，设备异常码不重试，串口 IO 错误提示重连 |

### 串口与协议

| 原版问题 | 现在 |
| --- | --- |
| 每条命令 `Close()` 再 `Open()`，几十毫秒开销 + DTR 抖动，两个线程还会抢答 | 端口只打开一次，`SemaphoreSlim` 串行化事务，一个应答对应一个请求 |
| `Thread.Sleep(50)` 猜帧长 + 单次读 `BytesToRead` | `FrameDecoder` 按功能码推算期望帧长，配合 deadline 循环读，天然处理粘包/半包 |
| 没有超时、没有重试 | 每帧有超时（默认 500 ms），失败按配置重试（默认 2 次），超时消息里带已收到的十六进制字节 |
| 接收侧根本没校验 CRC（注释却写"CRC 校验成功"） | 每帧都校验 CRC，失败抛 `RcbCrcException` 并触发重试 |
| `Thread.Abort()` 释放线程，先置空再 Abort 有竞态 | `CancellationTokenSource` 取消 + `await` 轮询任务退出，无强制终止 |

### 功能 Bug

| 原版问题 | 现在 |
| --- | --- |
| `UITwo` 无条件调 `setUserPwd(pwd1,pwd2)`：两个框都空也会执行，改额定值会把密码**清成空串** | 密码只在"设置/重置"动作里写；PBKDF2-SHA256（21 万次迭代、随机盐）存 `%APPDATA%\Rcb\credentials.json`，比对用固定时间比较 |
| `setRateVoltageCurrent` 用 `\|\|` 应为 `&&`，`float.Parse` 无保护 | 逐项校验 + `TryParse`，错误以中文提示显示在按钮上方 |
| 上限判 65535，与协议的 0~4096 冲突；超范围时 `formatLenFourAndHex` 会拼出非法帧 | 换算层 `RcbScaling.ToRaw` 超满量程直接抛异常，永远不会发出非法寄存器值 |
| `Substring(0, Length-1)` 当"保留一位小数"（截断而非四舍五入，空值抛异常） | `ToString("F1")` + 四舍五入（`MidpointRounding.AwayFromZero`） |
| 波特率列表里的 `"43000"` 是笔误 | 修正为 `38400`，并加了一条防回归测试 |
| 12 位量化下 1000 A 量程约 0.24 A/LSB，界面却显示两位小数（虚假精度） | 界面显示一位小数，同时把"测量分辨率"明确写在运行信息里（`0.003 V / 0.244 A 每码`） |

### 工程卫生

| 原版问题 | 现在 |
| --- | --- |
| 176 个文件 28 MB，77 个 `bin/obj/.vs/*.suo` 和 `.exe/.pdb` 进库 | `.gitignore` + 只提交源码；解决方案/项目/包版本集中管理（`Directory.Build.props`、`Directory.Packages.props`） |
| `readme.txt` 内容是 Git 教程练习文本，`LICENSE.txt` 内容是 `1322312` | 真正的 README、`docs/PROTOCOL.md`、MIT LICENSE |
| 同一份 `RemoteControlBox.cs` / `SerialPortHelper.cs` 在两个工程各存一份，Console 工程还引用已编译的 `SerialPortHelper.dll` | 单一实现：`Rcb.Core` + `Rcb.Serial` 两个类库，界面版与命令行版都只引用项目 |
| 仓库里带 DevExpress / STC-ISP / sscom 等第三方二进制 | 全部移除，只依赖 NuGet 上的开源包 |
| 没有编译告警约束 | `TreatWarningsAsErrors` + `AnalysisMode=Recommended` + `Nullable=enable`，当前 **0 警告 0 错误** |
| 无自动化测试 | 117 个单元测试，含模拟设备的端到端闭环与命令行端到端，CI 每次提交自动跑 |

## 6. 配置

两层配置，出厂默认值在 `appsettings.json`（随程序发布），用户改动落在用户目录，避免装到 `Program Files` 后写配置文件失败。

![设置窗口](docs/screenshot-settings.png)

| 文件 | 用途 |
| --- | --- |
| `appsettings.json`（exe 同级） | 出厂默认值：串口参数、标定值、轮询周期 |
| `%APPDATA%\Rcb\settings.json` | 用户保存的参数（界面改动写这里） |
| `%APPDATA%\Rcb\credentials.json` | 修改额定值用的口令散列 |
| `%LOCALAPPDATA%\Rcb\logs\rcb-*.log` | 按天滚动，保留 14 天 |

`settings.json` 结构：

```json
{
  "Serial": { "PortName": "COM4", "BaudRate": 9600, "DataBits": 8, "Parity": "None", "StopBits": "Two", "SlaveAddress": 1 },
  "Calibration": { "RatedVoltage": 12.0, "RatedCurrent": 1000.0 },
  "Polling": { "IntervalMilliseconds": 200, "TimeoutMilliseconds": 500, "Retries": 2 },
  "AutoSwitchToVoltageOnConnect": false
}
```

- 配置文件损坏时不会崩：自动备份成 `settings.json.broken-时间戳` 并回退默认值。
- 写入是原子的（先写 `.tmp` 再 `File.Move` 覆盖），断电不会留下半个 JSON。
- `AutoSwitchToVoltageOnConnect` 默认 `false`——原版连上就静默把设备切到稳压，属于危险行为。

## 7. 排错

1. 看界面底部红色错误行，或命令行版打印的那行原因。
2. 看日志 `%LOCALAPPDATA%\Rcb\logs\rcb-*.log`，里面记录了每一帧的十六进制收发（`[DBG]` 级别；命令行版需要加 `--verbose`）。
3. 把日志里的收发帧和 `docs/PROTOCOL.md` 第 5 节对比，能立刻区分"线没接好"和"指令算错了"。
4. 想复现问题又不方便接设备时，用界面版 `--demo` 或命令行版 `rcb demo` 跑一遍同样的流程。

命令行排错时先看退出码：3 是串口层（线/驱动/占用），4 是协议层（波特率、地址、干扰），5 是设备明确拒绝（地址或数值非法）。

## 8. 已知限制

- **未与真实远控盒联调。** 串口层、协议实现、界面都只经过单元测试与模拟器验证，
  第一次上真机时请先用 `docs/PROTOCOL.md` 的范例帧对拍，再改设定值。
- `WriteSetpointsAsync` 用三次功能码 06 依次写入，**不是原子操作**；中途失败会停在第几条，
  日志里能看到具体是哪一帧失败。协议里的功能码 16（批量写）固件未验证，故未使用。
- 设备不提供"当前处于稳压还是稳流"的回读，界面上的控制模式只反映**本次会话下发过**的命令，重连后显示 `—`。
- 12 位量化决定了精度上限：额定 1000 A 时约 0.24 A/码，界面按一位小数显示，不要当成更高精度的仪表。
- 修改额定值需要口令，这是**防误改的软约束**，不是安全边界：口令散列存在本机用户目录，能改文件的人自然也能绕过。
- 命令行版与界面版共用同一套协议与串口代码，联调结论一致；`rcb demo` 只证明"上位机内部链路与时序"正确，**不证明现场接线正确**。

## 9. 许可

MIT，见 [LICENSE](LICENSE)。协议文档与设备固件归绍兴科飝电气所有。