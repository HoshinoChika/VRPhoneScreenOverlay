using VRPhoneScreenOverlay.Contracts;

namespace VRPhoneScreenOverlay.SteamVR;

internal enum OpenVrMenuTarget
{
    None, Dot, Screenshot, TranslationToggle, TranslationAction, ClipboardToggle, ClipboardAction, PhoneToggle, Opacity, PlayspaceToggle, MultiplierDown, MultiplierUp,
    ScreenGuardToggle, KeypadToggle, Digit0, Digit1, Digit2, Digit3, Digit4, Digit5, Digit6, Digit7, Digit8, Digit9, Backspace, Confirm,
    MotionSettings, MotionBack, FlingToggle, StrengthDown, StrengthUp, GravityDown, GravityUp, FrictionDown, FrictionUp, ResetMode,
    ResetModePrevious, PlayspaceReset,
    VideoSettings, VideoBack, ResolutionDown, ResolutionUp, BitrateDown, BitrateUp, FrameRateDown, FrameRateUp, ClassicShell, OrnateShell, VideoDiscard, VideoApply,
}

internal readonly record struct OpenVrMenuChange(
    bool RefreshPresentation = false,
    bool OpacityChanged = false,
    OpenVrPlayspaceControlRequest? Playspace = null,
    OpenVrPhoneInputCommand? PhoneCommand = null,
    bool PlayspaceResetRequested = false);

// User intent is separate from temporary dashboard/tracking suppression. This
// state contains no pose: hide/show cannot move or resize the phone by accident.
internal sealed partial class OpenVrPhoneMenuState
{
    public OpenVrTranslationChannel? Translation { get; set; }
    public OpenVrClipboardChannel? Clipboard { get; set; }
    public bool ClipboardExpanded { get; private set; }
    public bool ClipboardVisible => ControlsVisible && ClipboardExpanded;
    public OpenVrVideoSettingsChannel? VideoSettings { get; set; }
    public bool VideoExpanded { get; private set; }
    public bool MediaRowsVisible => VideoSettings is not null && (!VideoExpanded || VideoSettings.IsAvailable?.Invoke() != false);
    private bool _editingEncoder;
    public OpenVrVideoOptions VideoDraft { get; private set; } = new(100, 16, 60);
    private OpenVrVideoOptions _videoBaseline = new(100, 16, 60);
    private OpenVrPlayspaceMotionOptions _motionBaseline = OpenVrPlayspaceMotionOptions.Default;

