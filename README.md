# Afires's In-Game Wiki / Custom Planner 「AI-Assisted」
# Afires的游戏内Wiki/自定义规划板「AI辅助」

An all-in-one **tModLoader (1.4.4)** mod providing an in-game Encyclopedia, Visual Crafting Planner, Multi-level Todo HUD, Universal Storage Mod integration, NoSync Multiplayer Team Sync, and an optional Multi-Provider AI Guide — automatically adapted for both **Simplified Chinese** and **English** clients.

一站式 **tModLoader (1.4.4)** 游戏内百科、可视化合成规划板、多级待办 HUD、通用仓储模组兼容、NoSync 联机同队共享与可选多供应商 AI 向导模组。

- **Steam Workshop / 创意工坊**：https://steamcommunity.com/sharedfiles/filedetails/?id=3855070249
- **Direct Download / 手动下载**：[GitHub Releases](https://github.com/balacccpbule-ux/TerrariaInGameWiki/releases)（下载 `TerrariaInGameWiki.tmod` 放入 `Documents\My Games\Terraria\tModLoader\Mods\` 即可在模组管理中启用）
- **Discussion & Feedback QQ Group / 模组讨论与反馈 QQ 群**：`1134858263`

---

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

### Run Unit Tests (546 tests, no tModLoader required)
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
