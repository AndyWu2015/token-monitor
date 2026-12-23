# DeepSeek 今日消耗（Windows 悬浮窗）

一个轻量的 WPF 桌面组件：常驻屏幕右上角、始终置顶，定时查询 DeepSeek 账户余额，并通过相邻两次余额的下降金额估算今日消耗。只使用 .NET Framework 4.7.2 和系统自带组件，**没有 NuGet 依赖**。

![悬浮窗预览](docs/preview.png)

## 功能

- 启动后立即查询 `GET https://api.deepseek.com/user/balance`，将余额保存为今日基准。
- 默认每 60 秒轮询，可在设置中改为 15 秒到 1 小时。
- 更紧凑的竖向悬浮窗：窗口 `108×132`，可见卡片 `88×112`。卡片内分两行显示 `DeepSeek` 和 `今日消耗`，两行都从内容区左边缘起排，今日消耗的字号也已缩小。
- 今日消耗和余额都固定显示两位小数，金额不带货币符号；查询失败时保留上一次结果并显示错误原因，下一轮自动重试。
- 底部时间行与余额之间保留一段间距，成功刷新后只显示 `HH:mm:ss` 时间；最小化横线与时间文本垂直居中对齐，按钮随内容宽度左移，右侧不再保留大块空白。
- 设置窗口新增“金额单位”文本框：输入内容会**原样**追加在今日消耗和余额数值后面，例如输入 `元` 显示为 `0.44元`、`余额 271.81元`；留空则只显示数字。单位内容较长时，对应的数额行会自动缩小以完整显示。
- 设置窗口新增“消耗补偿”金额输入，默认 `0.00`，支持最多两位小数的正负金额。保存后，今日消耗按“余额差分估算 + 消耗补偿”相加显示，例如 `0.44 + 0.50 = 0.94元`；托盘提示同步使用补偿后的金额。补偿只影响展示，不会改写保存的余额统计，悬停金额可查看拆分。
- 无边框圆角悬浮窗，始终置顶、不出现在任务栏；按住卡片空白处可拖动，位置自动记住。
- 主界面只保留右下角的最小化按钮，点击后隐藏到系统托盘；刷新和设置移到托盘右键菜单，不再占用悬浮窗空间。
- 托盘图标双击可恢复悬浮窗，右键菜单可立即刷新、设置、重置今日统计或退出。
- 同一自然日重启程序不会重置基准；余额增加（充值/赠金）不会冲减已累计的消耗。
- 北京时间零点自动切换统计日期，用新一天首次观察到的余额作为新基准。
- API Key 使用 Windows DPAPI（当前用户）加密保存，不写入日志；也支持环境变量 `DEEPSEEK_API_KEY`。

![连接失败时仍保留上次结果](docs/preview-error.png)

## 运行

环境：Windows 10/11、Visual Studio 2022 或 `.NET Framework 4.7.2` 及以上的运行环境。项目目标框架是 `.NET Framework 4.7.2`，可以直接在你已安装的 .NET Framework 4.8 上运行。

1. 用 Visual Studio 2022 打开 `TokenMonitor.sln`。
2. 确认启动项目是 `TokenMonitor`（WPF 悬浮窗），按 `F5`。
3. 第一次启动会弹出设置窗口。填入你的 DeepSeek API Key，选择轮询间隔，点击“保存”。
4. 也可以不保存 Key，改为在启动前设置用户环境变量 `DEEPSEEK_API_KEY`。环境变量优先于界面里保存的 Key。

如果跳过了首次设置，可在系统托盘右键 DeepSeek 图标，选择“设置…”重新打开设置窗口。

如果已经构建过，直接运行 `TokenMonitor\bin\Release\TokenMonitor.exe`。分发时需要把该目录下的 `TokenMonitor.exe`、`TokenMonitor.Core.dll` 和 `TokenMonitor.exe.config` 一起复制。

仓库的 `dist\TokenMonitor-1.8.0-win.zip` 是已经构建并打包好的 Release 版本，解压后直接运行 `TokenMonitor.exe` 即可。

> 如果你的 Visual Studio 提示缺少 .NET Framework 4.7.2 开发包，可在 Visual Studio Installer 中勾选“.NET Framework 4.7.2 目标包”。它只影响编译，运行时使用系统已有的 .NET Framework 4.8。

设置窗口预览：

![设置窗口预览](docs/preview-settings.png)

## 构建与测试

在仓库根目录执行（路径按你的 Visual Studio 安装位置调整）：

```powershell
& 'C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe' TokenMonitor.sln /p:Configuration=Release
.\TokenMonitor.Core.Tests\bin\Release\TokenMonitor.Core.Tests.exe
```

测试程序不依赖测试框架，会用模拟的 HTTP 响应验证余额解析、鉴权头、错误处理和余额差分算法，当前共 14 项测试。它不会访问真实余额接口，也不需要真实 API Key。

## 今日消耗怎么算

### 基准与差分

