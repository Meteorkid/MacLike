# 主题皮（可选，默认不装）

前面三层改的是**交互和布局**，这一层改的是**窗口本身的皮肤**：标题栏、按钮、边框、图标。效果最"像"，风险也最高，所以 MacLike 不自动装它，只把路和坑写清楚。

## 完整链条

1. **UltraUXThemePatcher** — 解除 Windows 对第三方主题的签名限制（改 `uxtheme.dll` 相关文件）
2. 把 `.theme` + `.msstyles` 放进 `%windir%\Resources\Themes`
3. **OldNewExplorer** — 改资源管理器的地址栏/工具栏样式
4. **StartAllBack**（闭源付费）或 **LeftSider** — 任务栏造型、把窗口按钮挪到左边
5. **7TSP GUI** — 替换系统图标资源
6. 光标包 + Dock

## 开源主题包

GitLab 上 `the-back-room/deskthemepacks` 的 `macos` 目录：Big Sur、Catalina、Mojave、Monterey、Sonoma、Ventura、Sequoia 都有。

- 许可：**CC BY-NC-SA 4.0**，可自用、不可商用，转载要署名
- 地址：https://gitlab.com/the-back-room/deskthemepacks/sfw/miscellaneous/macos

## 风险，先看清楚再动手

- **改的是系统主题签名校验**，Windows 大版本更新后经常白屏、黑屏、资源管理器起不来；每次更新前最好先还原。
- **UWP / Store 应用不吃这套**，设置、照片、计算器还是原样，观感会割裂。
- 7TSP 换图标会动系统资源文件，出错只能 `sfc /scannow` 或还原点救。
- 部分主题作者要求特定 Windows 版本，装错版本会直接进不了桌面。

## 建议

- 一定先建系统还原点（`系统属性 → 系统保护 → 创建`），再打补丁。
- 只想"有点像"，跳过这一层；前面三层已经能拿到 80% 的 mac 手感。
- 真想上，按 1 → 6 的顺序一步步来，每步重启一次看效果，别一次全装。
- 还原：UltraUXThemePatcher 自带 Restore；不行就 `sfc /scannow` + 还原点。
