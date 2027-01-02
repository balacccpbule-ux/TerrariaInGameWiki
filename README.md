# Afires's In-Game Wiki / Custom Planner 「AI-Assisted」
# Afires的游戏内Wiki/自定义规划板「AI辅助」

This **tModLoader 1.4.4** mod combines an in-game wiki, a crafting planner, a task list and an optional AI guide. Press **K** to open the Wiki. The core interface supports nine built-in languages.

这是一个 **tModLoader 1.4.4** 模组，集成游戏内百科、合成规划板、待办任务和可选 AI 向导。按 **K** 打开百科，核心界面内置九种语言。

## v1.3.1 · 中文速览与画板历史 / Wiki language fixes and planner history

**打开词条后，中文简介会保留下来。** 联网补全优先查找中文资料。如果只找到外文，点「查看联网原文」或「对照原文」即可阅读。刷新当前词条时保留章节折叠和阅读位置。

**Keep your place while reading.** Online results are cached by language. The Chinese overview stays visible when only a foreign article is available. Compare both versions or open the original. Refreshing preserves your position and collapsed sections.

- **画板历史 / Board history** · 右键拖动框选，按 **Ctrl+Z** 撤销整组操作。右键画板空白处查看历史。恢复快照会影响当前世界的全部画板。Right-drag to select a group and press **Ctrl+Z** to undo a batch edit. Right-click the canvas to see snapshots. Restoring one affects every board in the current world.
- **制作判断 / Crafting** · 材料够了仍不能合成时，查看缺少的工作站，或按提示打开背包核验。When you have enough materials, the planner can show a missing station or ask you to open your inventory to verify the recipe.
- **快速上手 / Get started** · 首页可以试查铁锭配方。在「配置 → 按钮」开启工具收纳，在「更多 → 运行诊断」查看数据来源。Try the Iron Bar exercise on Home. Enable **Fold unused tools** in **Config → Buttons** or check your sources under **More → Diagnostics**.

## v1.3.0 · 多窗口百科与多树规划 / Wiki tabs and multi-tree planning

**K** 打开百科。打开泰拉刃的词条，左键点材料速览，右键打开完整词条。想对比两件武器，开个新窗口，再按住 **Shift** 左键点另一个标签。每个窗口都有独立的临时规划板。

**K** opens the wiki. Try Terra Blade. Left-click an ingredient for a quick look or right-click for the article. Open a new tab and **Shift-click** another tab to compare two items. Each tab has its own temporary board.

- **多树规划 / Multiple goals** · 先生成真永夜刃，再生成泰拉刃，匹配的分支会接入上级。再次生成直接定位。每个目标单独估算库存，同一棵树里一件材料只计一次。Build the True Night’s Edge tree, then Terra Blade. Matching branches are reused. Repeating a request locates the existing tree. Each goal estimates stock independently, counting each unit only once within that tree.
- **社区资料 / Community references** · 在「更多 → 资料库」导入本地资料，与本局配方对照。Open **More → Library** to import local references and compare them with live recipes. Full AI needs separate permission for each pack.
- **可选 AI / Optional AI** · 在 AI 页切换快速和完整模式，分开管理会话，按需引用画板。Switch between Quick and Full modes in the AI tab. Each chat keeps its own draft and board selection. Questions, translations and any included context go to your chosen AI service and may incur charges.

[使用指南](docs/1.3.0-临时规划板和AI窗口.md) · [资料库与导入](docs/1.2.2-社区资料库.md) · [示例资料包](docs/社区资料包示例.json)

## 稳定版 / Stable release