    public void SynchronizeSettings(OpenVrSharedPlayspaceInput playspace)
    {
        if (VideoExpanded && (VideoSettings is null || MediaRowsVisible != _editingEncoder))
        {
            VideoExpanded = false;
            ResetInput();
            InputRevision++;
        }
        if (VideoExpanded && VideoSettings is not null && VideoSettings.Current is { } current && current != _videoBaseline)
        {
            VideoDraft = current with
            {
                Resolution = current.Resolution != _videoBaseline.Resolution ? current.Resolution : VideoDraft.Resolution,
                Bitrate = current.Bitrate != _videoBaseline.Bitrate ? current.Bitrate : VideoDraft.Bitrate,
                ClassicShell = current.ClassicShell != _videoBaseline.ClassicShell ? current.ClassicShell : VideoDraft.ClassicShell,
                FrameRate = current.FrameRate != _videoBaseline.FrameRate ? current.FrameRate : VideoDraft.FrameRate,
            };
            _videoBaseline = current;
        }
        if (MotionExpanded && playspace.MotionOptions is { } motion && motion != _motionBaseline)
        {
            MotionDraft = motion;
            _motionBaseline = motion;
        }
    }
    private bool _previousPressed = true;
    public OpenVrMenuTarget CapturedSlider { get; private set; }
    private OpenVrMenuTarget _repeatTarget;
    private long _repeatStarted;
    private long _nextRepeat;
    private bool _ready;
    public bool MotionExpanded { get; private set; }
    public OpenVrPlayspaceMotionOptions MotionDraft { get; private set; } = OpenVrPlayspaceMotionOptions.Default;
    private bool _previousRecall = true;
    private bool? _locked;
    private bool _keypadExpanded;
    public bool ScreenGuardEnabled { get; private set; }
    public bool ScreenGuardFaulted { get; private set; }
    public void SetScreenGuard(bool enabled, bool faulted)
    {
        ScreenGuardEnabled = enabled;
        ScreenGuardFaulted = faulted;
    }
    public bool PhoneHidden { get; private set; }
    public bool DisconnectedPlaceholder { get; set; }
    // A live frame owns its mask geometry. Only the placeholder follows saved settings directly.
    public bool FrameClassicShell { get; set; }
    public bool ClassicShell => DisconnectedPlaceholder ? VideoSettings?.Current.ClassicShell == true : FrameClassicShell;
    public OpenVrPhonePlaceholderState PlaceholderState { get; set; }
    public bool Expanded { get; private set; }
    public bool TranslationExpanded { get; private set; }
    public bool TranslationVisible => ControlsVisible && TranslationExpanded;
    public bool DashboardVisible { get; private set; }
    public bool KeypadEnabled { get; private set; }
    public int OpacityPercent { get; private set; } = 100;
    public int EnteredDigitCount { get; private set; }
    public int InputRevision { get; private set; }
    public bool SuppressPhoneTouch { get; private set; } = true;
    public bool ControlsVisible => _ready && !DashboardVisible && !PhoneHidden;
    public bool PhoneVisible => _ready && !DashboardVisible && !PhoneHidden;
    public bool SidebarVisible => ControlsVisible && Expanded;
    public bool KeypadVisible => PhoneVisible && KeypadEnabled && _keypadExpanded;
    public bool IsSurfaceVisible(OpenVrPhoneSurface surface) => surface switch
    {
        OpenVrPhoneSurface.ScreenshotButton => ControlsVisible && Translation is not null,
        OpenVrPhoneSurface.Dot => ControlsVisible,
        OpenVrPhoneSurface.Menu => SidebarVisible,
        OpenVrPhoneSurface.TranslationButton => ControlsVisible && Translation is not null,
        OpenVrPhoneSurface.TranslationPanel => TranslationVisible,
        OpenVrPhoneSurface.ClipboardButton => ControlsVisible && Clipboard is not null,
        OpenVrPhoneSurface.ClipboardPanel => ClipboardVisible,
        OpenVrPhoneSurface.Keypad => KeypadVisible,
        _ => PhoneVisible,
    };

    public void SetLocked(bool? locked)
    {
        if (!KeypadEnabled) { _locked = null; return; }
        if (locked is null || locked == _locked) { return; }
        _locked = locked;
        _keypadExpanded = locked.Value;
        EnteredDigitCount = 0;
    }

    public bool ProcessRecall(bool pressed)
    {
        if (!_ready || DashboardVisible) { _previousRecall = true; return false; }
        bool clicked = pressed && !_previousRecall;
        _previousRecall = pressed;
        if (!clicked) { return false; }
        PhoneHidden = false;
        Expanded = false;
        MotionExpanded = false;
        VideoExpanded = false;
        _keypadExpanded = false;
        EnteredDigitCount = 0;
        ResetInput();
        InputRevision++;
        return true;
    }

    public void SetEnvironment(bool ready, bool dashboard, bool keypadEnabled)
    {
        if (DashboardVisible != dashboard || _ready != ready) { ResetInput(); InputRevision++; }
        _ready = ready;
        DashboardVisible = dashboard;
        KeypadEnabled = keypadEnabled;
        if (!keypadEnabled) { EnteredDigitCount = 0; _keypadExpanded = false; _locked = null; }
    }

    private static int Step(IReadOnlyList<int> values, int current, bool up)
    {
        if (up) { foreach (int value in values) { if (value > current) { return value; } } }
        else { for (int i = values.Count - 1; i >= 0; i--) { if (values[i] < current) { return values[i]; } } }
        return current;
    }

    private OpenVrPhoneSurface _focusSurface;
    private OpenVrControlFocus _focus;

    public void PointAt(OpenVrPhoneMenuHit hit, bool pressed)
    {
        _focusSurface = hit.Surface;
        _focus = hit.Target == OpenVrMenuTarget.None ? default :
            OpenVrControlFocus.From(hit, pressed, hit.Surface == OpenVrPhoneSurface.Menu && MediaRowsVisible);
    }

    public OpenVrControlFocus Focus(OpenVrPhoneSurface surface)
    {
        bool selected = surface switch
        {
            OpenVrPhoneSurface.Dot => Expanded,
            OpenVrPhoneSurface.TranslationButton => TranslationExpanded,
            OpenVrPhoneSurface.ClipboardButton => ClipboardExpanded,
            _ => false,
        };
        if (surface != _focusSurface || _focus == default)
        { return selected ? new(1, 1, 62, 62, false, Selected: true) : default; }
        if (!IsSurfaceVisible(surface) ||
            (surface is OpenVrPhoneSurface.ClipboardButton or OpenVrPhoneSurface.ScreenshotButton && !PhoneConnected) ||
            (surface is OpenVrPhoneSurface.ClipboardPanel or OpenVrPhoneSurface.TranslationPanel &&
                _panelGestureTarget != OpenVrMenuTarget.None && _panelDragging)) { return default; }
        return _focus;
    }

