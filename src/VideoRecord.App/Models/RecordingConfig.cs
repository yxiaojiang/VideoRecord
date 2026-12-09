using ScreenRecorderLib;

namespace VideoRecord.App.Models;

/// <summary>
/// 录制配置模型。
/// 职责：保存输出目录以及视频/音频编码参数，并在每次开始录制前作为不可变快照传递给录制会话。
/// 依赖：依赖 ScreenRecorderLib 的编码器码率控制枚举定义。
/// 生命周期边界：由应用层按需创建并传递给录制逻辑，不持有任何原生或非托管资源。
/// </summary>
public sealed record RecordingConfig
{
    /// <summary>
    /// 录像文件输出目录；为空时由运行时解析为“视频\VideoRecord”。
    /// </summary>
    public string OutputDirectory { get; init; } = string.Empty;

    /// <summary>
    /// 目标帧率（FPS），MVP 固定目标为 30 FPS。
    /// </summary>
    public int Framerate { get; init; } = 30;

    /// <summary>
    /// 是否启用固定帧率（CFR）；为 false 时表示可变帧率（VFR）。
    /// </summary>
    public bool IsFixedFramerate { get; init; } = true;

    /// <summary>
    /// 是否启用分段 MP4（Fragmented MP4）；第 1 步实测正常停录、本机播放器拖动定位均通过，
    /// 约 8 秒异常退出样本（r2_05）可恢复 7.700 s 视频（最后 PTS 7.666667 s），AAC 音频完整至
    /// 7.530667 s（该帧结束约 7.552 s，下一包在 7.552000 s 处截断损坏），因此默认启用以降低异常退出时的录像丢失风险。
    /// </summary>
    public bool IsFragmentedMp4Enabled { get; init; } = true;

    /// <summary>
    /// 是否启用硬件编码；为 false 时强制走软件编码。
    /// </summary>
    public bool IsHardwareEncodingEnabled { get; init; } = true;

    /// <summary>
    /// H.264 码率控制模式；第 1 步同一受控前台画面（5 秒静止 + 10 秒连续运动）对照实测表明：
    /// UnconstrainedVBR（目标 8 Mbps，r2_02）整轨视频码率 3.045 Mbps（静止段 2.202 Mbps / 运动段 3.467 Mbps），
    /// 运动段高于 Quality=70（1.156 Mbps）且文件体积较 CBR（8 Mbps，r2_03）小约 32%，同时兼容软硬编码。
    /// </summary>
    public H264BitrateControlMode BitrateMode { get; init; } = H264BitrateControlMode.UnconstrainedVBR;

    /// <summary>
    /// 目标视频码率（单位：bps，默认 8 Mbps）。
    /// </summary>
    public int BitrateBps { get; init; } = 8_000_000;

    /// <summary>
    /// Quality 模式下的编码质量（1~100，库默认 70）。
    /// </summary>
    public int Quality { get; init; } = 70;

    /// <summary>
    /// 屏幕采集 API；第 1 步实测在本机调用 DesktopDuplication 时返回 0x80070005 (E_ACCESSDENIED) 导致黑屏，
    /// 切换 WindowsGraphicsCapture（WGC）后主屏采集正常，因此默认使用 WGC。
    /// </summary>
    public RecorderApi CaptureApi { get; init; } = RecorderApi.WindowsGraphicsCapture;

    /// <summary>
    /// 是否启用系统回环音频录制。
    /// </summary>
    public bool IsAudioEnabled { get; init; } = true;

    /// <summary>
    /// 构造默认配置并解析系统“视频\VideoRecord”目录。
    /// </summary>
    /// <returns>带有默认输出目录的录制配置实例。</returns>
    public static RecordingConfig CreateDefault()
    {
        string myVideos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        string defaultDir = System.IO.Path.Combine(myVideos, "VideoRecord");
        return new RecordingConfig { OutputDirectory = defaultDir };
    }
}
