using Calculation;
using Foundation;
using UIKit;

namespace SalahTimes.iOS;

internal sealed class QiblahViewController : PrayerViewController
{
    private const string HapticsKey = "qiblah-alignment-haptics";
    private readonly NSUserDefaults preferences = NSUserDefaults.StandardUserDefaults;
    private readonly QiblahSensors sensors = new();
    private readonly QiblahHeading heading = new();
    private bool active;
    private bool wasAligned;
    private NSObject[] observers = [];
    private UILabel source = null!;
    private UILabel mode = null!;
    private UILabel hint = null!;
    private UILabel bearingLabel = null!;
    private UILabel instructionLabel = null!;
    private UIButton locate = null!;
    private UIButton locationSettings = null!;
    private QiblahDial dial = null!;

    public QiblahViewController(PrayerAppState state) : base(state)
    {
        sensors.Changed += UpdatePresentation;
    }

    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        if (View?.Window?.WindowScene is not { } scene)
        {
            return;
        }
        var center = NSNotificationCenter.DefaultCenter;
        observers =
        [
            center.AddObserver(UIScene.DidActivateNotification, _ => Resume(), scene),
            center.AddObserver(UIScene.DidEnterBackgroundNotification, _ => Pause(), scene),
            UIApplication.Notifications.ObserveReduceMotionStatusDidChange((_, _) => UpdatePresentation()),
            UIApplication.Notifications.ObserveDarkerSystemColorsStatusDidChange((_, _) => dial.SetNeedsDisplay())
        ];
        if (scene.ActivationState == UISceneActivationState.ForegroundActive)
        {
            Resume();
        }
    }

    public override void ViewWillDisappear(bool animated)
    {
        Pause();
        var center = NSNotificationCenter.DefaultCenter;
        foreach (var observer in observers)
        {
            center.RemoveObserver(observer);
            observer.Dispose();
        }
        observers = [];
        base.ViewWillDisappear(animated);
    }

    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();
        sensors.SetOrientation(InterfaceOrientationForHeading);
    }

    private UIInterfaceOrientation InterfaceOrientationForHeading
    {
        get
        {
            var scene = View?.Window?.WindowScene;
            return OperatingSystem.IsIOSVersionAtLeast(26)
                ? scene?.EffectiveGeometry.InterfaceOrientation ?? UIInterfaceOrientation.Portrait
                : scene?.InterfaceOrientation ?? UIInterfaceOrientation.Portrait;
        }
    }

    protected override void Render()
    {
        source = Label("", UIFontTextStyle.Callout);
        mode = MutedLabel("");
        hint = Label("", UIFontTextStyle.Callout);
        dial = new QiblahDial(T("Ø", "E"), T("V", "W"));
        bearingLabel = Heading("", UIFontTextStyle.Title2);
        instructionLabel = Label("", UIFontTextStyle.Headline);
        foreach (var label in new[] { source, mode, hint, bearingLabel, instructionLabel })
        {
            label.TextAlignment = UITextAlignment.Center;
        }

        locate = RowButton(T("Brug min placering", "Use my location"), RequestDeviceLocation, "location");
        locationSettings = RowButton(T("Åbn iOS-indstillinger", "Open iOS Settings"), OpenLocationSettings, "gearshape");
        var panel = new PrayerPanel(PrayerTheme.Surface, PrayerTheme.Outline, 22, 14);
        panel.AddArrangedSubview(source);
        panel.AddArrangedSubview(mode);
        panel.AddArrangedSubview(locate);
        panel.AddArrangedSubview(locationSettings);
        panel.AddArrangedSubview(hint);
        panel.AddArrangedSubview(dial);
        panel.AddArrangedSubview(bearingLabel);
        panel.AddArrangedSubview(instructionLabel);
        Content.AddArrangedSubview(panel);

        var hapticsLabel = Label(T("Haptisk signal ved justering", "Haptic cue when aligned"));
        hapticsLabel.IsAccessibilityElement = false;
        var haptics = new UISwitch
        {
            On = preferences.BoolForKey(HapticsKey),
            OnTintColor = PrayerTheme.SwitchOn,
            AccessibilityLabel = hapticsLabel.Text
        };
        haptics.ValueChanged += (_, _) => preferences.SetBool(haptics.On, HapticsKey);
        haptics.SetContentCompressionResistancePriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
        var hapticsRow = new UIStackView([hapticsLabel, haptics]) { Alignment = UIStackViewAlignment.Center, Spacing = 12 };
        Content.AddArrangedSubview(Card(hapticsRow));
        UpdatePresentation();
    }

    private void Resume()
    {
        if (active)
        {
            return;
        }
        active = true;
        sensors.Start(InterfaceOrientationForHeading, allowPrompt: false);
    }

    private void Pause()
    {
        active = false;
        sensors.Stop();
        heading.Reset();
        wasAligned = false;
        UpdatePresentation();
    }

    private void RequestDeviceLocation()
    {
        heading.Reset();
        sensors.Start(InterfaceOrientationForHeading, allowPrompt: true);
    }

    private static void OpenLocationSettings() =>
        UIApplication.SharedApplication.OpenUrl(new NSUrl(UIApplication.OpenSettingsUrlString.ToString()),
            new UIApplicationOpenUrlOptions(), null);

    private void UpdatePresentation()
    {
        if (source is null)
        {
            return;
        }
        var fix = sensors.Fix;
        var degrees = fix?.Direction.Degrees;
        var level = sensors.Level;
        var (guidance, instruction) = GetInstruction(fix, level);
        var position = QiblahDialPosition.From(degrees, guidance, UIAccessibility.IsReduceMotionEnabled, level);
        var aligned = position.IsAligned;
        var paused = !position.IsLive && degrees is not null;
        var denied = sensors.Status == QiblahLocationStatus.Denied;
        var pending = sensors.Status is QiblahLocationStatus.Finding or QiblahLocationStatus.WaitingForPermission;
        var settingsNeeded = denied || fix?.PrecisePermission == false;
        source.Hidden = fix is null;
        if (fix is not null)
        {
            SetText(source, fix.CanGuide ? T("Din placering", "Your location")
                : T("Din omtrentlige placering", "Your approximate location"));
        }
        mode.TextColor = paused ? PrayerTheme.Warning : PrayerTheme.Muted;
        hint.TextColor = paused ? PrayerTheme.Warning : PrayerTheme.Text;
        SetText(mode, position.IsLive ? T("Live-kompas", "Live compass")
            : T("Live-kompas på pause · Nord opad", "Live compass paused · North-up view"));
        SetText(bearingLabel, degrees is { } bearing ? FormatBearing(bearing) : "");
        mode.Hidden = degrees is null;
        SetText(hint, position switch
        {
            { IsLive: true } => T("Hold telefonen fladt, og drej, til Kaaba-markøren er øverst.",
                "Hold the phone flat and turn until the Kaaba marker is at the top."),
            { Level.IsFaceUp: true } => T("Hold telefonen fladt, så boblen kommer ind i midten.",
                "Hold the phone flat to center the bubble."),
            { Level.IsFaceUp: false } => T("Vend telefonen, så skærmen vender opad.", "Turn the phone screen-side up."),
            _ => instruction
        });
        bearingLabel.Hidden = degrees is null;
        instructionLabel.Hidden = !position.IsLive;
        SetText(instructionLabel, aligned ? $"✓ {instruction}" : instruction);
        if (instructionLabel.AccessibilityLabel != instruction)
        {
            instructionLabel.AccessibilityLabel = instruction;
        }
        instructionLabel.TextColor = aligned ? PrayerTheme.CurrentAccent : PrayerTheme.Text;
        locate.Hidden = settingsNeeded || pending || fix?.CanGuide == true;
        locationSettings.Hidden = !settingsNeeded;
        dial.Hidden = degrees is null;
        dial.Present(position);

        if (aligned && !wasAligned && active)
        {
            if (guidance?.Cue == true && preferences.BoolForKey(HapticsKey))
            {
                using var feedback = new UINotificationFeedbackGenerator();
                feedback.NotificationOccurred(UINotificationFeedbackType.Success);
            }
            if (UIAccessibility.IsVoiceOverRunning)
            {
                using var announcement = new NSString(instruction);
                UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, announcement);
            }
        }
        wasAligned = aligned;
    }

    private (QiblahGuidance? Guidance, string Instruction) GetInstruction(QiblahDeviceFix? fix, QiblahLevel? level)
    {
        var now = DateTimeOffset.UtcNow;
        if (fix is { CanGuide: true, Direction: { Status: QiblahBearingStatus.Valid, Degrees: { } bearing } } &&
            sensors.Heading is { } sample)
        {
            var guidance = heading.Update(bearing, sample.Degrees, sample.Timestamp, now,
                level?.IsFlat == true, sample.IsReliable);
            if (guidance.Status == QiblahHeadingStatus.Aligned)
            {
                return (guidance, T("Telefonens top peger mod Kaabaen.", "The top of your phone points toward the Kaaba."));
            }
            if (guidance.Status == QiblahHeadingStatus.Live)
            {
                var turn = Math.Round(guidance.TurnDegrees, MidpointRounding.AwayFromZero);
                return (guidance, turn switch
                {
                    > 0 => T($"Drej til højre {turn:0}°", $"Turn right {turn:0}°"),
                    < 0 => T($"Drej til venstre {-turn:0}°", $"Turn left {-turn:0}°"),
                    _ => T("Hold telefonen stille.", "Hold your phone still.")
                });
            }
        }
        else
        {
            heading.Reset();
        }
        return (null, FallbackInstruction(fix, level, now));
    }

    private string FallbackInstruction(QiblahDeviceFix? fix, QiblahLevel? level, DateTimeOffset now)
    {
        if (fix?.Direction.Status == QiblahBearingStatus.AtKaaba)
        {
            return T("Følg vejledningen ved Kaabaen.", "Follow on-site guidance at the Kaaba.");
        }
        if (fix?.Direction.Status is QiblahBearingStatus.Ambiguous or QiblahBearingStatus.Pole or QiblahBearingStatus.Uncertain)
        {
            return T("Retningen er usikker ved denne placering.", "Direction is uncertain at this location.");
        }
        if (fix is null)
        {
            return sensors.Status switch
            {
                QiblahLocationStatus.WaitingForPermission => T("Tillad placering for at bruge live-kompasset.", "Allow location access to use the live compass."),
                QiblahLocationStatus.Finding => T("Finder din placering…", "Finding your location…"),
                QiblahLocationStatus.Denied => T("Giv adgang til placering i iOS-indstillinger.", "Allow location access in iOS Settings."),
                QiblahLocationStatus.Unavailable => T("Prøv igen udendørs for at finde din placering.", "Try again outdoors to find your location."),
                _ => T("Giv adgang til placering for at finde Qiblah.", "Allow location to find the Qiblah.")
            };
        }
        if (!fix.PrecisePermission)
        {
            return T("Slå Præcis lokalitet til i iOS-indstillinger.", "Enable Precise Location in iOS Settings.");
        }
        if (!fix.CanGuide)
        {
            return T("Gå udenfor for at få en mere præcis placering.", "Move outdoors for a better location fix.");
        }
        if (!sensors.HasCompass || !sensors.HasMotion)
        {
            return T("Live-kompasset er ikke tilgængeligt på denne enhed.", "Live compass is unavailable on this device.");
        }
        var sample = sensors.Heading;
        var hasCurrentHeading = sample is not null && QiblahHeading.IsCurrent(sample.Timestamp, now);
        if (hasCurrentHeading && sample?.HasMagneticInterference == true)
        {
            return T("Mulig magnetisk forstyrrelse. Fjern magnetisk cover eller holder, gå væk fra metal, og hold telefonen fladt.",
                "Possible magnetic interference. Remove any magnetic case or mount, move away from metal, then hold your phone flat.");
        }
        return level switch
        {
            null => T("Hold telefonen fladt og stille.", "Hold your phone flat and still."),
            _ when !hasCurrentHeading => T("Venter på en kompasaflæsning…", "Waiting for a compass reading…"),
            _ => T("Kompasaflæsningen er usikker. Følg iPhones kalibreringsvejledning, hvis den vises.",
                "Compass reading is unreliable. Follow the iPhone calibration prompt if it appears.")
        };
    }

    private string FormatBearing(double bearing)
    {
        var rounded = (int)Math.Round(bearing, MidpointRounding.AwayFromZero) % 360;
        var direction = ((int)((bearing + 22.5) / 45) % 8) switch
        {
            0 => T("Nord", "North"),
            1 => T("Nordøst", "Northeast"),
            2 => T("Øst", "East"),
            3 => T("Sydøst", "Southeast"),
            4 => T("Syd", "South"),
            5 => T("Sydvest", "Southwest"),
            6 => T("Vest", "West"),
            _ => T("Nordvest", "Northwest")
        };
        return T($"{rounded}° sand · {direction}", $"{rounded}° true · {direction}");
    }

    private static void SetText(UILabel label, string value)
    {
        if (label.Text != value)
        {
            label.Text = value;
        }
    }
}
