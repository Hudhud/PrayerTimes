using Android.Animation;
using Android.Hardware;
using Android.OS;
using Android.Views;
using Android.Widget;
using Calculation;

namespace SalahTimes.AndroidApp;

public sealed partial class MainActivity
{
    private readonly QiblahHeading qiblahHeading = new();
    private QiblahCompass qiblahCompass = null!;
    private TextView qiblahSource = null!;
    private TextView qiblahBearing = null!;
    private TextView qiblahMode = null!;
    private TextView qiblahHint = null!;
    private TextView qiblahInstruction = null!;
    private Button qiblahUseDevice = null!;
    private QiblahSensor? qiblahSensor;
    private bool qiblahSensorUnavailable;
    private QiblahSensorReading? qiblahReading;
    private (QiblahDeviceFix Fix, DateOnly Date, MagneticField? Result)? qiblahField;
    private bool qiblahReducedMotion;

    private void RenderQiblah()
    {
        AddHeading("Qiblah");
        qiblahSource = QiblahLabel(15, bold: true, bottom: 12);
        qiblahSource.AccessibilityLiveRegion = AccessibilityLiveRegion.Polite;
        qiblahMode = QiblahLabel(14, bottom: 8);
        qiblahUseDevice = ActionButton("", RequestQiblahLocation, selected: true);
        content.AddView(qiblahUseDevice, MatchWidth(bottom: 12));
        qiblahHint = QiblahLabel(15, bottom: 12);
        qiblahCompass = new QiblahCompass(this);
        content.AddView(qiblahCompass, MatchWidth(bottom: 12));
        qiblahBearing = QiblahLabel(21, bold: true, bottom: 4);
        qiblahInstruction = QiblahLabel(17, bold: true, bottom: 14);

        UpdateQiblahView();
        StartQiblahTracking();
    }

    private TextView QiblahLabel(float size, bool bold = false, int bottom = 0)
    {
        var label = Label("", size, bold ? Text : Muted, bold);
        label.Gravity = GravityFlags.Center;
        content.AddView(label, MatchWidth(bottom: bottom));
        return label;
    }

    private void UpdateQiblahView()
    {
        if (screen != Screen.Qiblah)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var fix = qiblahFix is { IsCurrent: true } current ? current : null;
        var liveFix = fix?.IsLive(now) == true;
        var direction = fix?.Direction;
        var bearing = direction?.Degrees;
        var source = fix is null ? null : liveFix ? T("Din placering", "Your location")
            : T("Din omtrentlige placering", "Your approximate location");
        SetQiblahLabel(qiblahSource, source);
        if (bearing is { } degrees)
        {
            var rounded = (int)Math.Round(degrees) % 360;
            var cardinal = QiblahCardinal(degrees);
            SetQiblahLabel(qiblahBearing, T($"{rounded}° fra sand nord · {cardinal}",
                $"{rounded}° true · {cardinal}"));
            var spokenBearing = T($"{rounded} grader fra sand nord, {cardinal}",
                $"{rounded} degrees from true north, {cardinal}");
            if (qiblahBearing.ContentDescription != spokenBearing)
            {
                qiblahBearing.ContentDescription = spokenBearing;
            }
        }
        else
        {
            SetQiblahLabel(qiblahBearing, null);
        }

        var findingLocation = qiblahPermissionPending ||
            (qiblahLocationDeadline > SystemClock.ElapsedRealtime() && fix is null);
        QiblahGuidance? guidance = null;
        QiblahLevel? level = null;
        var magneticInterference = false;
        if (liveFix && direction is { Status: QiblahBearingStatus.Valid } && bearing is not null)
        {
            guidance = LiveQiblahGuidance(fix!, bearing.Value, now, out level, out magneticInterference);
        }
        else
        {
            StopQiblahSensor();
        }
        var weakField = liveFix && direction is { Status: QiblahBearingStatus.Valid } &&
            qiblahField?.Result?.Zone == MagneticZone.Weak;
        var position = QiblahDialPosition.From(bearing, guidance, qiblahReducedMotion, level);
        var instruction = position.Level switch
        {
            { IsFaceUp: true } => T("Hold telefonen fladt, så boblen kommer ind i midten.",
                "Hold the phone flat to center the bubble."),
            { IsFaceUp: false } => T("Vend telefonen, så skærmen vender opad.", "Turn the phone screen-side up."),
            null => QiblahInstruction(direction, guidance, fix, liveFix, findingLocation, weakField, magneticInterference)
        };
        var aligned = position.IsAligned;
        var paused = !position.IsLive && bearing is not null;
        qiblahCompass.Visibility = bearing is null ? ViewStates.Gone : ViewStates.Visible;
        qiblahCompass.SetPosition(position);
        var mode = (position.IsLive, bearing is not null, weakField) switch
        {
            (true, _, true) => T("Live-kompas · Svagt magnetisk signal", "Live compass · Weak magnetic signal"),
            (true, _, false) => T("Live-kompas", "Live compass"),
            (false, true, true) => T("Nord opad · Svagt magnetisk signal", "North-up view · Weak magnetic signal"),
            (false, true, false) => T("Live-kompas på pause · Nord opad", "Live compass paused · North-up view"),
            _ => null
        };
        var statusColor = paused ? Warning : Muted;
        qiblahMode.SetTextColor(statusColor);
        qiblahHint.SetTextColor(statusColor);
        SetQiblahLabel(qiblahMode, mode);
        SetQiblahLabel(qiblahHint, position.IsLive
            ? T("Hold telefonen fladt, og drej, til Kaaba-markøren er øverst.",
                "Hold the phone flat and turn until the Kaaba marker is at the top.")
            : instruction);

        var cue = guidance?.Cue == true;
        qiblahInstruction.SetTextColor(aligned ? CurrentAccent : Text);
        qiblahInstruction.AccessibilityLiveRegion = aligned &&
            (cue || qiblahInstruction.AccessibilityLiveRegion == AccessibilityLiveRegion.Polite)
            ? AccessibilityLiveRegion.Polite : AccessibilityLiveRegion.None;
        SetQiblahLabel(qiblahInstruction, position.IsLive ? instruction : null);
        if (cue)
        {
            qiblahCompass.PerformHapticFeedback(OperatingSystem.IsAndroidVersionAtLeast(30)
                ? FeedbackConstants.Confirm : FeedbackConstants.KeyboardTap);
        }

        var action = liveFix || findingLocation ? null
            : LocationPermissionBlocked || (HasLocationPermission && !PreciseLocationAllowed)
                ? T("Åbn appindstillinger", "Open app settings")
            : HasLocationPermission ? T("Prøv igen", "Try again")
            : T("Tillad placering", "Allow location");
        SetQiblahLabel(qiblahUseDevice, action);
    }