1. 当天第一次成功查询时，把返回的 `balance_infos[].total_balance` 存为该币种的基准余额，消耗为 `0`。
2. 之后每次成功轮询，用“上一次余额 − 本次余额”得到变化：
   - 结果大于 0：余额下降，把差额累加到今日消耗；
   - 结果等于 0：没有变化；
   - 结果小于 0：余额增加，视为充值或赠金入账，**不计入消耗，也不冲减已经累计的消耗**，只更新“上一次余额”。
3. 当天状态保存在本地文件中。所以同一天关闭再启动，程序仍然使用当天的基准和已累计消耗，不会把中午重启当作新的一天。
4. 到北京时间次日零点，界面先清空旧日显示，再重新查询并把当前余额设为新一天基准。

因此，今日消耗本质上是**当天观察到各次轮询之间余额下降金额的累计值**，不是从官方账单接口取得的精确值。

### 为什么充值不会把消耗减成负数

假设基准为 100 元：

| 轮询观察 | 处理 | 累计消耗 |
|---|---|---:|
| 98 | 下降 2 | 2 |
| 198 | 增加了 100，视为充值，不计入也不冲减 | 2 |
| 196 | 下降 2 | 4 |

这比直接计算 `基准 − 当前余额` 更实用：直接相减会在充值时得到负数，之后还会少算充值后的部分消费。

### 边界和限制

- **Token 数量无法从余额接口得到**。本工程按你要求的简化方案只显示金额，不显示 Token 数量。
- 第一次运行、或某天第一次被程序观察到时，基准是该时刻的余额；**启动前当天已经发生的消耗不会计入**。
- 程序必须能观察到余额变化。程序退出期间无法采样；同一天重新打开后会与上次保存的余额比较，但跨过零点且程序未运行的那段时间无法补算。
- 电脑跨午夜休眠时，醒来后的第一次成功查询余额会成为新一天的基准；从零点到该次查询之间的消耗可能漏计。
- 如果同一个轮询间隔内既有充值又有消费，最终余额可能仍然上升，该小段消费会被当作余额增加而漏计。缩短轮询间隔可以减小这种误差。
- 赠金到期、平台调账、退款等导致余额下降的情况会被当作消耗；DeepSeek 赠送余额和充值余额都计入 `total_balance`，接口的余额变化分不清具体原因。
- 余额是账户级的，因此反映的是该账户下所有 API Key 和服务的合计变化，不只是某一个项目的调用。
- 主界面优先显示 CNY 的余额和消耗，没有 CNY 时显示接口返回的第一个币种；内部会按币种分别维护基准和消耗。
- 最终以 DeepSeek 官方用量账单为准。本程序适合做实时提醒和趋势观察，不应作为财务对账依据。

## 数据与安全

| 文件（均位于 `%LOCALAPPDATA%\DeepSeekTokenMonitor\`） | 用途 |
|---|---|
| `settings.json` | 轮询间隔、金额单位、消耗补偿、悬浮窗位置 |
| `today-usage.json` | 当前统计日期、各币种基准余额、上次余额、累计消耗 |
| `api-key.dat` | 用当前 Windows 用户 DPAPI 加密后的 API Key |
| `logs\monitor-yyyyMMdd.log` | 网络、解析、保存失败等错误日志（不含 Key 和接口响应正文） |

需要删除已保存的 Key 时：先退出程序，再删除 `api-key.dat`。如果设置了 `DEEPSEEK_API_KEY` 环境变量，程序会优先使用它；可在“系统属性 → 环境变量”中移除。

开发或测试时，还可在启动进程前设置 `TOKENMONITOR_DATA_DIR`，把数据目录重定向到临时文件夹；正式运行无需设置。

悬浮窗被隐藏后仍会继续轮询。关闭悬浮窗（或托盘菜单“退出”）才会真正退出程序。

## 工程结构

```text
TokenMonitor.sln
TokenMonitor/                    WPF 悬浮窗、设置窗口、托盘、DPAPI 凭据存储
  MainWindow.xaml(.cs)           悬浮窗界面及轮询控制
  SettingsWindow.xaml(.cs)       API Key 和轮询间隔设置
  Services/                      凭据、用户设置、日志
TokenMonitor.Core/               不依赖 WPF 的核心类库
  Models/                        余额快照、每日统计状态
  Services/BalanceApiClient.cs   余额接口请求与解析
  Services/DailyUsageTracker.cs  余额差分、充值忽略、跨日重置
  Services/JsonFileStore.cs      原子 JSON 文件存储
TokenMonitor.Core.Tests/         无第三方依赖的控制台测试程序
docs/                            界面预览图
tools/UiPreview/                 开发用离屏预览工具（不属于解决方案）
tools/generate_icon.py           生成 App.ico 的脚本（已提交生成结果）
```

想调整界面可直接编辑 `MainWindow.xaml`；想调整统计规则可编辑 `DailyUsageTracker.cs` 并运行测试。

## 尚未包含

- 开机自动启动；
- 多账户切换或 Token 数量明细；
- 自动导入官方用量账单；
- 自动更新和安装包。当前是源码工程加可直接运行的 EXE，分发时复制 `Release` 目录即可。
