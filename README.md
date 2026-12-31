# CommandHelper (Unturned 指令提示与自动补全)

> **版本**：`v1.1.0` (`1.1.0.0`) · **作者**：`ChenXY` · **协议**：[Apache License 2.0](LICENSE)

![CommandHelper Cover](cover.jpg)

一个纯原生 Unturned C# 客户端 Module（零 Harmony、零 BepInEx、零第三方依赖），为 Unturned 聊天栏提供实时指令语法提示、`Tab` 自动补全、原版物品图标预览与可切换左下角布局。支持**单人模式**与**不启用战眼（BattlEye）的多人服务器**（纯客户端模块，服务器无需安装）。

---

## ✨ 核心功能

- **实时指令提示与自动补全**
  - 输入 `/` 或 `@` 实时弹出原生 Glazier 风格语法提示条与候选列表；
  - 支持局内直接按 **`/` 键** 打开聊天栏并预填 `/`（自动禁用焦点全选并定位光标至末尾，直接打字不覆盖 `/`）；
  - 支持 **`↑` / `↓`**、**鼠标滚轮** 切换候选项（屏蔽原版 `repeatChat` 历史消息回拉冲突），**`Tab`** 或鼠标左键一键补全，**`Shift + Tab`** 反向切换；
  - 聊天输入框右侧提供半透明 **`Tab → ...`** 行内预览；自动适配单人与多人服三态作弊检测（仅在确认未开作弊时提示，Steam ID 直连不误报）。
- **全原版与创意工坊资产模糊搜索（带原版物品图标）**
  - `/give`：支持中英文名 / 内部名 / ID / GUID 多词模糊搜索全部原版与创意工坊物品及货币，左侧实时显示原版物品小图标（工坊重载后自动刷新不残留旧图标），补全优先填入数字 ID（纯 GUID 模组物品自动填 GUID），并继续提示数量（含单次上限 `255`）；
  - `/vehicle`、`/animal`、`/quest`：实时模糊搜索全部原版与创意工坊载具、动物与任务；
  - `/teleport`：动态列出当前地图全部地标、`wp`（地图标点）、`bed`（床位）与在线玩家，并支持 `<玩家>/<目的地>` 顺移补全；
  - `/weather`、`/time`、`/experience`、`/reputation`、`/cycle`、`/camera`、`/mode`、`/help` 等全部由统一声明式槽位引擎驱动（`/time` 自动按当前地图昼夜周期换算黎明/正午/黄昏/午夜）。
- **左下角聊天栏布局（可无损切回原版）**
  - 默认 **`BottomLeft`** 模式：聊天输入框与聊天历史记录同步移至左下角血条与状态图标正上方（动态避让不遮挡），补全列表**向上展开**；
  - 支持随时切回 **`Vanilla`**（原版左上位置，补全列表向下展开，零空闲反射开销），并支持调节输入栏宽度（`350~850px`）。
- **无战眼多人服 & 自定义插件指令支持**
  - 纯客户端 `Role: Client` 模块，**服务器无需安装**，不会触发 Module 校验踢人；
  - **一键常见插件预设**：开启 `EnableCommonPluginPresets` 即刻启用 `/tpa`、`/tpaccept`、`/home`、`/kits`、`/vault`、`/buy`、`/sell`、`/pay`、`/i`、`/v`、`/tp`、`/heal` 等 30+ 常见 RocketMod / OpenMod 插件补全；
  - **自定义插件指令 (`custom_commands.json`)**：支持任意私服插件指令、别名、空格或 `/` 分隔符及参数提供器（`item`、`vehicle`、`animal`、`player`、`location`、`weather`、`quest`、`time`、`amount`、`money`、`command`、`选项1|选项2` 与 `+` 组合）；
  - **局内配置与指令双热重载**：编辑保存 `config.json` 或 `custom_commands.json` 后，游戏内打开聊天栏即刻热生效，新增配置字段自动平滑回填。