    private QiblahGuidance? LiveQiblahGuidance(QiblahDeviceFix fix, double bearing, DateTimeOffset now,
        out QiblahLevel? level, out bool magneticInterference)
    {
        level = null;
        magneticInterference = false;
        var day = DateOnly.FromDateTime(now.UtcDateTime);
        if (qiblahField is not { } field || !ReferenceEquals(field.Fix, fix) || field.Date != day)
        {
            var model = Wmm2025.Evaluate(fix.Latitude, fix.Longitude, fix.Altitude, now);
            if (qiblahField?.Result?.Zone != model?.Zone)
            {
                qiblahHeading.Reset();
            }
            qiblahField = (fix, day, model);
        }
        if (qiblahField.Value.Result is not { } magneticField || magneticField.Zone == MagneticZone.Blackout)
        {
            StopQiblahSensor();
            return null;
        }

        StartQiblahSensor();
        var elapsed = SystemClock.ElapsedRealtimeNanos();
        if (qiblahReading is not { } reading || !reading.IsCurrent(elapsed))
        {
            qiblahHeading.Reset();
            return null;
        }
        level = reading.Level;
        var strengthMatches = magneticField.MatchesStrength(reading.FieldMicrotesla);
        var fieldMatches = reading.FieldMicrotesla is null || strengthMatches == true;
        magneticInterference = strengthMatches == false;
        var guidance = qiblahHeading.Update(bearing,
            QiblahBearing.TrueHeading(reading.MagneticHeading, magneticField.DeclinationDegrees),
            DateTimeOffset.UnixEpoch.AddTicks(reading.Timestamp / 100),
            DateTimeOffset.UnixEpoch.AddTicks(elapsed / 100),
            level?.IsFlat == true, reading.IsReliable && fieldMatches);
        return magneticField.Zone == MagneticZone.Weak && guidance.Status == QiblahHeadingStatus.Aligned
            ? guidance with { Status = QiblahHeadingStatus.Live, Cue = false }
            : guidance;
    }

