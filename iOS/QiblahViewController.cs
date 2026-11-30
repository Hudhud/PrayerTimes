using System.Globalization;
using Application.Calendars;
using Calculation;
using Foundation;
using UIKit;

namespace SalahTimes.iOS;

internal sealed class QiblahViewController : PrayerViewController
{
    private const string CityKey = "qiblah-city";
    private const string UseDeviceKey = "qiblah-use-device";
    private const string HapticsKey = "qiblah-alignment-haptics";
    private readonly NSUserDefaults preferences = NSUserDefaults.StandardUserDefaults;
    private readonly QiblahSensors sensors = new();
    private readonly QiblahHeading heading = new();
    private PrayerCity? chosenCity;
    private PrayerCity? calculatedCity;
    private QiblahDirection? cityDirection;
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
        chosenCity = state.Places.Find(preferences.StringForKey(CityKey));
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

        locate = RowButton(T("Start live-kompas", "Start live compass"), RequestDeviceLocation, "location");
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

        var city = RowButton(T("Vælg by", "Choose city"), OpenQiblahPlaces, "magnifyingglass");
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
        Content.AddArrangedSubview(Card(city, hapticsRow));
        UpdatePresentation();
    }

    private void Resume()
    {
        if (active)
        {
            return;
        }
        active = true;
        if (preferences.BoolForKey(UseDeviceKey))
        {
            sensors.Start(InterfaceOrientationForHeading, allowPrompt: false);
        }
        UpdatePresentation();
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
        preferences.SetBool(true, UseDeviceKey);
        heading.Reset();
        sensors.Start(InterfaceOrientationForHeading, allowPrompt: true);
    }

    private void OpenQiblahPlaces() =>
        NavigationController?.PushViewController(new PlacesViewController(State, SelectCity, FallbackCity), animated: true);

    private PrayerCity? FallbackCity => chosenCity ?? State.SelectedPlace;

    private void SelectCity(PrayerCity city)
    {
        chosenCity = city;
        preferences.SetString(city.Slug, CityKey);
        preferences.SetBool(false, UseDeviceKey);
        Pause();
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
        var city = fix is null ? FallbackCity : null;
        if (!Equals(city, calculatedCity))
        {
            calculatedCity = city;
            cityDirection = city is null ? null : CalculateCityBearing(city);
        }

        var direction = fix?.Direction ?? cityDirection;
        var degrees = direction?.Degrees;
        var (guidance, instruction) = GetInstruction(fix, direction);
        var position = QiblahDialPosition.From(degrees, guidance, UIAccessibility.IsReduceMotionEnabled);
        var aligned = position.IsAligned;
        var denied = sensors.Status == QiblahLocationStatus.Denied;
        var pending = sensors.Status is QiblahLocationStatus.Finding or QiblahLocationStatus.WaitingForPermission;
        var settingsNeeded = denied || fix?.PrecisePermission == false;
        var location = fix is not null
            ? fix.CanGuide ? T("Din placering", "Your location") : T("Din omtrentlige placering", "Your approximate location")
            : city is { } place ? T($"Omtrentlig placering · {place.Name}", $"Approximate location · {place.Name}")
            : T("Ingen placering valgt", "No location selected");

        SetText(source, location);
        SetText(mode, position.IsLive ? T("Live-kompas", "Live compass") : T("Nord opad", "North-up view"));
        SetText(bearingLabel, degrees is { } bearing ? FormatBearing(bearing) : "");
        mode.Hidden = degrees is null;
        SetText(hint, position.IsLive
            ? T("Hold telefonen fladt, og drej, til Kaaba-markøren er øverst.",
                "Hold the phone flat and turn until the Kaaba marker is at the top.")
            : instruction);
        bearingLabel.Hidden = degrees is null;
        instructionLabel.Hidden = !position.IsLive;
        SetText(instructionLabel, aligned ? $"✓ {instruction}" : instruction);
        if (instructionLabel.AccessibilityLabel != instruction)
        {
            instructionLabel.AccessibilityLabel = instruction;
        }
        instructionLabel.TextColor = aligned ? PrayerTheme.CurrentAccent : PrayerTheme.Text;
        locate.Hidden = denied || fix?.CanGuide == true;
        locate.Enabled = !pending;
        locationSettings.Hidden = !settingsNeeded;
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

    private (QiblahGuidance? Guidance, string Instruction) GetInstruction(QiblahDeviceFix? fix, QiblahDirection? direction)
    {
        if (fix?.CanGuide == true && direction is { Status: QiblahBearingStatus.Valid, Degrees: { } bearing } &&
            sensors.Heading is { } sample)
        {
            var tilt = sensors.Tilt;
            var guidance = heading.Update(bearing, sample.Degrees, sample.Timestamp, DateTimeOffset.UtcNow,
                tilt == QiblahTiltStatus.Flat, sample.IsReliable && tilt != QiblahTiltStatus.Unavailable);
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
        return (null, FallbackInstruction(fix, direction));
    }

    private string FallbackInstruction(QiblahDeviceFix? fix, QiblahDirection? direction)
    {
        if (direction?.Status == QiblahBearingStatus.AtKaaba)
        {
            return fix is null
                ? T("Brug din præcise placering tæt på Kaabaen.", "Use your precise location near the Kaaba.")
                : T("Følg vejledningen ved Kaabaen.", "Follow on-site guidance at the Kaaba.");
        }
        if (direction?.Status is QiblahBearingStatus.Ambiguous or QiblahBearingStatus.Pole or QiblahBearingStatus.Uncertain)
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
                _ => direction?.Degrees is null
                    ? T("Vælg en by, eller brug din placering.", "Choose a city or use your location.")
                    : T("Brug din placering til live-vejledning.", "Use your location for live guidance.")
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
        if (!sensors.HasCompass || sensors.Tilt == QiblahTiltStatus.Unavailable)
        {
            return T("Live-kompasset er ikke tilgængeligt på denne enhed.", "Live compass is unavailable on this device.");
        }
        return sensors.Tilt switch
        {
            QiblahTiltStatus.Tilted => T("Hold telefonen fladt.", "Hold your phone flat."),
            QiblahTiltStatus.Waiting => T("Hold telefonen fladt og stille.", "Hold your phone flat and still."),
            _ when sensors.Heading is null => T("Hold telefonen stille.", "Hold your phone still."),
            _ => T("Flyt dig væk fra metal og magneter.", "Move away from metal and magnets.")
        };
    }

    private static QiblahDirection? CalculateCityBearing(PrayerCity city) =>
        double.TryParse(city.Latitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var latitude) &&
        double.TryParse(city.Longitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var longitude)
            ? QiblahBearing.Calculate(latitude, longitude, QiblahBearing.CatalogUncertaintyMeters)
            : null;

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
