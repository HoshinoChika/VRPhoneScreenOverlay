namespace VRPhoneScreenOverlay.App;

internal static class UiHelpContent
{
    public const string TranslationSound = "截图成功时会播放提示音";
    public const string TranslationApi = "使用DeepSeek进行识图并翻译";
    public const string TranslationApiState = "绿灯表示上次验证通过；红灯表示未配置，或已发现不可用。";
    public const string KeepAwake = "抓住手机浮窗时，点亮手机屏幕。";
    public const string Unlock = "在 VR 里用数字键盘输入手机锁屏密码。";
    public const string AutoOpen = "开启后，SteamVR 就绪时自动打开 VR 浮窗，未连接手机时显示占位。手机连接后自动接入画面、声音和控制，断开恢复占位。手动关闭后本次运行不自动重开；关闭再开启此开关可重新启用。";
    public const string ScreenOff = "使用浮窗时让手机实体屏幕保持熄灭，减少误触。";
    public const string RestoreHardwareBindings = "恢复本软件在 SteamVR 中的默认手柄绑定。“按键”页的快捷键会保留。SteamVR 关闭时，下次就绪后恢复。";
    public const string OpenHardwareBindings = "打开 SteamVR 的桌面手柄绑定编辑器。请先启动 SteamVR。日常改键可在“按键”页完成。";
    public const string SteamVr = "启动 SteamVR 时，一起打开本软件。";
    public const string Minimize = "VR 浮窗打开后，将电脑上的主窗口收起到托盘，不要求连接手机。";
    public const string Pico = "一定程度上缓解 PICO 互联串流在 VRChat 中造成的语音延迟。";
    public const string Resolution = "调整画面的清晰度，调低有助于减少卡顿。";
    public const string Bitrate = "影响画面细节，越高通常越清晰；卡顿时可适当调低。";
    public const string FrameRate = "控制画面的流畅程度，越高通常越顺滑。";
    public const string Drag = "按住拖拽键移动手柄，就能移动自己在 VR 中的位置。每次启动默认关闭。";
    public const string Inertia = "松手后继续滑动或下落，让空间移动带有惯性与重力。";
    public const string Coordinates = "显示你在 VR 空间中的水平位置和高度偏移。";
    public const string Multiplier = "同样移动手柄，倍率越大，在 VR 里移动得越远。";
    public const string Reset = "重置时：“保留水平位置”只复位高度；“全部偏移复位”同时复位高度和水平位置。";
    public const string Strength = "控制松手后继续滑动的力度。";
    public const string Gravity = "数值越大，下落越快；0 表示没有重力。";
    public const string Friction = "控制滑动多久停下，数值越大，停得越快。";
    public const string Wireless = "选择一个连接方式，然后根据步骤操作手机即可。";
    public const string CurrentDevices = "当前连接方式下能识别到的设备。已连接的设备排在首位，并显示绿色边框。点击设备可管理或连接。";
    public const string HistoryDevices = "曾通过当前所选方式连接成功、现在此方式未被识别到的设备。USB 与无线分别管理；点击可修改配置或忘记此方式的历史。";
    public const string Update = "检查是否有新版，查看更新内容后可自行选择是否更新。";
    public const string Diagnostics = "上传最近 6 小时的运行日志和诊断资料。本地保留最近 24 小时；点击“打开软件日志”生成本地诊断包并打开资料文件夹。";
    public const string Bindings = "两只手都可触屏和抓取。选择短按与长按功能后点击“保存按键”。空间拖拽占用整键。";
}
