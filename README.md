# WindowGroups / 窗口分组

**把同一桌面的窗口按项目分组，按住 Alt，只在需要的那一组里切换。**

A Windows tray app for switching between groups of windows on a single desktop. Hold **Alt**, tap the **grave key** above Tab, then tap a group number to cycle. Release Alt or click a thumbnail to switch. The interface is in Simplified Chinese.

[下载 Windows 版](https://github.com/Handsome-God/WindowGroups/releases/latest) · [使用说明](docs/使用说明.md) · [MIT 许可](LICENSE)

![切换器示意图。第一组有文稿、数据表、参考资料，第二组有编辑器和网页预览。当前选中第一组数据表。](docs/switcher.svg)

*上图为示意图。程序使用 Windows DWM 实时缩略图。*

## 试一次

1. 在 [Releases](https://github.com/Handsome-God/WindowGroups/releases) 下载 Windows 发行包，解压后运行 `WindowGroups.exe`。目标环境为 64 位 Windows 10 或 11，使用 .NET Framework 4.8。发行文件未签名。
2. 选第 1 组，点击文稿、数据表、参考资料的缩略图。选第 2 组，加入编辑器和网页预览。同一窗口可以加入多组。右键卡片或按 F2 可改显示名称。
3. 按住 <kbd>Alt</kbd>，点一下 <kbd>`</kbd>（数字 1 左侧）。每个有可用窗口的组各占一行。
4. 保持 Alt 按下，连续按 <kbd>1</kbd> 在文稿、数据表和参考资料之间轮换。按 <kbd>2</kbd> 转到开发项目。松开 Alt 确认，也可直接点击某张卡片。

| 操作 | 默认按键 |
| --- | --- |
| 打开分组预览 / 轮换当前行 | Alt + 反引号 |
| 选择一行 / 在这一行轮换 | 预览中保持 Alt，按主键盘 1–9 |
| 切换到选中窗口 | 松开 Alt，或左键点击缩略图或名称 |
| 取消本次选择 | Esc |
| 将前台窗口加入或移出某组 | Ctrl + Alt + Shift + G，松开后按组号 |

预览优先定位上次确认的窗口，其次是当前前台窗口。默认只在预览期间注册数字快捷键。入口被占用时，可在面板改用 **Ctrl + Alt + 反引号**。应用内部的快捷键仍可能冲突。

## 记忆与隐私

- 分组顺序、显示别名和上次选择保存在本机。关闭管理面板会收起到托盘。默认不添加登录启动项，手动建立带 `--tray` 参数的启动快捷方式即可启用。
- 重新打开文档后，工具会尝试根据程序路径、窗口类型和标题的摘要恢复分组。标题变化或重名时，在「窗口记忆」里对照缩略图手动关联。工具不会替你启动文档。
- 以独立窗口为单位。要把同一浏览器中的标签分到不同组，请先把它们拖成独立窗口。其他虚拟桌面、受保护的窗口及管理员权限可能影响预览或激活。
- **实验性 Codex 会话匹配**会在学习或查找会话时读取 Codex 窗口顶部区域，在内存中用 Windows OCR 识别标题。界面改版、最小化、缺少识别语言或标题截断都可能影响结果。可在「窗口记忆」中核对。
- 工具不上传数据，也不保存窗口截图。`%LOCALAPPDATA%\WindowGroups\groups.xml` 含组名、别名、应用名、窗口标识与匹配摘要。请勿公开自己的配置或迁移包。

## 从源码构建

需要 64 位 Windows、.NET Framework 4.x 编译器、Windows 10 或 11 SDK 和 PowerShell。构建脚本会生成程序图标，不需要另行下载依赖。请在仓库根目录运行。

```powershell
.\src\build.ps1
.\WindowGroups.exe
```

运行回归测试前，建议先退出正在使用的工具，释放快捷键。

```powershell
.\src\build.ps1 -Test
```

测试会创建独立的 Windows 测试桌面和临时窗口，使用真实的快捷键注册及缩略图接口，模拟 Alt 状态与前台切换结果。若入口或快速分组键被占用，测试程序会尝试备用键。测试截图和样例数据仅写入本机的 `checks-*` 目录。

## 反馈

[提交问题](https://github.com/Handsome-God/WindowGroups/issues)时，请说明 Windows 版本、缩放比例、快捷键模式和复现步骤。截图请遮住文档标题、会话名及其他私人信息。