    private string QiblahInstruction(QiblahDirection? direction, QiblahGuidance? guidance, QiblahDeviceFix? fix,
        bool liveFix, bool findingLocation, bool weakField, bool magneticInterference)
    {
        switch (direction?.Status)
        {
            case QiblahBearingStatus.AtKaaba:
                return T("Du kan være tæt på Kaabaen. Søg vejledning på stedet.",
                    "You may be near the Kaaba. Ask for guidance on site.");
            case QiblahBearingStatus.Uncertain:
            case QiblahBearingStatus.Ambiguous:
                return T("Usikker retning herfra.", "The direction is uncertain from here.");
            case QiblahBearingStatus.Pole:
            case QiblahBearingStatus.Invalid:
                return T("Retningen kan ikke beregnes herfra.", "The direction is unavailable from here.");
        }
        if (!liveFix)
        {
            if (findingLocation)
            {
                return T("Finder din placering…", "Finding your location…");
            }
            return qiblahLocationStatus ?? (fix is not null
                ? fix.PrecisePermission
                    ? T("Gå udendørs for at få en mere præcis placering.", "Move outdoors for a more precise location.")
                    : T("Tillad præcis placering for at bruge kompasset.", "Allow precise location to use live guidance.")
                : HasLocationPermission
                    ? T("Din aktuelle placering kunne ikke findes. Prøv igen udendørs.",
                        "Your current location could not be found. Try again outdoors.")
                    : T("Giv adgang til placering for at finde Qiblah.", "Allow location to find the Qiblah."));
        }
        if (qiblahField?.Result is null)
        {
            return T("En aktuel magnetmodel er ikke tilgængelig.", "A current magnetic model is unavailable.");
        }
        if (qiblahField.Value.Result.Zone == MagneticZone.Blackout)
        {
            return T("Det magnetiske signal er for svagt til at bruge kompasset.",
                "The magnetic signal is too weak for live guidance.");
        }
        if (qiblahSensorUnavailable)
        {
            return T("Telefonen har ingen anvendelig kompassensor.", "This phone has no usable compass sensor.");
        }
        if (magneticInterference)
        {
            return T("Mulig magnetisk forstyrrelse. Fjern magnetisk cover eller holder, gå væk fra metal, og hold telefonen fladt.",
                "Possible magnetic interference. Remove any magnetic case or mount, move away from metal, then hold your phone flat.");
        }
        return guidance?.Status switch
        {
            QiblahHeadingStatus.Tilted => T("Hold telefonen fladt med skærmen opad.", "Hold the phone flat, screen-side up."),
            QiblahHeadingStatus.Unreliable => T("Kompasaflæsningen er usikker. Bevæg telefonen i et ottetal, og hold den derefter fladt.",
                "Compass reading is unreliable. Move your phone in a figure eight, then hold it flat."),
            QiblahHeadingStatus.Live => DescribeQiblahTurn(guidance.Value.TurnDegrees, weakField),
            QiblahHeadingStatus.Aligned => T("Telefonens top peger mod Kaabaen.", "The top of your phone points toward the Kaaba."),
            _ => T("Venter på en kompasaflæsning…", "Waiting for a compass reading…")
        };
    }

    private string DescribeQiblahTurn(double turn, bool weakField)
    {
        var distance = (int)Math.Round(Math.Abs(turn));
        if (distance <= 5)
        {
            return weakField
                ? T("Sammenlign retningen med sand nord", "Check the direction against true north")
                : T("Hold telefonen stille", "Hold your phone steady");
        }
        return turn < 0 ? T($"Drej {distance}° til venstre", $"Turn left {distance}°")
            : T($"Drej {distance}° til højre", $"Turn right {distance}°");
    }

    private string QiblahCardinal(double degrees) => ((int)Math.Round(degrees / 45) % 8) switch
    {
        1 => T("Nordøst", "Northeast"),
        2 => T("Øst", "East"),
        3 => T("Sydøst", "Southeast"),
        4 => T("Syd", "South"),
        5 => T("Sydvest", "Southwest"),
        6 => T("Vest", "West"),
        7 => T("Nordvest", "Northwest"),
        _ => T("Nord", "North")
    };

    private static void SetQiblahLabel(TextView label, string? text)
    {
        var visibility = text is null ? ViewStates.Gone : ViewStates.Visible;
        if (label.Visibility != visibility)
        {
            label.Visibility = visibility;
        }
        if (text is not null && label.Text != text)
        {
            label.Text = text;
        }
    }

    private void StartQiblahSensor()
    {
        if (!qiblahResumed || qiblahSensor is not null || qiblahSensorUnavailable)
        {
            return;
        }
        if (GetSystemService(SensorService) is SensorManager manager)
        {
            var sensor = new QiblahSensor(manager, QiblahDisplayRotation, ReceiveQiblahHeading);
            if (sensor.Start())
            {
                qiblahSensor = sensor;
                qiblahReducedMotion = !ValueAnimator.AreAnimatorsEnabled();
                return;
            }
            sensor.Dispose();
        }
        qiblahSensorUnavailable = true;
    }

    private void ReceiveQiblahHeading(QiblahSensorReading reading)
    {
        if (qiblahSensor is null)
        {
            return;
        }
        if (qiblahReading is { } previous && previous.FromRotationVector != reading.FromRotationVector)
        {
            qiblahHeading.Reset();
        }
        qiblahReading = reading;
        UpdateQiblahView();
    }

    private void StopQiblahSensor()
    {
        if (qiblahSensor is { } sensor)
        {
            qiblahSensor = null;
            sensor.Stop();
            sensor.Dispose();
        }
        qiblahReading = null;
        qiblahHeading.Reset();
    }

    private SurfaceOrientation QiblahDisplayRotation() => OperatingSystem.IsAndroidVersionAtLeast(30)
        ? Display?.Rotation ?? SurfaceOrientation.Rotation0
        : WindowManager?.DefaultDisplay?.Rotation ?? SurfaceOrientation.Rotation0;
}
