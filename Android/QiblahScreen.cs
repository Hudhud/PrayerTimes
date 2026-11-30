using System.Globalization;
using Android.Animation;
using Android.Hardware;
using Android.OS;
using Android.Views;
using Android.Widget;
using Application.Calendars;
using Calculation;

namespace SalahTimes.AndroidApp;

public sealed partial class MainActivity
{
    private const string QiblahCityKey = "qiblah-city";
    private readonly QiblahHeading qiblahHeading = new();
    private QiblahCompass qiblahCompass = null!;
    private TextView qiblahSource = null!;
    private TextView qiblahBearing = null!;
    private TextView qiblahMode = null!;
    private TextView qiblahHint = null!;
    private TextView qiblahInstruction = null!;
    private Button qiblahUseDevice = null!;
    private PrayerCity? qiblahSelectedCity;
    private PrayerCity? qiblahCatalogCity;
    private QiblahDirection? qiblahCatalogDirection;
    private QiblahSensor? qiblahSensor;
    private bool qiblahSensorUnavailable;
    private QiblahSensorReading? qiblahReading;
    private (QiblahDeviceFix Fix, DateOnly Date, MagneticField? Result)? qiblahField;
    private bool qiblahReducedMotion;

    private void RenderQiblah()
    {
        qiblahSelectedCity = places.Find(preferences.GetString(QiblahCityKey, null));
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
        content.AddView(ActionButton(T("Vælg en by", "Choose a city"), OpenQiblahPlaces), MatchWidth());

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

    private void OpenQiblahPlaces()
    {
        returnScrollPosition = scroll.ScrollY;
        Show(Screen.QiblahPlaces);
    }

    private void RenderQiblahPlaces()
    {
        AddHeading(T("Vælg en by til Qiblah", "Choose a city for Qiblah"));
        AddPlaceSearch(city =>
        {
            using var edit = preferences.Edit();
            edit?.PutString(QiblahCityKey, city.Slug)?.PutBoolean(QiblahUseDeviceKey, false)?.Apply();
            qiblahLocationStatus = null;
            HideKeyboard();
            Show(Screen.Qiblah);
        });
    }

    private void UpdateQiblahView()
    {
        if (screen != Screen.Qiblah)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var city = qiblahSelectedCity ?? (HasSelectedPlace ? place : null);
        if (qiblahCatalogCity != city)
        {
            qiblahCatalogCity = city;
            qiblahCatalogDirection = city is not null &&
                double.TryParse(city.Latitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var latitude) &&
                double.TryParse(city.Longitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var longitude)
                ? QiblahBearing.Calculate(latitude, longitude, QiblahBearing.CatalogUncertaintyMeters)
                : null;
        }
        var fix = qiblahFix is { IsCurrent: true } current ? current : null;
        var liveFix = fix?.IsLive(now) == true;
        var direction = fix?.Direction ?? qiblahCatalogDirection;
        var bearing = direction?.Degrees;
        var source = fix is not null
            ? liveFix ? T("Placering fra telefonen", "Device location")
                : T("Omtrentlig placering fra telefonen", "Approximate device location")
            : city is not null ? T($"{city.Name} · Omtrentlig placering", $"{city.Name} · Approximate location")
                : T("Intet sted valgt", "No location selected");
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
        if (liveFix && direction is { Status: QiblahBearingStatus.Valid } && bearing is not null)
        {
            guidance = LiveQiblahGuidance(fix!, bearing.Value, now);
        }
        else
        {
            StopQiblahSensor();
        }
        var weakField = liveFix && direction is { Status: QiblahBearingStatus.Valid } &&
            qiblahField?.Result?.Zone == MagneticZone.Weak;
        var position = QiblahDialPosition.From(bearing, guidance, qiblahReducedMotion);
        var instruction = QiblahInstruction(direction, guidance, fix, liveFix, findingLocation, weakField);
        var aligned = position.IsAligned;
        qiblahCompass.SetPosition(position);
        var mode = (position.IsLive, bearing is not null, weakField) switch
        {
            (true, _, true) => T("Live-kompas · Svagt magnetisk signal", "Live compass · Weak magnetic signal"),
            (true, _, false) => T("Live-kompas", "Live compass"),
            (false, true, true) => T("Nord opad · Svagt magnetisk signal", "North-up view · Weak magnetic signal"),
            (false, true, false) => T("Nord opad", "North-up view"),
            _ => null
        };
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

        var needsPrecisePermission = fix is { PrecisePermission: false };
        SetQiblahLabel(qiblahUseDevice, liveFix ? null : needsPrecisePermission
            ? T("Tillad præcis placering", "Allow precise location")
            : LocationPermissionBlocked ? T("Åbn appindstillinger", "Open app settings")
            : T("Start live-kompas", "Start live compass"));
        qiblahUseDevice.Enabled = !findingLocation;
    }

    private QiblahGuidance? LiveQiblahGuidance(QiblahDeviceFix fix, double bearing, DateTimeOffset now)
    {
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
        if (qiblahReading is not { } reading ||
            elapsed - reading.Timestamp is < 0 or > 1_000_000_000)
        {
            qiblahHeading.Reset();
            return null;
        }
        var expectedStrength = magneticField.TotalNanotesla / 1_000;
        var fieldMatches = reading.FieldMicrotesla is null ||
            Math.Abs(reading.FieldMicrotesla.Value - expectedStrength) <= Math.Max(12, expectedStrength / 3);
        var guidance = qiblahHeading.Update(bearing,
            QiblahBearing.TrueHeading(reading.MagneticHeading, magneticField.DeclinationDegrees),
            DateTimeOffset.UnixEpoch.AddTicks(reading.Timestamp / 100),
            DateTimeOffset.UnixEpoch.AddTicks(elapsed / 100),
            reading.IsFlat, reading.IsReliable && fieldMatches);
        return magneticField.Zone == MagneticZone.Weak && guidance.Status == QiblahHeadingStatus.Aligned
            ? guidance with { Status = QiblahHeadingStatus.Live, Cue = false }
            : guidance;
    }

    private string QiblahInstruction(QiblahDirection? direction, QiblahGuidance? guidance, QiblahDeviceFix? fix,
        bool liveFix, bool findingLocation, bool weakField)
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
                : direction is null ? T("Brug din placering, eller vælg en by.", "Use your location or choose a city.")
                : qiblahPositionListener is not null
                    ? T("Placeringen kunne ikke opdateres. Prøv igen udendørs.", "Location could not be refreshed. Try again outdoors.")
                    : T("Brug din placering til at få vejledning med kompasset.", "Use your location for live guidance."));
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
        return guidance?.Status switch
        {
            QiblahHeadingStatus.Tilted => T("Hold telefonen fladt", "Hold your phone flat"),
            QiblahHeadingStatus.Unreliable => T("Gå væk fra metal", "Move away from metal"),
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
