using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using NOXdock.Core.Calls;

namespace NOXdock.Platform.Windows.Calls;

/// <summary>
/// Detects active voice/video call sessions (WhatsApp, Discord, Teams, Zoom, browser calls, etc.)
/// by inspecting active Core Audio capture sessions, and exposes universal mic mute, speaker mute,
/// window focus, and end-call actions.
/// </summary>
public sealed partial class WindowsCallControlProvider : ICallControlProvider
{
    private const int PollIntervalMs = 1500;
    private const uint ClsCtxAll = 23;
    private const int DataFlowRender = 0;
    private const int DataFlowCapture = 1;
    private const int RoleMultimedia = 1;
    private const int RoleCommunications = 2;
    private const int AudioSessionStateActive = 1;
    private const int SwRestore = 9;
    private const uint WmClose = 0x0010;

    private static readonly Guid _clsidMmDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid _iidImmDeviceEnumerator = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
    private static readonly Guid _iidIAudioEndpointVolume = new("5CDF2C82-841E-4546-9722-0CF74078229A");
    private static readonly Guid _iidIAudioSessionManager2 = new("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
    private static readonly Guid _iidIAudioSessionControl2 = new("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D");

    private static readonly Dictionary<string, string> _knownCallApps = new(StringComparer.OrdinalIgnoreCase)
    {
        ["WhatsApp"] = "WhatsApp",
        ["WhatsApp.Root"] = "WhatsApp",
        ["Discord"] = "Discord",
        ["Teams"] = "Microsoft Teams",
        ["ms-teams"] = "Microsoft Teams",
        ["Zoom"] = "Zoom",
        ["Telegram"] = "Telegram",
        ["Slack"] = "Slack",
        ["PhoneExperienceHost"] = "Phone Link",
        ["Skype"] = "Skype",
        ["CiscoCollabHost"] = "Webex",
        ["chrome"] = "Chrome Call",
        ["msedge"] = "Edge Call",
        ["firefox"] = "Firefox Call",
        ["brave"] = "Brave Call"
    };

    private readonly Lock _gate = new();
    private Timer? _timer;
    private DateTimeOffset? _callStartedAt;
    private bool _running;
    private bool _disposed;

    public event Action<CallSessionSnapshot>? CallStateChanged;

    public CallSessionSnapshot CurrentCall { get; private set; } = CallSessionSnapshot.None;

    public void StartMonitoring()
    {
        lock (_gate)
        {
            if (_disposed || _running)
            {
                return;
            }

            _running = true;
            _timer = new Timer(OnPollTick, null, 250, PollIntervalMs);
        }
    }

    public void StopMonitoring()
    {
        lock (_gate)
        {
            _running = false;
            _timer?.Dispose();
            _timer = null;
        }
    }

    public Task ToggleMicMuteAsync()
    {
        SetEndpointMute(DataFlowCapture, !CurrentCall.IsMicMuted);
        PollAndPublish();
        return Task.CompletedTask;
    }

    public Task ToggleSpeakerMuteAsync()
    {
        SetEndpointMute(DataFlowRender, !CurrentCall.IsSpeakerMuted);
        PollAndPublish();
        return Task.CompletedTask;
    }

    public Task FocusCallWindowAsync()
    {
        int pid = CurrentCall.ProcessId;
        if (pid <= 0)
        {
            return Task.CompletedTask;
        }

        try
        {
            using var proc = Process.GetProcessById(pid);
            nint hwnd = proc.MainWindowHandle;
            if (hwnd != 0)
            {
                _ = ShowWindow(hwnd, SwRestore);
                _ = SetForegroundWindow(hwnd);
            }
        }
        catch (Exception)
        {
        }

        return Task.CompletedTask;
    }

    public Task EndCallAsync()
    {
        // Always mute mic immediately so the user is instantly silent.
        SetEndpointMute(DataFlowCapture, true);

        int pid = CurrentCall.ProcessId;
        if (pid > 0)
        {
            try
            {
                using var proc = Process.GetProcessById(pid);
                nint hwnd = proc.MainWindowHandle;
                string title = proc.MainWindowTitle;
                if (hwnd != 0 && IsDedicatedCallWindow(title))
                {
                    _ = PostMessageW(hwnd, WmClose, 0, 0);
                }
                else if (hwnd != 0)
                {
                    _ = ShowWindow(hwnd, SwRestore);
                    _ = SetForegroundWindow(hwnd);
                }
            }
            catch (Exception)
            {
            }
        }

        PollAndPublish();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _running = false;
            _timer?.Dispose();
            _timer = null;
        }
    }

