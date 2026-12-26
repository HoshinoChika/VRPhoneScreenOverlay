<div align="center">

<img src="docs/assets/app-icon.png" width="76" alt="VRPhoneScreen Overlay">

# VRPhoneScreen Overlay

**把手机放进 SteamVR 浮窗，或直接投屏到 Windows 桌面。**

Windows x64 · SteamVR · Android / HarmonyOS · USB / 无线连接

当前正式版本 **0.3.1** · 解压即用 · [查看更新内容](docs/release-notes/0.3.1.txt)

**[官网下载](https://hoshinochika.com/vrpso/download/) · [GitHub 下载](https://github.com/HoshinoChika/VRPhoneScreenOverlay/releases/latest) · [使用教程](https://hoshinochika.com/vrpso/guide/)**

<img src="docs/assets/ui-home-0.3.1.png" width="960" alt="0.3.1 主页，显示设备连接、桌面投屏、VR 浮窗和近 30 秒运行趋势">

</div>

## 选择使用方式

| | SteamVR 浮窗 | 桌面投屏 |
| :--- | :--- | :--- |
| 打开 | 在头显中进入 SteamVR，点击「打开 VR 浮窗」 | 点击「桌面投屏」，无需启动 SteamVR |
| 操作 | 手柄射线点按和滑动，握把抓取，同手摇杆缩放 | 鼠标点按、长按和拖动，用电脑输入法打字 |
| 安卓扩展 | 双手独立触控，可在手机键盘上交替打字 | 支持滚轮、方向键和临时外接键盘 |

两种模式可互相切换，同一时间显示一个手机画面。鸿蒙支持单指操作，暂不支持内部音频、双指触控及熄屏。

## 0.3.1 界面预览

<table>
<tr>
<td width="50%"><img src="docs/assets/ui-connection-0.3.1.png" alt="安卓设备连接管理"><br><b>安卓连接</b> · USB、扫码、配对码或手动 IP</td>
<td width="50%"><img src="docs/assets/ui-harmony-0.3.1.png" alt="鸿蒙设备连接管理"><br><b>鸿蒙连接</b> · 内置 HDC、Java 与投屏组件</td>
</tr>
<tr>
<td width="50%"><img src="docs/assets/ui-bindings-0.3.1.png" alt="左右手按键分配"><br><b>手柄按键</b> · 分别设置左右手的短按和长按</td>
<td width="50%"><img src="docs/assets/ui-video-0.3.1.png" alt="媒体设置"><br><b>媒体设置</b> · 调整画质、SteamVR 输出、外壳与声音</td>
</tr>
</table>

点击图片可放大。主页使用示例设备和运行数据。[查看头显中的实景截图](https://hoshinochika.com/vrpso/)

- **浮窗外观**　可选择简约窄边框或华丽金属外壳。外壳和画质一起应用时，当前 VR 画面只重启一次。
- **画面输出**　SteamVR 默认使用 DX11，可切换至 DX12。DX12 不可用或首次提交失败时会回退到 DX11。桌面投屏不受此选项影响。
- **手机声音**　安卓可跟随 Windows 默认设备、指定耳机或音箱，也可仅在手机播放。指定设备离线时改由手机播放。
- **手柄操作**　在「按键」页自定义唤回、截图、返回、空间拖拽等操作。在「设置」中可单独调整 SteamVR 硬件绑定，或开启 PICO 麦克风改善功能。

## 下载与更新

到[官网下载页](https://hoshinochika.com/vrpso/download/)或 [GitHub Release](https://github.com/HoshinoChika/VRPhoneScreenOverlay/releases/latest) 下载。

- 下载 `VRPhoneScreenOverlay-0.3.1-win-x64.zip`，完整解压后运行 `VRPhoneScreenOverlay.exe`，保留同目录下的 `app` 文件夹。
- 已安装的用户可在「关于」中检查更新。若更新未完成，请退出旧程序，下载并解压完整包。
- 需要源码时下载 `VRPhoneScreenOverlay-0.3.1-source.zip`。历史版本可在官网下载页选择。

**升级提醒**　更新至 0.3.1 会应用本软件的新版默认手柄硬件绑定。自定义绑定用户请在更新后核对按键。

## 开始使用

1. 在 Windows x64 电脑上打开软件。手机开启开发者选项和调试，首次连接建议使用 USB 数据线，在手机上允许电脑调试。
2. 打开「连接管理」，选择 Android 或 HarmonyOS。安卓可通过无线调试配对。鸿蒙通过 USB 连接时请留空无线地址，无线连接时填写已授权的 HDC 地址和端口。
3. 选择手机并连接，回到主页打开「桌面投屏」或「打开 VR 浮窗」。PICO、Quest 等头显通过电脑连接 SteamVR。

安卓无线调试配对通常需要 Android 11 或以上。部分手机需要额外开启「USB 调试（安全设置）」。安卓内部音频采集需要 Android 11 或以上，具体取决于手机和应用是否允许采集。

[查看 USB、无线连接和常用功能教程 →](https://hoshinochika.com/vrpso/guide/)

## 截图、剪贴板与照片

- **识图服务**：在「设置」的「翻译」区域选择服务。内置服务通过 123 云存储提交截图，个人服务使用自己的 API Key 直接请求 DeepSeek。
- **翻译与识图**：在浮窗中选择截图识图功能，查看翻译、答题或图片理解结果。
- **截图发手机**：连接手机后，在浮窗菜单中选择截图发送，按提示完成倒计时。
- **相册同步**：在“设置”中开启“VRChat相册同步”，保持软件运行和手机连接，新拍照片会自动发送到手机。

手机剪贴板支持解析抖音视频、哔哩哔哩视频和直播链接。自动解析默认关闭。开启后，新复制内容中的第一个 HTTP(S) 网址会发送给解析服务，包括不支持的网站。详见[隐私说明](docs/PRIVACY.md)。

## 遇到问题

加入测试交流 QQ 群 **1075716261**，或到 [Issues](https://github.com/HoshinoChika/VRPhoneScreenOverlay/issues) 反馈。请提供软件版本、设备型号、问题现象和复现步骤。

软件会在本机保存运行和故障记录。需要协助时，在「关于 → 填写并上传」描述现象并手动上传。附带内存资料时会单独确认。

## 贡献者

| 贡献者 | 分工 |
| :--- | :--- |
| [HoshinoChika](https://github.com/HoshinoChika) | 提出项目想法和功能需求，负责实际使用中的测试与验收。 |
| [Codex](https://developers.openai.com/codex/models) | 根据需求完成代码实现、问题修复和验证。当前可选模型包括 GPT-6.3 Astra 和 GPT-6.2 Sol。 |

## 参考项目

本项目使用或参考了以下项目：

| 项目 / 作者 | 本项目的使用或参考 |
| :--- | :--- |
| [scrcpy](https://github.com/Genymobile/scrcpy) · Genymobile、Romain Vimont | 手机画面、音频和控制功能的基础。 |
| [OVR Advanced Settings](https://github.com/OpenVR-Advanced-Settings/OpenVR-AdvancedSettings) · Advanced Settings 团队 | 空间拖拽、惯性、重力及手柄绑定的参考。 |
| [PicoStreamingMicrophoneKeeper](https://github.com/Kill11/PicoStreamingMicrophoneKeeper) · Kill11 | PICO 麦克风延迟改善功能的参考。 |
| [OpenVR](https://github.com/ValveSoftware/openvr) · Valve | SteamVR 浮窗和手柄接口。 |

[第三方说明](THIRD_PARTY.md)

项目采用 [GPL-3.0](LICENSE)，第三方组件遵循各自许可证。