- [Download the latest .tmod / 下载最新版模组](https://github.com/balacccpbule-ux/TerrariaInGameWiki/releases/latest/download/TerrariaInGameWiki.tmod) · [Release notes / 更新说明](https://github.com/balacccpbule-ux/TerrariaInGameWiki/releases/latest)
- [Steam Workshop / 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3855070249)
- [Discord Community / 交流社区](https://discord.gg/j28vwXtYUY)
- Discussion & Feedback QQ Group / 模组讨论与反馈 QQ 群 `1134858263`

### Quick start / 快速上手

1. Copy `TerrariaInGameWiki.tmod` into the tModLoader **Mods** folder, enable the mod and reload. On Windows the default folder is `Documents\My Games\Terraria\tModLoader\Mods`.
   将文件放入 tModLoader 的 **Mods** 文件夹，启用并重载模组。
2. Press **K → Config → General → UI language**. Reopen the Wiki to refresh the interface. AI is optional and can translate missing labels and 20 additional languages using your own provider.
   按 **K → 配置 → 通用 → 界面语言**，切换后重新打开百科。内置语言无需 AI。自行配置的 AI 可补译缺失文字，另支持 20 种目标语言。
3. Click the search box, enter `@ModName` and press Enter to browse a mod. Choose an item and click **Build tree**. **Smart** folds ingredients you have, **Direct** shows one level and **All levels** expands the whole tree.
   点击搜索框，输入 `@模组名` 后回车即可浏览模组。打开物品后生成合成树，可切换智能列树、只看一级或全部列出。
4. Click **Lite** in the top bar for a simpler layout. Adjust controls in **Config → Buttons** and colors or opacity in **Config → General**.
   点顶栏「轻便」精简布局。在「配置 → 按钮」调整入口，在「配置 → 通用」调整配色与背景不透明度。更新后首次进入游戏时，两组背景不透明度设为 50%。

---

## v1.2.1 · 轻便模式、离线模组百科与随身手册 / Lite mode, offline mod entries and field guide

- **Choose your layout / 自定义布局**

  The regular layout shows all available controls. Lite mode keeps search, the planner and crafting trees in easy reach. Customize 22 controls and reset either layout independently.

  常规布局默认显示所有可用入口。轻便模式保留百科检索、规划板和合成树。共 22 个开关，两套布局分别保存、单独重置。
- **Look up mods offline / 离线查模组**

  Entries without a Wiki article now summarize in-game data, including recipes, drops, sources and uses. With Calamity Mod Classic installed, try `@1457 Ark of the Cosmos`.

  缺少 Wiki 正文时，百科会按本局数据整理属性、制作材料、来源和用途。安装经典灾厄后可搜 `@旧灾厄 鸿蒙方舟`，常用物品和生物已有内置中文名。
- **Plan your next step / 规划下一步**

  Compare recipes, locate materials, pin a goal and keep notes for each world. Optional AI tips use entry data after confirmation and are cached locally.

  可以比较配方缺料、定位库存、固定目标，以及按世界保存笔记。可选的 AI 解读会在确认后发送词条资料，结果缓存在本地。

[Full notes and download / 完整更新说明与下载](https://github.com/balacccpbule-ux/TerrariaInGameWiki/releases/tag/v1.2.1)

## v1.1.6 · 扩展背包与离线中文指引 / Modded backpacks and offline Chinese guides

- **Backpacks / 扩展背包** — Quality of Terraria's Big Bag and Myriad Satchel are now included across the wiki, crafting trees, planner, tasks and AI bag queries. Expand an item's stock breakdown to see counts per bag. 「更好的体验」大背包和「万象行囊」已接入百科、合成树、规划板、待办和 AI 背包查询，可展开查看各背包数量。
- **Carried vs. crafting / 持有与可合成区分** — Carried and directly craftable counts are shown separately; the wiki only reads items and never moves or consumes them. 已拥有和可直接参与合成的数量分开显示，仅读取不移动或消耗物品。
- **Compatibility / 通用兼容与去重** — Added support for more common modded bag layouts and crafting hooks, counting shared stacks once. 兼容更多常见背包结构与合成接口，修复同一堆物品重复统计问题。
- **Offline CN guides / 离线中文指引** — Added offline Simplified Chinese names, aliases, tips and linked mod homepages for Calamity, Thorium, Fargo's Souls and Fargo's Mutant (no AI or internet required). 灾厄、瑟银新增离线常用中文名、别名与说明，灾厄、法狗之魂、法狗突变体和瑟银首页新增离线指引。

[Full notes / 完整更新说明](https://github.com/balacccpbule-ux/TerrariaInGameWiki/releases/tag/v1.1.6)

## v1.1.5 · 合成路线、检索与快速 AI / Crafting, Search & Quick AI

- **Search / 检索** — Try `How can I make an iron bar?` or `火把咋做`. 搜索支持更多日常问法、数量和英文复数。
- **Crafting / 合成树** — Iron bars now favor ore over recycling fences. 查铁锭时优先从铁矿开始，减少来回拆解。
- **Stock / 库存** — Plans and tasks refresh when you move items in supported Magic Storage networks. 规划板和待办同步更新缺口，盘点中也会提示。
- **Planner / 规划板** — Undo or redo edits with **Ctrl+Z** and **Ctrl+Y**. 改进便签保存、返回导航和窄屏布局。
- **Advice only / AI 仅给建议** — Enable the AI guide and choose **Config → General → Advice only** to keep your board, tasks and current page unchanged when asking a question. 启用 AI 助手后，在 **配置 → 常用** 打开「AI 仅给建议」，新提问就不会自动改动画板、待办或切换页面。

[Full notes / 完整更新说明](https://github.com/balacccpbule-ux/TerrariaInGameWiki/releases/tag/v1.1.5)

## v1.1.4 · 用途树、库存与配装 / Crafting Uses, Storage & Loadouts

- **K / L** — Press again to close the Wiki or Quick Search. Click the search box to type. 再按一次关闭百科或便携速查，点搜索框开始输入。
- **Uses / 用途树** — Open a material to see what it can make, up to two levels deep. 从材料出发，在新画板上查看一到两级成品。
- **Storage / 库存** — Check accessible Magic Storage items and see conversion estimates separately. 魔法存储按实物统计，转化桌 Pro Max 的能量估算不计入已拥有的材料。
- **Tier Guide / 时期推荐** — Try Heavy Melee in Split or Ritualist in Mod of Redemption. 支持裂痕重近战和救赎仪式师，安装对应模组后显示。
- **Full AI / 完整 AI** — Select Smart under Reply style to let AI choose how to answer. 选择「智能」自动切换提示、比较、攻略和简答。AI 仍可关闭。

[Full notes / 完整更新说明](https://github.com/balacccpbule-ux/TerrariaInGameWiki/releases/tag/v1.1.4)

## Key Features / 核心功能

- **In-Game Wiki & Live Mod Data / 离线百科 + 全模组实时索引**
  - Built-in offline Chinese vanilla wiki + 9-stage progression recommendations.
  - Live runtime index for all active mods (Calamity, Thorium, Fargo's, MagicStorage, etc.): crafting recipes, "Used In" trees, Shimmer transmutations, Boss/NPC drop tables, **Crates / Lockboxes / Grab Bags**, and **Town NPC Shops** with prices & conditions.
  - Supports Chinese, English, full Pinyin, and Pinyin initial search.
- **Cursor Inspection & Portable Quick Search / 光标直查与便携速查**
  - Hover over any inventory item, ground drop, enemy, NPC, tile, or buff and press **`I`** to jump straight to its entry (works for third-party mod items too).
  - Press **`L`** for a lightweight floating Quick Search, Todo list, and Quick AI drawer.
- **Visual Node Planner & 1-Click Recipe Tree Fold / 可视化规划板与一键合成树**
  - Real-time stock & progress badges (`✓ Owned`, `✦ Craftable`, `✦ Defeated`).
  - **1-click non-destructive Recipe Tree Expand/Collapse** (preserves notes, text annotations & manual edges, `Ctrl+Z` undoable), pulsing Frontier Highlight (**`F`**), freehand/arrow pen, in-place text, and 1-click Planner ↔ Todo conversion.
- **Universal Storage Mod Compatibility / 通用仓储模组与家园判定**
  - Counts materials from backpack, piggy bank / safe / void bag, portable mod bags (e.g. BigBag), and player-placed home/workshop containers (including MagicStorage Hearts) while filtering out wild world-gen chests.
- **NoSync Multiplayer Team Sync / 联机同队共享**
  - Built with `side = NoSync` — safe to keep enabled on servers without this mod. When both client and server install it, teammates on the same colored team can share Planner boards and Todo trees (hidden in Singleplayer).
- **Optional Multi-Provider AI Guide & Live Wiki Translation / 可选 AI 向导与外文词条翻译**
  - **OFF by default**, zero telemetry. Bring your own API key or local LLM (Ollama / LM Studio).
  - 16 presets (DeepSeek, OpenAI, native Anthropic Claude, Gemini, OpenRouter, Groq, xAI, SiliconFlow, Qwen, Kimi, GLM, Ollama, LM Studio, Custom), 1-click clipboard import, 6 personas, Spoiler Guard, and real-time / batch AI translation for foreign mod wikis with local disk caching.

---

## Default Keybinds / 默认快捷键

| Key / 按键 | Action / 功能 |
|---|---|
| **`K`** | Open / close the full Wiki window / 打开或关闭完整百科主界面 |
| **`L`** | Toggle Portable Quick Search & Todo / Quick AI popup / 呼出便携速查、待办与快速 AI 小窗 |
| **`I`** | Inspect item, drop, enemy, NPC, tile, or buff under cursor / 光标悬停一键直查（兼容其他模组物品） |
| **`F`** | Highlight actionable frontier nodes in Planner / 规划板前沿高亮 |
| **`Esc`** | Close active popup / panel layer by layer / 逐层关闭浮窗与百科 |
| **`H`** | Reserved for Vanilla Quick Heal / 保留给原版快速治疗，自动防冲突 |

You can rebind any hotkey visually inside the Wiki's **`⚙ Config`** tab or tModLoader **Mod Config → Wiki key bindings** (with 1-click Clear / Reset and conflict detection).

---

## Building & Testing / 构建与测试

### Run Unit Tests (.NET 8, no tModLoader required)
```bash
dotnet test tests/TerrariaInGameWiki.Tests/TerrariaInGameWiki.Tests.csproj -c Release
```

### Build the Mod with tModLoader (1.4.4, .NET 8)
1. Copy `src/TerrariaInGameWiki` into your tModLoader `ModSources` directory (`Documents/My Games/Terraria/tModLoader/ModSources/TerrariaInGameWiki`), or pass `-p:TmlTargets=/path/to/tMLMod.targets`.
2. Build inside tModLoader (**Workshop → Develop Mods → Build**) or via CLI:
   ```bash
   dotnet build src/TerrariaInGameWiki/TerrariaInGameWiki.csproj -c Release -p:BuildMod=false
   ```

---

## Privacy & Licenses / 隐私与许可

- **Zero telemetry**: Online wiki fallback is optional and toggleable in Mod Config; AI Guide and AI Translation are **OFF by default** and only contact endpoints you explicitly configure.
- **Mod Code**: [MIT License](LICENSE).
- **Offline Chinese Wiki Data**: Adapted from [Terraria Chinese Wiki contributors](https://terraria.wiki.gg/zh/) under [CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/).
- **Pinyin Data**: Derived from Unicode 17.0 Unihan under [Unicode License v3](https://www.unicode.org/license.txt).