    public void ResetInput()
    {
        _focus = default;
        Clipboard?.SetPressed(null);
        Translation?.SetPressed(null);
        _panelGestureTarget = OpenVrMenuTarget.None;
        _stickTarget = OpenVrMenuTarget.None;
        _previousPressed = true;
        CapturedSlider = OpenVrMenuTarget.None;
        _repeatTarget = OpenVrMenuTarget.None;
        SuppressPhoneTouch = true;
    }

    public OpenVrMenuChange ProcessInput(bool validRay, bool insideMenu, OpenVrMenuTarget target,
        float sliderFraction, bool pressed, OpenVrSharedPlayspaceInput playspace, long? timestampMilliseconds = null,
        TranslationPanelHit? translationHit = null, ClipboardPanelHit? clipboardHit = null, float panelY = 0)
    {
        if (!ControlsVisible || !validRay)
        {
            ResetInput();
            return default;
        }
        bool phoneConnected = SynchronizePhoneConnection();
        bool clicked = pressed && !_previousPressed;
        bool released = !pressed && _previousPressed;
        _previousPressed = pressed;
        if (ProcessPanelGesture(insideMenu, target, clicked, released, panelY, translationHit, clipboardHit))
        { SuppressPhoneTouch = true; return new(RefreshPresentation: true); }
        if (!phoneConnected && target is OpenVrMenuTarget.ClipboardToggle or OpenVrMenuTarget.ClipboardAction or OpenVrMenuTarget.Screenshot)
        { SuppressPhoneTouch = true; return new(RefreshPresentation: clicked || released); }
        long now = timestampMilliseconds ?? Environment.TickCount64;
        int repeatUnits = 1;
        bool repeatable = target is OpenVrMenuTarget.MultiplierDown or OpenVrMenuTarget.MultiplierUp or
            OpenVrMenuTarget.StrengthDown or OpenVrMenuTarget.StrengthUp or OpenVrMenuTarget.GravityDown or
            OpenVrMenuTarget.GravityUp or OpenVrMenuTarget.FrictionDown or OpenVrMenuTarget.FrictionUp or
            OpenVrMenuTarget.ResolutionDown or OpenVrMenuTarget.ResolutionUp or OpenVrMenuTarget.BitrateDown or
            OpenVrMenuTarget.BitrateUp or OpenVrMenuTarget.FrameRateDown or OpenVrMenuTarget.FrameRateUp;
        if (!pressed || !insideMenu || !repeatable) { _repeatTarget = OpenVrMenuTarget.None; }
        else if (clicked) { _repeatTarget = target; _repeatStarted = now; _nextRepeat = now + 400; }
        else if (target == _repeatTarget && now >= _nextRepeat)
        {
            clicked = true;
            _nextRepeat = now + 60;
            repeatUnits = now - _repeatStarted >= 2000 ? 5 : 1;
        }
        else if (target != _repeatTarget) { _repeatTarget = OpenVrMenuTarget.None; }
        if (!pressed)
        {
            CapturedSlider = OpenVrMenuTarget.None;
            SuppressPhoneTouch = false;
            return default;
        }
        if (!insideMenu)
        {
            if (clicked && Expanded)
            {
                Expanded = false;
                SuppressPhoneTouch = true;
                return new(RefreshPresentation: true);
            }
            return default;
        }
        if (target == OpenVrMenuTarget.Opacity && Expanded && !MotionExpanded && !VideoExpanded &&
            (clicked || CapturedSlider == target))
        {
            CapturedSlider = target;
            SuppressPhoneTouch = true;
            int previous = OpacityPercent;
            int opacity = float.IsFinite(sliderFraction) ? Math.Clamp((int)MathF.Round(sliderFraction * 100), 0, 100) : previous;
            bool changed = opacity != previous;
            OpacityPercent = opacity;
            return new(RefreshPresentation: changed, OpacityChanged: changed);
        }
        if (!clicked) { return default; }
        SuppressPhoneTouch = true;
        if (target == OpenVrMenuTarget.Dot)
        {
            ClipboardExpanded = false;
            TranslationExpanded = false;
            Expanded = !Expanded;
            return new(RefreshPresentation: true);
        }
        if (target == OpenVrMenuTarget.Screenshot) { Translation?.Screenshot.Submit(); return new(RefreshPresentation: true); }
        if (target == OpenVrMenuTarget.TranslationToggle)
        {
            ClipboardExpanded = false;
            Expanded = false;
            TranslationExpanded = !TranslationExpanded;
            return new(RefreshPresentation: true);
        }
        if (target == OpenVrMenuTarget.ClipboardToggle)
        {
            Expanded = false; TranslationExpanded = false;
            ClipboardExpanded = !ClipboardExpanded; return new(RefreshPresentation: true);
        }
        if (target == OpenVrMenuTarget.KeypadToggle && (Expanded || KeypadVisible) && KeypadEnabled)
        {
            _keypadExpanded = !_keypadExpanded;
            EnteredDigitCount = 0;
            return new(RefreshPresentation: true, PhoneCommand: _keypadExpanded ? new(PhoneInputCommandKind.WakeScreen) : null);
        }
        bool keypadTarget = target is >= OpenVrMenuTarget.Digit0 and <= OpenVrMenuTarget.Confirm;
        if (!Expanded && !(KeypadVisible && keypadTarget)) { return default; }
        if (target == OpenVrMenuTarget.VideoSettings && VideoSettings is { } encoder)
        {
            VideoExpanded = true;
            _editingEncoder = MediaRowsVisible;
            MotionExpanded = false;
            VideoDraft = _videoBaseline = encoder.Current;
            encoder.ClearResult();
            return new(RefreshPresentation: true);
        }
        if (VideoExpanded && !keypadTarget)
        {
            if (target == OpenVrMenuTarget.VideoBack) { VideoExpanded = false; return new(RefreshPresentation: true); }
            if (VideoSettings is null || VideoSettings.State == OpenVrVideoApplyState.Applying) { return new(RefreshPresentation: true); }
            if (target == OpenVrMenuTarget.VideoDiscard)
            {
                VideoDraft = _videoBaseline = VideoSettings.Current;
                VideoSettings.ClearResult();
                return new(RefreshPresentation: true);
            }
            if (!_editingEncoder && target is not (OpenVrMenuTarget.ClassicShell or OpenVrMenuTarget.OrnateShell or OpenVrMenuTarget.VideoApply)) { return default; }
            OpenVrVideoOptions previousVideo = VideoDraft;
            VideoDraft = target switch
            {
                OpenVrMenuTarget.ClassicShell => VideoDraft with { ClassicShell = true },
                OpenVrMenuTarget.OrnateShell => VideoDraft with { ClassicShell = false },
                OpenVrMenuTarget.ResolutionDown or OpenVrMenuTarget.ResolutionUp => VideoDraft with
                { Resolution = Step(VideoSettings.Resolutions, VideoDraft.Resolution, target == OpenVrMenuTarget.ResolutionUp) },
                OpenVrMenuTarget.BitrateDown or OpenVrMenuTarget.BitrateUp => VideoDraft with
                { Bitrate = Step(VideoSettings.Bitrates, VideoDraft.Bitrate, target == OpenVrMenuTarget.BitrateUp) },
                OpenVrMenuTarget.FrameRateDown or OpenVrMenuTarget.FrameRateUp => VideoDraft with
                { FrameRate = Step(VideoSettings.FrameRates, VideoDraft.FrameRate, target == OpenVrMenuTarget.FrameRateUp) },
                _ => VideoDraft,
            };
            if (VideoDraft != previousVideo) { VideoSettings.ClearResult(); }
            if (target == OpenVrMenuTarget.VideoApply) { VideoSettings.Request(VideoDraft); }
            return new(RefreshPresentation: true);
        }
        if (target == OpenVrMenuTarget.MotionSettings)
        {
            MotionExpanded = true;
            MotionDraft = _motionBaseline = playspace.MotionOptions ?? OpenVrPlayspaceMotionOptions.Default;
            return new(RefreshPresentation: true);
        }
        if (target == OpenVrMenuTarget.FlingToggle)
        {
            return new(RefreshPresentation: true, Playspace: new(playspace.PlayspaceEnabled, playspace.Multiplier,
                !playspace.FlingEnabled));
        }
        if (target is OpenVrMenuTarget.MultiplierDown or OpenVrMenuTarget.MultiplierUp)
        {
            return new(RefreshPresentation: true, Playspace: new(playspace.PlayspaceEnabled,
                NextMultiplier(playspace.Multiplier, target == OpenVrMenuTarget.MultiplierUp)));
        }
        if (MotionExpanded && !keypadTarget)
        {
            OpenVrPlayspaceMotionOptions previous = MotionDraft;
            switch (target)
            {
                case OpenVrMenuTarget.MotionBack: MotionExpanded = false; return new(RefreshPresentation: true);
                case OpenVrMenuTarget.StrengthDown:
                case OpenVrMenuTarget.StrengthUp:
                    MotionDraft = MotionDraft with
                    {
                        FlingStrength = Math.Clamp(MathF.Round(MotionDraft.FlingStrength +
                        repeatUnits * (target == OpenVrMenuTarget.StrengthUp ? 0.1f : -0.1f), 1), 0, 20)
                    }; break;
                case OpenVrMenuTarget.GravityDown:
                case OpenVrMenuTarget.GravityUp:
                    MotionDraft = MotionDraft with
                    {
                        Gravity = Math.Clamp(MathF.Round(MotionDraft.Gravity +
                        repeatUnits * (target == OpenVrMenuTarget.GravityUp ? 0.1f : -0.1f), 1), 0, 30)
                    }; break;
                case OpenVrMenuTarget.FrictionDown:
                case OpenVrMenuTarget.FrictionUp:
                    MotionDraft = MotionDraft with
                    {
                        Friction = Math.Clamp(MotionDraft.Friction +
                        repeatUnits * (target == OpenVrMenuTarget.FrictionUp ? 1 : -1), 0, 999)
                    }; break;
                case OpenVrMenuTarget.ResetMode:
                case OpenVrMenuTarget.ResetModePrevious:
                    MotionDraft = MotionDraft with { ResetAllOffsets = !MotionDraft.ResetAllOffsets }; break;
            }
            return previous == MotionDraft ? new(RefreshPresentation: true)
                : new(RefreshPresentation: true, Playspace: new(playspace.PlayspaceEnabled, playspace.Multiplier,
                    playspace.FlingEnabled, MotionDraft));
        }
        switch (target)
        {
            case OpenVrMenuTarget.PhoneToggle:
                PhoneHidden = true;
                Expanded = false; MotionExpanded = false; VideoExpanded = false;
                _previousRecall = true; _keypadExpanded = false; EnteredDigitCount = 0;
                InputRevision++;
                return new(RefreshPresentation: true);
            case OpenVrMenuTarget.ScreenGuardToggle:
                return new(RefreshPresentation: true, PhoneCommand: new(PhoneInputCommandKind.ToggleScreenGuard));
            case OpenVrMenuTarget.PlayspaceReset:
                return new(RefreshPresentation: true, PlayspaceResetRequested: true);
            case OpenVrMenuTarget.PlayspaceToggle:
                return new(RefreshPresentation: true, Playspace: new(!playspace.PlayspaceEnabled, playspace.Multiplier));
        }
        if (KeypadVisible && target is >= OpenVrMenuTarget.Digit0 and <= OpenVrMenuTarget.Confirm)
        {
            if (target <= OpenVrMenuTarget.Digit9) { EnteredDigitCount = Math.Min(16, EnteredDigitCount + 1); }
            else if (target == OpenVrMenuTarget.Backspace) { EnteredDigitCount = Math.Max(0, EnteredDigitCount - 1); }
            else { EnteredDigitCount = 0; }
            OpenVrPhoneInputCommand command = target switch
            {
                OpenVrMenuTarget.Backspace => new(PhoneInputCommandKind.UnlockBackspace),
                OpenVrMenuTarget.Confirm => new(PhoneInputCommandKind.UnlockConfirm),
                _ => new(PhoneInputCommandKind.UnlockDigit, UnlockDigit: (int)target - (int)OpenVrMenuTarget.Digit0),
            };
            return new(RefreshPresentation: true, PhoneCommand: command);
        }
        return new(RefreshPresentation: true);
    }

    internal static int NextMultiplier(float current, bool increase)
    {
        ReadOnlySpan<int> steps = [1, 5, 10, 20, 40];
        if (increase)
        {
            foreach (int step in steps) { if (step > current) { return step; } }
            return 40;
        }
        for (int index = steps.Length - 1; index >= 0; index--) { if (steps[index] < current) { return steps[index]; } }
        return 1;
    }
}
