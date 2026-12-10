# 俄罗斯方块 · Class Tetris

这是一个使用 C# 和 Windows Forms 编写的桌面俄罗斯方块，棋盘为 **12 列 × 16 行**。程序运行时不需要联网或第三方库。

## 运行环境与启动方式

- **直接运行发布版**：Windows x64，安装 **.NET 10 (LTS) Desktop Runtime**。双击 `publish\ClassTetris.App.exe`。复制到其他电脑时，请复制整个 `publish` 文件夹，不要只复制 `.exe`。
- **使用 Visual Studio**：打开 `ClassTetris.sln`，将 `ClassTetris.App` 设为启动项目，然后按 `F5` 或 `Ctrl+F5`。需要可构建 `net10.0` 的 .NET SDK 以及 Visual Studio 的“.NET 桌面开发”组件。
- **使用命令行**：在本 README 所在目录运行这些命令，首次还原单元测试项目需要可用的 NuGet 源或本地缓存。

```powershell
dotnet restore .\ClassTetris.sln
dotnet build .\ClassTetris.sln -c Release --no-restore
dotnet run --project .\ClassTetris.App\ClassTetris.App.csproj -c Release --no-build
dotnet test .\ClassTetris.sln -c Release --no-build
dotnet publish .\ClassTetris.App\ClassTetris.App.csproj -c Release --self-contained false -o .\publish
```

## 操作与规则

| 操作 | 按键 |
| --- | --- |
| 开始 / 继续 / 结束后再玩 | `Enter` |
| 左右移动 | `←` / `→`，或 `A` / `D`，可长按；两方向同时按住时停止横移 |
| 加速下落 | `↓` 或 `S`，可长按 |
| 顺时针旋转 | `↑`、`X` 或 `W` |
| 逆时针旋转 | `Z` |
| 直接落底并锁定 | `Space`（空格） |
| 暂停 / 继续 | `P` 或 `Esc` |
| 重新开局 | `R` |
| 切换 AI 托管 | `F2` |

右侧按钮也可用鼠标操作。方块下方的轮廓标记直接落底的位置。窗口失去焦点或开始拖拽边框时会自动暂停，按 `Enter` 即可恢复。

- 一次消除 `k` 行加 `100 × k` 分，没有下落奖励；本局分数及历史最高分均以十六进制显示，例如 `100 → 0x0064`。
- 每累计消除 10 行升一级。初始约每 800 ms 落一格，每升一级缩短 65 ms，最快 75 ms。接触地面或堆叠后还有约 450 ms 的调整时间。新方块的出生位置被占用时，本局结束。
- 7 种方块按七袋随机产生。旋转优先尝试原位，撞墙或堆叠时尝试有限的横向及向上偏移；所有尝试都不合法时保留原姿态。它不是完整 SRS 规则。
- **AI 托管**：搜索当前方块可到达的落点，根据消行、空洞、堆叠高度和表面平整度评分，然后依次执行合法操作。不需要联网。切回手动时沿用当前棋盘与分数，托管成绩也会参与本机最高分记录。

## 高分存档与异常演示

默认路径为 `%LOCALAPPDATA%\ClassTetris\highscore.xml`，XML 中保存十进制整数（如 `<HighScore>400</HighScore>`）。首次没有存档显示 `0x0000`；产生新高分时自动保存，不用等到游戏结束。损坏、占用和无法写入会在窗口底部提示，不影响游戏。写入失败时本轮程序仍显示内存中的最高分，并会间隔重试。

如需演示“损坏存档也能启动”，在 PowerShell 中使用隔离目录，不必改动自己的存档：

```powershell
$demo = Join-Path $env:TEMP ('ClassTetris-demo-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $demo | Out-Null
Set-Content -LiteralPath (Join-Path $demo 'highscore.xml') -Value '<broken'
$env:CLASSTETRIS_SAVE_DIR = $demo
& .\publish\ClassTetris.App.exe
```

打开后查看底部警告，按 `F2` 让 AI 取得分数。关闭游戏后，用上面最后一条命令重新打开，确认能读到新纪录。演示结束后执行 `Remove-Item Env:\CLASSTETRIS_SAVE_DIR`，恢复默认存档目录。

## 项目结构

| 项目 | 用途 |
| --- | --- |
| `ClassTetris.Core` | 棋盘、方块、碰撞与计分、AI 搜索、XML 存档。`GameState` 可独立创建，并用 `Copy()` 深复制棋盘、随机袋和计时状态。 |
| `ClassTetris.App` | Windows Forms 窗口、输入与定时、独立的界面绘制，存档在后台读写。 |
| `ClassTetris.Tests` | MSTest 自动化测试，覆盖碰撞、旋转、消行、计分、加速、暂停、状态复制、AI 及存档异常与恢复。 |
