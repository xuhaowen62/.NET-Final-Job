# 俄罗斯方块

> **版本状态：最终演示版（2026-12-13）**

这是一个使用 C# 和 Windows Forms 编写的桌面俄罗斯方块，棋盘为 **12 列 × 16 行**。游戏和传统算法 AI 均离线运行，程序不依赖第三方运行库。

## 运行环境与启动方式

- **直接运行发布版**：Windows x64，安装 **.NET 10（LTS）Desktop Runtime**。双击 `publish\ClassTetris.App.exe`。复制到其他电脑时，请复制整个 `publish` 文件夹，不要只复制 `.exe`。
- **使用 Visual Studio**：打开 `ClassTetris.sln`，将 `ClassTetris.App` 设为启动项目，然后按 `F5` 或 `Ctrl+F5`。需要可构建 `net10.0` 的 .NET SDK 以及 Visual Studio 的“.NET 桌面开发”组件。
- **使用命令行**：在本 README 所在目录运行。首次还原单元测试项目需要可用的 NuGet 源或本地缓存。

```powershell
dotnet restore .\ClassTetris.sln
dotnet build .\ClassTetris.sln -c Release --no-restore
dotnet run --project .\ClassTetris.App\ClassTetris.App.csproj -c Release --no-build
dotnet test .\ClassTetris.sln -c Release --no-build
dotnet publish .\ClassTetris.App\ClassTetris.App.csproj -c Release --self-contained false -o .\publish
```

GitHub Actions 会在 Windows 上使用 .NET 10 自动执行还原、构建和全部单元测试，结果见仓库的 **Actions** 页面。

> GitHub 仓库只保存源码、测试和说明文件，不提交 `publish` 构建产物。运行发布版时，请按上方命令在本地生成 `publish`；提交课程作业时，请单独附带整个 `publish` 文件夹。

## 模式与操作

| 操作 | 按键 |
| --- | --- |
| 选择单人 / 人机对战 / AI 观战 | `F1` / `F2` / `F3`，选好后按 `Enter` 开始 |
| 开始 / 继续 / 结束后再玩 | `Enter` |
| 左右移动 | `←` / `→`，或 `A` / `D`，可长按；两方向同时按住时停止横移 |
| 加速下落 | `↓` 或 `S`，可长按 |
| 顺时针旋转 / 逆时针旋转 | `↑`、`X` 或 `W` / `Z` |
| 直接落底并锁定 | `Space`（空格） |
| 暂停 / 继续 | `P` 或 `Esc` |
| 重新开局 / 从头回放 | `R` |
| 保存本局录像 / 打开回放 | `F5` / `F6` |
| 退出回放 / 切换播放倍速 / 切换游戏倍速 | `F7` / `F8` / `F9` |

模式、开始、暂停和录像按钮也支持鼠标点击。方块下方的轮廓标记直接落底的位置。窗口失去焦点或开始拖动、调整边框时会自动暂停。

- **单人游戏**是默认模式。一次消除 `k` 行加 `100 × k` 分，无下落奖励。每累计消除 10 行升一级，初始每 800 ms 落一格，每级缩短 65 ms，最快 75 ms。触底后有约 450 ms 的调整时间；出生位置被占用时，棋盘结束。
- **人机对战**：左边由玩家操作，右边由 AI 操作。两边从同一个随机种子生成七袋方块，因此第 `n` 个方块相同，但棋盘、消行和进度独立，不互送障碍。一局最多 90 秒，一方棋盘满后另一方仍可继续；双方都结束或倒计时归零时比较分数，同分为平局。
- **AI 观战**：只显示 AI 的棋盘。AI 用广度优先搜索枚举当前方块通过合法移动、旋转和下降能到达的落点，按消行数、空洞、堆叠高度和表面凹凸度评分。执行一步后根据实际棋盘重新选择，不用网络或模型服务。
- 旋转优先原位尝试，撞墙或堆叠时尝试有限的横向及向上偏移；没有合法位置就保留原姿态。这不是完整 SRS 规则。

## 录制与回放