    private void OnPollTick(object? state)
    {
        if (!_disposed && _running)
        {
            PollAndPublish();
        }
    }

    private void PollAndPublish()
    {
        try
        {
            var next = ProbeActiveCall();
            if (next != CurrentCall)
            {
                CurrentCall = next;
                CallStateChanged?.Invoke(next);
            }
        }
        catch (Exception)
        {
        }
    }

    private CallSessionSnapshot ProbeActiveCall()
    {
        int selfPid = Environment.ProcessId;
        bool micMuted = GetEndpointMute(DataFlowCapture);
        bool speakerMuted = GetEndpointMute(DataFlowRender);

        var enumerator = CreateEnumerator();
        if (enumerator is null)
        {
            return CallSessionSnapshot.None;
        }

        if (enumerator.GetDefaultAudioEndpoint(DataFlowCapture, RoleCommunications, out var captureDevice) != 0
            && enumerator.GetDefaultAudioEndpoint(DataFlowCapture, RoleMultimedia, out captureDevice) != 0)
        {
            _callStartedAt = null;
            return CallSessionSnapshot.None;
        }

        if (captureDevice is null || captureDevice.Activate(_iidIAudioSessionManager2, ClsCtxAll, 0, out object? mgrObj) != 0 || mgrObj is not IAudioSessionManager2 sessionMgr)
        {
            _callStartedAt = null;
            return CallSessionSnapshot.None;
        }

        if (sessionMgr.GetSessionEnumerator(out var sessionEnum) != 0 || sessionEnum is null)
        {
            return CallSessionSnapshot.None;
        }

        _ = sessionEnum.GetCount(out int count);
        for (int i = 0; i < count; i++)
        {
            if (sessionEnum.GetSession(i, out var control) != 0 || control is null)
            {
                continue;
            }

            if (control.GetState(out int state) != 0 || state != AudioSessionStateActive)
            {
                continue;
            }

            if (control is not IAudioSessionControl2 ctrl2)
            {
                continue;
            }

            if (ctrl2.GetProcessId(out uint rawPid) != 0 || rawPid == 0 || rawPid == selfPid)
            {
                continue;
            }

            int pid = (int)rawPid;
            string procName = ResolveProcessName(pid);
            string appName = _knownCallApps.TryGetValue(procName, out string? friendly) ? friendly : procName;
            _callStartedAt ??= DateTimeOffset.Now;

            return new CallSessionSnapshot(
                IsInCall: true,
                AppName: appName,
                ProcessName: procName,
                ProcessId: pid,
                IsMicMuted: micMuted,
                IsSpeakerMuted: speakerMuted,
                StartedAt: _callStartedAt);
        }

        _callStartedAt = null;
        return CallSessionSnapshot.None;
    }

    private static string ResolveProcessName(int pid)
    {
        try
        {
            using var proc = Process.GetProcessById(pid);
            return proc.ProcessName;
        }
        catch (Exception)
        {
            return "Active Call";
        }
    }

    private static bool IsDedicatedCallWindow(string? title)
    {
        return !string.IsNullOrWhiteSpace(title) && (title.Contains("Call", StringComparison.OrdinalIgnoreCase)
            || title.Contains("Meeting", StringComparison.OrdinalIgnoreCase)
            || title.Contains("Huddle", StringComparison.OrdinalIgnoreCase));
    }

    private static bool GetEndpointMute(int dataFlow)
    {
        var vol = AcquireEndpointVolume(dataFlow);
        return vol is not null && vol.GetMute(out bool muted) == 0 && muted;
    }

    private static void SetEndpointMute(int dataFlow, bool muted)
    {
        var vol = AcquireEndpointVolume(dataFlow);
        if (vol is not null)
        {
            var ctx = Guid.Empty;
            _ = vol.SetMute(muted, ref ctx);
        }
    }

