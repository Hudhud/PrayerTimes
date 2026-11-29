using Application.Calendars;
using CoreLocation;
using Foundation;

namespace SalahTimes.iOS;

internal enum LocationStatus { Idle, NeedsPermission, WaitingForPermission, Finding, Denied, Unavailable, NoCity, Approximate, Found }

internal sealed class DeviceLocation(PrayerAppState state, NSUserDefaults preferences) : CLLocationManagerDelegate
{
    private const string EnabledKey = "automatic-location";
    private CLLocationManager? request;
    private NSTimer? timeout;
    public event Action? Changed;
    public bool Enabled => preferences.BoolForKey(EnabledKey);
    public LocationStatus Status { get; private set; }
    public PrayerCity? Suggestion { get; private set; }

    public void UseMyLocation()
    {
        preferences.SetBool(true, EnabledKey);
        BeginRequest(allowPrompt: true);
    }

    public void RefreshOnActive()
    {
        if (Enabled)
        {
            BeginRequest(allowPrompt: false);
        }
    }

    public void StopAutomaticLocation()
    {
        preferences.SetBool(false, EnabledKey);
        Finish(LocationStatus.Idle);
    }

    public void Pause() => Finish(LocationStatus.Idle);

    private void BeginRequest(bool allowPrompt)
    {
        if (request is not null)
        {
            return;
        }
        Suggestion = null;
        var manager = new CLLocationManager { DesiredAccuracy = 100 };
        request = manager;
        manager.Delegate = this;
        if (manager.AuthorizationStatus == CLAuthorizationStatus.NotDetermined)
        {
            if (!allowPrompt)
            {
                Finish(LocationStatus.NeedsPermission);
                return;
            }
            SetStatus(LocationStatus.WaitingForPermission);
            manager.RequestWhenInUseAuthorization();
            return;
        }
        DidChangeAuthorization(manager);
    }

    public override void DidChangeAuthorization(CLLocationManager manager)
    {
        if (request != manager)
        {
            return;
        }
        switch (manager.AuthorizationStatus)
        {
            case CLAuthorizationStatus.AuthorizedWhenInUse:
            case CLAuthorizationStatus.AuthorizedAlways:
                if (Status != LocationStatus.Finding)
                {
                    SetStatus(LocationStatus.Finding);
                    timeout = NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(20), _ =>
                    {
                        if (request == manager)
                        {
                            Finish(LocationStatus.Unavailable);
                        }
                    });
                    manager.RequestLocation();
                }
                break;
            case CLAuthorizationStatus.Restricted:
            case CLAuthorizationStatus.Denied:
                Finish(LocationStatus.Denied);
                break;
        }
    }

    public override void LocationsUpdated(CLLocationManager manager, CLLocation[] locations)
    {
        if (request != manager || !Enabled)
        {
            return;
        }
        if (manager.AuthorizationStatus is not (CLAuthorizationStatus.AuthorizedWhenInUse or CLAuthorizationStatus.AuthorizedAlways))
        {
            Finish(LocationStatus.Denied);
            return;
        }
        var precise = manager.AccuracyAuthorization == CLAccuracyAuthorization.FullAccuracy;
        // Core Location orders fixes by time. An earlier city must never override a newer usable fix.
        foreach (var fix in locations.Reverse())
        {
            var quality = LocationFix.Classify(-fix.Timestamp.SecondsSinceNow, fix.HorizontalAccuracy, precise);
            if (quality == LocationFixQuality.Invalid)
            {
                continue;
            }

            var city = state.Places.FindNearestCity(fix.Coordinate.Latitude, fix.Coordinate.Longitude);
            if (city is null)
            {
                Finish(LocationStatus.NoCity);
            }
            else if (quality == LocationFixQuality.Approximate)
            {
                Finish(LocationStatus.Approximate, city);
            }
            else
            {
                state.SavePlace(city);
                Finish(LocationStatus.Found);
            }
            return;
        }
        Finish(LocationStatus.Unavailable);
    }

    public override void Failed(CLLocationManager manager, NSError error)
    {
        if (request == manager)
        {
            Finish(error.Code == (int)CLError.Denied ? LocationStatus.Denied : LocationStatus.Unavailable);
        }
    }

    public void ConfirmSuggestion(PrayerCity city)
    {
        if (Enabled && ReferenceEquals(city, Suggestion))
        {
            state.SavePlace(city);
            Finish(LocationStatus.Found);
        }
    }

    private void Finish(LocationStatus status, PrayerCity? suggestion = null)
    {
        var manager = request;
        request = null;
        timeout?.Invalidate();
        timeout?.Dispose();
        timeout = null;
        if (manager is not null)
        {
            manager.WeakDelegate = null;
            manager.StopUpdatingLocation();
            manager.Dispose();
        }
        Suggestion = suggestion;
        SetStatus(status);
    }

    private void SetStatus(LocationStatus status)
    {
        Status = status;
        Changed?.Invoke();
    }

    public string StatusText => Status switch
    {
        LocationStatus.WaitingForPermission => state.Text("Tillad placering for at finde en by i nærheden.", "Allow location access to find a nearby city."),
        LocationStatus.NeedsPermission => state.Text("Tryk på Brug min placering for at give adgang igen.", "Tap Use my location to allow access again."),
        LocationStatus.Finding => state.Text("Finder din placering…", "Finding your location…"),
        LocationStatus.Denied => state.Text("iOS blokerer placering. Du kan ændre tilladelsen i Indstillinger eller vælge en by manuelt.",
            "iOS is blocking location access. You can change access in Settings or choose a city manually."),
        LocationStatus.Unavailable => state.Text("Placeringen kunne ikke findes. Prøv igen, eller vælg en by manuelt.",
            "Your location could not be found. Try again or choose a city manually."),
        LocationStatus.NoCity => state.Text("Ingen byer fundet i nærheden. Vælg en by manuelt.", "No nearby city was found. Choose a city manually."),
        LocationStatus.Approximate => state.Text("Din placering er omtrentlig. Bekræft den foreslåede by, eller vælg en anden.",
            "Your location is approximate. Confirm the suggested city or choose another."),
        LocationStatus.Found => state.Text($"By fundet: {state.Place.Name}.", $"City found: {state.Place.Name}."),
        _ => Enabled ? state.Text("Byen opdateres, når du åbner appen.", "Your city updates when you open the app.")
            : state.Text("Du kan lade appen finde en by i nærheden, når du åbner den.", "You can let the app find a nearby city when you open it.")
    };
}