1. 开局即在内存中记录。按 `F5` 将本局截至当前时刻保存为 `.tetrisreplay` 文件；对局结束后也能保存。重开或切换模式前，请先保存想保留的录像。
2. 按 `F6` 打开文件，即可按原有棋盘布局和顺序回放。用 `P` 暂停，`R` 从头播放，`F8` 循环切换 `0.5× / 1× / 2× / 4×`。`F7` 返回原来的对局，继续前按 `Enter`。文件对话框会暂停当前对局。格式损坏或打不开的文件会显示提示，不会替换正在查看的棋盘。若播放中遇到无法复现的动作，会提示并停止播放。
3. 录像是带版本的 JSON，含模式、随机种子、结束步号，以及每次有效操作的步号、棋盘和动作。实时游戏和回放都按 **20 ms** 的逻辑步处理重力；暂停耗时不写入录像。人机对战和 AI 观战会记录实际执行的 AI 操作，回放不重新运行搜索，也不计入历史最高分。

## 自动保存与继续游戏

- 正常关闭窗口时，程序自动保存一局已开始、还未结束的游戏。支持单人、人机对战和 AI 观战；如果关闭时在看录像，保存的是原来正在玩的一局，不是录像。
- 下次启动时，选 **继续上局** 会恢复棋盘、分数、下一块和对战剩余时间，先停在暂停状态，按 `Enter` 即可继续。选 **重新开始** 会丢弃旧进度，并以原模式开始新的一局。已经结束的对局不会再提示续玩。
- 自动存档位于 `%LOCALAPPDATA%\ClassTetris\autosave.json`，独立于 XML 高分和手动导出的录像。没有有效存档也能开始游戏；保存失败时可以留在游戏中，排除文件占用或权限问题后再试。强制结束进程不会保存最新进度。

可用隔离目录演示损坏存档，不会影响真实进度：

```powershell
$demo = Join-Path $env:TEMP ('ClassTetris-autosave-demo-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $demo | Out-Null
Set-Content -LiteralPath (Join-Path $demo 'autosave.json') -Value '{broken'
$env:CLASSTETRIS_SAVE_DIR = $demo
& .\publish\ClassTetris.App.exe
```

程序会在底部提示上局进度已损坏，同时仍可正常开始新游戏。演示结束后执行 `Remove-Item Env:\CLASSTETRIS_SAVE_DIR` 恢复默认存档目录。
## 高分存档与异常演示

本局分数和右上角的历史最高分均以十六进制显示，例如 `100 → 0x0064`。实际游玩时的玩家和 AI 成绩均参与最高分记录。存档路径为 `%LOCALAPPDATA%\ClassTetris\highscore.xml`，XML 中保存十进制整数（如 `<HighScore>400</HighScore>`）。没有存档时显示 `0x0000`；新高分会自动保存。损坏、占用和不可写时，窗口底部会显示实际警告，游戏可继续。

可用隔离目录演示损坏存档，不动自己的存档：

```powershell
$demo = Join-Path $env:TEMP ('ClassTetris-demo-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $demo | Out-Null
Set-Content -LiteralPath (Join-Path $demo 'highscore.xml') -Value '<broken'
$env:CLASSTETRIS_SAVE_DIR = $demo
& .\publish\ClassTetris.App.exe
```

打开后查看底部提示，按 `F3`、`Enter` 让 AI 取得分数。关闭游戏后，再运行上面最后一条命令即可查看读出的新纪录。演示完执行 `Remove-Item Env:\CLASSTETRIS_SAVE_DIR` 恢复默认存档目录。

## 测试与稳健性验证

当前测试套件共 **57 项**，在 Windows 上使用 .NET 10 执行全部通过。覆盖范围包括棋盘碰撞与边界、旋转和踢墙、消行及十六进制计分、等级加速、状态深复制、AI 落点搜索、双棋盘独立状态、随机种子确定性回放，以及高分和自动存档在文件缺失、损坏、被占用、只读、路径非法时的降级处理。

```powershell
dotnet test .\ClassTetris.sln -c Release
```

GitHub Actions 使用相同的构建和测试命令，提交后可在仓库 **Actions** 页面查看结果。

## 项目结构

| 项目 | 用途 |
| --- | --- |
| `ClassTetris.Core` | 棋盘、规则、AI 搜索、对局计时、录像回放、进度和高分存档。`GameState` 可脱离界面创建并通过 `Copy()` 深复制棋盘、随机袋和计时状态。 |
| `ClassTetris.App` | Windows Forms 窗口、键鼠输入、绘制和文件对话框；录像、进度和高分文件的读写在后台执行。 |
| `ClassTetris.Tests` | MSTest 测试，覆盖碰撞、消行、计分、复制、AI、双方独立状态、确定性回放、续玩和文件异常。 |
