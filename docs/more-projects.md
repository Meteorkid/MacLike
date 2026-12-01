# 扫过但没收录的项目

第二轮扩充时用 GitHub API 按 star 排序扫了 dock / launcher / finder / theme / gesture 几个方向，候选四十来个，最后只往包里加了三个。这里是"看过、评估过、但决定不收"的清单，以及理由——省得以后重复踩。

## 值得关注，但这次没进包

| 项目 | star | 许可 | 是什么 | 为什么没收录 |
|---|---|---|---|---|
| `glzr-io/zebar` | 3.1k | GPL-3.0 | 跨平台顶栏 / 桌面小组件 / 弹窗，用 HTML+CSS 写 | 功能与 `Mac Island & Dock` 重叠，而且要自己写配置，不符合"两步上手" |
| `gelenmedya/rustyfiles` | 597 | MIT | Rust 写的文件管理器，标签页、双栏、压缩包当目录、Quick Look 式预览 | 2026 年才起来的新项目，稳定性待观察；先留作候选，不当默认 |
| `snowie2000/mactype` | 12k | GPL-3.0 | Windows 字体渲染替换，让字重和抗锯齿更像 mac | 系统级 font hook，渲染出问题很难排查，不进默认包；想折腾可以自己装 |
| `ejbills/DockDoor` | 6.6k | 见仓库 | 窗口预览 / Alt-Tab 增强 | **这是 macOS 软件**，Windows 用不了，纯搜索噪音 |
| `GlazeWM` / `komorebi` | — | — | 平铺窗口管理器 | mac 本身没有平铺逻辑，方向不符；AltSnap 已经解决"拖窗口"这件事 |

## 闭源但值得知道的对照组

- **MyDockFinder**：Steam 上约 5 美元，Dock + 顶栏 + 访达式文件管理，完成度比所有开源方案都高，但闭源。
- **StartAllBack**：任务栏 / 开始菜单改造，闭源付费，Win11 上很稳。
- 这两个不在包里，也不会提供下载；只是说明"开源这套"和"商业成品"的差距在哪。

## 主题皮

主题包（Big Sur / Sonoma / Sequoia 那套）不是软件，是 `.msstyles` + 图标资源，需要先破解主题签名。风险独立成篇，见 `theme-pack.md`，默认不装、不自动跑。

## 筛选标准

1. star 至少三位数，或虽小但方向精准（Muelle 529 star 也收了，因为它是唯一同时做 Dock + 菜单栏 + 精灵的开源项目）；
2. 近 12 个月有提交；
3. 许可是 MIT / Apache / GPL 这类可再分发的；
4. 能"下载 → 双击 → 看到效果"，不需要写配置文件；
5. 不碰系统文件（主题皮除外，且只写文档）。