    private static IAudioEndpointVolume? AcquireEndpointVolume(int dataFlow)
    {
        var enumerator = CreateEnumerator();
        return enumerator is null
            || (enumerator.GetDefaultAudioEndpoint(dataFlow, RoleCommunications, out var device) != 0
            && enumerator.GetDefaultAudioEndpoint(dataFlow, RoleMultimedia, out device) != 0)
            ? null
            : device is null || device.Activate(_iidIAudioEndpointVolume, ClsCtxAll, 0, out object? volObj) != 0
            ? null
            : volObj as IAudioEndpointVolume;
    }

    private static IMMDeviceEnumerator? CreateEnumerator()
    {
        int hr = CoCreateInstance(_clsidMmDeviceEnumerator, 0, ClsCtxAll, _iidImmDeviceEnumerator, out var enumerator);
        return hr == 0 ? enumerator : null;
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(
        in Guid rclsid,
        nint pUnkOuter,
        uint dwClsContext,
        in Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IMMDeviceEnumerator? ppv);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint hWnd, int nCmdShow);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(nint hWnd, uint msg, nint wParam, nint lParam);

    [GeneratedComInterface]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    internal partial interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int dataFlow, uint dwStateMask, out nint ppDevices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, [MarshalAs(UnmanagedType.Interface)] out IMMDevice? ppEndpoint);
    }

    [GeneratedComInterface]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    internal partial interface IMMDevice
    {
        [PreserveSig]
        int Activate(in Guid iid, uint dwClsCtx, nint pActivationParams, [MarshalAs(UnmanagedType.Interface)] out object? ppInterface);
    }

    [GeneratedComInterface]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    internal partial interface IAudioEndpointVolume
    {
        [PreserveSig]
        int RegisterControlChangeNotify(nint pNotify);

        [PreserveSig]
        int UnregisterControlChangeNotify(nint pNotify);

        [PreserveSig]
        int GetChannelCount(out uint pnChannelCount);

        [PreserveSig]
        int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);

        [PreserveSig]
        int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);

        [PreserveSig]
        int GetMasterVolumeLevel(out float pfLevelDB);

        [PreserveSig]
        int GetMasterVolumeLevelScalar(out float pfLevel);

        [PreserveSig]
        int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);

        [PreserveSig]
        int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);

        [PreserveSig]
        int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);

        [PreserveSig]
        int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);

        [PreserveSig]
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);

        [PreserveSig]
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }

    [GeneratedComInterface]
    [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
    internal partial interface IAudioSessionManager2
    {
        [PreserveSig]
        int GetAudioSessionControl(nint audioSessionGuid, uint streamFlags, out nint sessionControl);

        [PreserveSig]
        int GetSimpleAudioVolume(nint audioSessionGuid, uint streamFlags, out nint audioVolume);

        [PreserveSig]
        int GetSessionEnumerator([MarshalAs(UnmanagedType.Interface)] out IAudioSessionEnumerator? sessionEnum);
    }

    [GeneratedComInterface]
    [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
    internal partial interface IAudioSessionEnumerator
    {
        [PreserveSig]
        int GetCount(out int sessionCount);

        [PreserveSig]
        int GetSession(int sessionCount, [MarshalAs(UnmanagedType.Interface)] out IAudioSessionControl? session);
    }

    [GeneratedComInterface]
    [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD")]
    internal partial interface IAudioSessionControl
    {
        [PreserveSig]
        int GetState(out int pRetVal);
    }

    [GeneratedComInterface]
    [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
    internal partial interface IAudioSessionControl2
    {
        [PreserveSig]
        int GetState(out int pRetVal);

        [PreserveSig]
        int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);

        [PreserveSig]
        int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);

        [PreserveSig]
        int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);

        [PreserveSig]
        int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);

        [PreserveSig]
        int GetGroupingParam(out Guid pRetVal);

        [PreserveSig]
        int SetGroupingParam(ref Guid @override, ref Guid eventContext);

        [PreserveSig]
        int RegisterAudioSessionNotification(nint newNotifications);

        [PreserveSig]
        int UnregisterAudioSessionNotification(nint newNotifications);

        [PreserveSig]
        int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);

        [PreserveSig]
        int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);

        [PreserveSig]
        int GetProcessId(out uint pRetVal);
    }
}