- **原生兼容 `ModuleManager`**
  - 内置双语 `config.schema.json`（12/12 全覆盖）与 `custom_commands.schema.json`，搭配 [Unturned-ModuleManager](https://github.com/satanichia520-2026/Unturned-ModuleManager) 可直接在主界面可视化配置并热生效。

---

## 🚀 v1.1.0 更新日志

- **修复 `/` 快捷唤出后选中覆盖问题**：禁用 `chatField` 底层 `TMP_InputField.onFocusSelectAll` 并同步 `MoveTextEnd(false)` / `stringPosition`，按 `/` 唤出后直接打字不再覆盖 `/`；
- **修复 `Vanilla` 模式每帧反射开销**：布局采用 `ChatLayoutPlan.Equals` 统一短路，原版模式下零空闲反射与零重复写入；
- **修复多项补全与缓存边界**：修复 `/help` 补全忽略 `custom_commands.json` 用户覆盖、自定义 `weather` 缺少 `"0"` 预设、`RecordExecutedCommand` 与原版 `Commander.execute` 前导空格处理不一致以及工坊热重载后残留过期物品图标缓存的问题；
- **新增 `config.json` 局内热重载与通用缺键自动回填**：统一 `WatchedJsonFile` 监听，未来新增配置字段自动保留旧配置并回填默认值；
- **深模块架构重构 + 26 项离线 xUnit 单元测试**：核心补全、交互状态机、布局几何与配置解析全面下沉至零 Unity 依赖的 `Core/`，支持不启动 Unturned 直接运行 `dotnet test`。

---

## ⚙️ 自定义插件指令示例 (`custom_commands.json`)

在 `<Unturned安装目录>\Modules\CommandHelper\custom_commands.json` 中编辑保存即可局内自动热重载：

```json
{
  "tpa": {
    "Enabled": true,
    "Description": "向玩家发送传送请求，或接受/拒绝请求",
    "Syntax": "tpa <玩家|accept|deny|cancel>",
    "Separator": " ",
    "Args": "player+accept|deny|cancel",
    "Aliases": "",
    "RequiresCheats": false,
    "Priority": 85
  },
  "buy": {
    "Enabled": true,
    "Description": "向服务器商店购买物品",
    "Syntax": "buy <物品ID或名> [数量]",
    "Separator": " ",
    "Args": "item, amount",
    "Aliases": "",
    "RequiresCheats": false,
    "Priority": 80
  }
}
```

---

## 📦 安装方法

1. 前往 [Releases](https://github.com/satanichia520-2026/Unturned-CommandHelper/releases) 下载 `CommandHelper-v1.1.0.zip` 并解压，将 `CommandHelper` 文件夹复制到：
   ```text
   <Unturned安装目录>\Modules\CommandHelper\
   ```
2. 通过 Steam 选择 **「Play without BattlEye」（无战眼模式）** 启动游戏即可生效。

---

## 🛠️ 架构与编译测试

- **`Core/`**：零 Unity / Unturned 依赖的纯 C# 领域核心（`CommandCompleter`、`ChatCompletionSession`、`ChatLayoutCalculator`、`CommandHelperConfig`、`WatchedJsonFile`）；
- **Shell Adapter**：薄适配层（`UnturnedWorldAdapter`、`UnturnedChatReflection`、`ChatLayoutManager`、`CommandSuggestionUI`、`CommandHelperBehaviour`、`CommandHelperModule`）；
- **`Tests/`**：xUnit 离线测试工程，直接链接编译 `Core/`。

```powershell
# 编译生产单 DLL（可通过 -p:UnturnedDir=<路径> 指定游戏目录，或将所需 DLL 放入 libs/）
dotnet build CommandHelper.csproj -c Release

# 运行全部 26 项离线单元测试（无需 Unturned 运行时）
dotnet test Tests/CommandHelper.Tests.csproj -c Release
```

---

## 📄 开源协议 / License

本项目采用 [Apache License 2.0](LICENSE) 开源协议发布（详见 [LICENSE](LICENSE) 与 [NOTICE](NOTICE)）。

Copyright © 2026 ChenXY
