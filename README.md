[![Tappo 宝箱助手 · Wuwa Tappo](https://raw.githubusercontent.com/dust-maker/WuwaTappo-Assistant/main/docs/hero.png)](https://raw.githubusercontent.com/dust-maker/WuwaTappo-Assistant/main/docs/hero.png)

# Tappo 宝箱助手

识别正在运行的 Wuwa Tappo，等宝箱可用且计数足够时，逐个领取两个槽位的奖励。助手跟随桌宠当前登录的账号，**无需提供账号、密码、UID 或登录令牌**。

| 系统 | 下载与适用范围 |
| --- | --- |
| Windows 10 / 11 x64 | **[下载 v1.1.0 程序与图文指南](https://github.com/dust-maker/WuwaTappo-Assistant/releases/download/v1.1.0/TappoChestHelper-v1.1.0-win-x64.zip)** · [发布说明与校验值](https://github.com/dust-maker/WuwaTappo-Assistant/releases/tag/v1.1.0) |
| macOS | 正在适配 [Apple Silicon 社区客户端](https://github.com/Last-emo-boy/wuwa-tappo-mac)。请勿在 Mac 上打开 Windows 安装包。 |

**图片加载失败时**，解压 Windows 下载包，双击里面的 `首次使用.html` 即可离线查看全部 Windows 配图。下方文字也包含完整操作步骤。 [反馈问题](https://github.com/dust-maker/WuwaTappo-Assistant/issues)

## Windows 版

适用于 Windows 10 / 11 x64，使用系统的 .NET Framework 4.8。已在 Windows 上验证 Wuwa Tappo 国服 1.0.6 的窗口识别。其他地区、旧版或新版的界面结构可能不同。

> 这是独立开发的非官方工具。请先了解并遵守桌宠的使用规则。程序没有数字签名，启动时会申请管理员权限，以便与同样以管理员权限运行的桌宠交互。请核对下载来源和校验值，或自行审阅源码并构建。无需关闭任何系统防护。

## 第一次使用

1. 打开官方 **Wuwa Tappo**，登录要领取奖励的账号，先让桌宠显示在屏幕上。
2. 下载上面的 `win-x64.zip`，完整解压后双击 **TappoChestHelper.exe**。GitHub 自动生成的 Source code 压缩包用于自行编译。
3. 看到「已识别 Wuwa Tappo」后，确认程序路径，选择领取模式。点击「开始自动领取」，在任务栏通知区域找金色宝箱。图标可能折叠在向上的小箭头里。
4. 推荐首次把鼠标停在桌宠上几秒，让助手读取两个倒计时。之后可按自己的习惯显示或隐藏桌宠。

<p align="center"><a href="https://raw.githubusercontent.com/dust-maker/WuwaTappo-Assistant/main/docs/windows-setup.png"><img src="https://raw.githubusercontent.com/dust-maker/WuwaTappo-Assistant/main/docs/windows-setup.png" width="520" alt="首次启动界面示例，已识别桌宠，选中显示和隐藏时都领取，登录自启未选中"></a></p>

图中使用示例安装目录。助手通过运行中的窗口、进程和产品信息定位桌宠，无需把程序放在某个固定盘符。要限定安装位置，请点「选择程序…」选中实际的 `WuwaTappo.exe`。点击「改用自动识别」可解除路径限制。

## 两种领取模式

| 你选择的模式 | 桌宠显示时 | 桌宠隐藏时 |
| --- | --- | --- |
| **仅显示时领取**（默认） | 直接点击可领取的宝箱 | 等待你再次显示桌宠，全程不发送 F9 |
| **显示和隐藏时都领取** | 同样直接点击，不改变显示状态 | 到预计时间后用 F9 暂时唤出，检查宝箱并尝试领取，再恢复隐藏 |

**喜欢把桌宠留在桌面上**，用默认模式就可以。**经常按 F9 隐藏桌宠**，请先确认 F9 确实能切换显示，且未被其他程序占用，再选第二项。之后可随时点托盘图标切换模式。

原生隐藏会移除可点击的宝箱控件，因此第二种模式会让桌宠短暂出现几秒。没读到倒计时、断网、计数不足或手动领取时，预计检查时间可能有偏差。未能确认 F9 切换成功时，助手会回到仅显示模式。锁屏、睡眠、退出桌宠或未登录时无法保证领取。

## 怎样匹配自己的账号

助手跟随桌宠**当前登录的账号**，不会核对或绑定某个 UID。桌宠账号由官方客户端管理。切换账号前，请先点托盘菜单中的「暂停自动领取」。在官方桌宠完成切换后，点「换号后重新识别」，清空上一个账号的计时和待确认状态，确认新账号无误后点「继续自动领取」。

[![识别本机桌宠、开始领取和切换账号的操作图解](https://raw.githubusercontent.com/dust-maker/WuwaTappo-Assistant/main/docs/guide.png)](https://raw.githubusercontent.com/dust-maker/WuwaTappo-Assistant/main/docs/guide.png)

## 怎样确认已领取

- 按[官方宝箱规则](https://download-wutheringwaves-wuwatappo.kurogames-global.com/download/en/)，每箱消耗 1000 次计数。助手不会代刷计数。两个槽位分别检查，同时就绪时逐个处理。
- 点击金色宝箱，选择「查看本次领取记录」。「已调用」表示发出了点击请求。「观察到计数扣减」表示读到了约 1000 的计数下降。期间正常键鼠输入可能让净变化略小，实际物品以官方背包为准。
- 助手通过 Windows UI Automation 调用宝箱按钮，不移动鼠标，不根据屏幕坐标盲点。未发现有效按钮、计数不明或存在多个匹配窗口时会跳过。助手本身不访问奖励接口、不向外上传数据，也不修改官方程序。

## 常见问题

| 情况 | 处理办法 |
| --- | --- |
| 一直等待桌宠启动 | 先打开官方桌宠，只保留一个实例，再点击「重新检测」。不能选择桌面快捷方式、启动器或卸载程序。 |
| 安装路径变了 | 重新打开助手，点「改用自动识别」。选择手动路径只会限制匹配范围，不会启动所选的文件。 |
| 未读到倒计时 | 显示桌宠并悬停几秒，或在桌宠设置中开启宝箱常显。可见时助手仍会检查实际按钮。 |
| 隐藏时没反应 | 确认已选第二种模式，F9 快捷键有效且无冲突，计数充足，桌面已解锁。若改过快捷键，请用仅显示模式。 |
| 找不到金色图标 | 展开任务栏通知区域。若已有旧版在运行，先从旧版托盘退出，避免重复运行。 |
| 程序升级后无法识别 | 先暂停助手。反馈时附上桌宠版本、Windows 版本和脱敏后的状态文字，请勿提交账号资料或完整桌面截图。 |

## 登录自启与移除

默认不安装、不添加启动项。临时运行时，当前记录和预计检查时间只保留在内存中。

选择安装并自启后，助手在 `%ProgramFiles%\TappoAssistant\<当前 Windows 用户的 SID>` 中保存自身副本、设置、检查时间及本地运行日志，并建立只对当前用户生效的高权限登录任务。它会等待桌宠启动，不会代你登录。不同 Windows 用户各自维护设置，同一个 Windows 用户切换桌宠账号时请按上面的步骤重置。

要移除助手，先在托盘菜单取消「安装并在登录 Windows 后启动」，再选「退出助手」。删除解压目录及上面属于自己的助手目录即可。无需删除 Wuwa Tappo。

## 从源码构建

在 Windows x64 下使用系统自带的 .NET Framework 编译器。在仓库目录中用 PowerShell 运行以下命令。

```powershell
.\build.ps1
```

构建脚本先运行离线测试，再生成 `bin\TappoChestHelper.exe`。使用 `.\build.ps1 -LiveCheck` 可额外检查已启动的桌宠是否可识别，全程不点击宝箱、不发送快捷键、不创建启动任务。图标已随源码提供，只有重绘图标才需要 Python 和 Pillow。

开发和测试详情见 [测试说明](docs/testing.md)。项目不包含官方客户端、游戏素材、账号数据或登录凭据。
