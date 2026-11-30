using Android.Content;
using Android.Locations;
using Android.OS;
using Calculation;
using DeviceSettings = Android.Provider.Settings;
using PermissionNames = Android.Manifest.Permission;

namespace SalahTimes.AndroidApp;

public sealed partial class MainActivity
{
    private const int QiblahLocationPermissionRequest = 24;
    private const string QiblahUseDeviceKey = "qiblah-use-device";
    private const double CoarseLocationErrorMeters = 1_000;

    private bool qiblahPermissionPending;
    private bool qiblahResumed;
    private Java.Lang.Runnable? qiblahTick;
    private LocationManager? qiblahLocationManager;
    private PositionListener? qiblahPositionListener;
    private long qiblahLocationDeadline;
    private QiblahDeviceFix? qiblahFix;
    private string? qiblahLocationStatus;

    private sealed record QiblahDeviceFix(double Latitude, double Longitude, double Altitude, double Accuracy,
        bool PrecisePermission, long Timestamp, QiblahDirection Direction)
    {
        internal bool IsCurrent => SystemClock.ElapsedRealtimeNanos() - Timestamp
            is >= 0 and <= MaximumCachedFixAgeNanoseconds;

        internal bool IsLive(DateTimeOffset now) => PrecisePermission &&
            QiblahBearing.IsLiveFix(now - TimeSpan.FromTicks((SystemClock.ElapsedRealtimeNanos() - Timestamp) / 100),
                Accuracy, now);
    }

    private void RequestQiblahLocation()
    {
        using (var selection = preferences.Edit())
        {
            selection?.PutBoolean(QiblahUseDeviceKey, true)?.Apply();
        }
        qiblahLocationStatus = null;
        if (HasLocationPermission && (PreciseLocationAllowed || qiblahFix is null))
        {
            StopQiblahLocationUpdates();
            StartQiblahTracking();
            return;
        }

        if (LocationPermissionBlocked || HasLocationPermission)
        {
            qiblahLocationStatus = T("Tillad præcis placering i appindstillingerne.",
                "Allow precise location in app settings.");
            using var intent = new Intent(DeviceSettings.ActionApplicationDetailsSettings,
                global::Android.Net.Uri.FromParts("package", PackageName, null));
            StartActivity(intent);
            return;
        }

        using var edit = preferences.Edit();
        if (!LocationPermissionAsked && !HasSelectedPlace &&
            !preferences.GetBoolean(PrayerLocationReceiver.BackgroundLocationKey, false))
        {
            edit?.PutBoolean(PrayerLocationReceiver.QiblahOnlyPermissionKey, true);
        }
        edit?.PutBoolean(LocationPermissionAskedKey, true)?.Apply();
        qiblahPermissionPending = true;
        UpdateQiblahView();
        RequestPermissions([PermissionNames.AccessFineLocation, PermissionNames.AccessCoarseLocation],
            QiblahLocationPermissionRequest);
    }

    private void CompleteQiblahLocationPermission()
    {
        qiblahPermissionPending = false;
        if (!HasLocationPermission)
        {
            qiblahLocationStatus = T("Placering blev ikke tilladt. Du kan vælge en by.",
                "Location access was denied. You can choose a city.");
        }
        StartQiblahTracking();
    }

    private void StartQiblahTracking()
    {
        if (!qiblahResumed || screen != Screen.Qiblah)
        {
            return;
        }
        if (preferences.GetBoolean(QiblahUseDeviceKey, false) && HasLocationPermission && qiblahPositionListener is null)
        {
            FindQiblahLocation();
        }
        if (qiblahPositionListener is not null && qiblahTick is null)
        {
            qiblahTick = new Java.Lang.Runnable(CheckQiblahReadings);
            handler.PostDelayed(qiblahTick, 250);
        }
        UpdateQiblahView();
    }

    private void CheckQiblahReadings()
    {
        if (qiblahTick is { } tick)
        {
            UpdateQiblahView();
            handler.PostDelayed(tick, 250);
        }
    }

    private void StopQiblahTracking()
    {
        if (qiblahTick is { } tick)
        {
            handler.RemoveCallbacks(tick);
            qiblahTick = null;
        }
        StopQiblahLocationUpdates();
        StopQiblahSensor();
        qiblahSensorUnavailable = false;
        qiblahField = null;
    }

    private void FindQiblahLocation()
    {
        qiblahLocationStatus = null;
        if (GetSystemService(LocationService) is not LocationManager manager)
        {
            ShowQiblahLocationUnavailable();
            return;
        }

        try
        {
            var providers = EnabledLocationProviders(manager);
            if (providers.Count == 0)
            {
                qiblahLocationStatus = T("Slå placering til på telefonen, eller vælg en by.",
                    "Turn on location on your phone or choose a city.");
                return;
            }

            var listener = new PositionListener(ReceiveQiblahFix);
            qiblahPositionListener = listener;
            qiblahLocationManager = manager;
            qiblahLocationDeadline = SystemClock.ElapsedRealtime() + LocationTimeoutMilliseconds;
            foreach (var provider in providers)
            {
                manager.RequestLocationUpdates(provider, 1_000L, 0f, listener, Looper.MainLooper);
                using var cached = manager.GetLastKnownLocation(provider);
                if (cached is not null)
                {
                    ReceiveQiblahFix(listener, cached);
                }
            }
        }
        catch (Java.Lang.SecurityException)
        {
            StopQiblahLocationUpdates();
            ShowQiblahLocationUnavailable();
        }
    }

    private void ShowQiblahLocationUnavailable() =>
        qiblahLocationStatus = T("Placering er ikke tilgængelig. Du kan vælge en by.",
            "Location is unavailable. You can choose a city.");

    private void ReceiveQiblahFix(PositionListener listener, Location location)
    {
        var age = SystemClock.ElapsedRealtimeNanos() - location.ElapsedRealtimeNanos;
        var accuracy = (double)PrayerLocationReceiver.AccuracyInMetres(location);
        if (listener != qiblahPositionListener || age is < 0 or > MaximumCachedFixAgeNanoseconds ||
            !double.IsFinite(accuracy))
        {
            return;
        }

        var precise = PreciseLocationAllowed;
        if (!precise)
        {
            accuracy = Math.Max(accuracy, CoarseLocationErrorMeters);
        }
        var now = DateTimeOffset.UtcNow;
        if (qiblahFix is { IsCurrent: true } previous &&
            (location.ElapsedRealtimeNanos < previous.Timestamp ||
             (previous.IsLive(now) &&
              !QiblahBearing.IsLiveFix(now - TimeSpan.FromTicks(age / 100), accuracy, now))))
        {
            return;
        }

        var direction = QiblahBearing.Calculate(location.Latitude, location.Longitude, accuracy);
        if (direction.Status == QiblahBearingStatus.Invalid)
        {
            return;
        }
        var altitude = location.HasAltitude && double.IsFinite(location.Altitude) ? location.Altitude : 0;
        qiblahFix = new QiblahDeviceFix(location.Latitude, location.Longitude, altitude, accuracy, precise,
            location.ElapsedRealtimeNanos, direction);
        qiblahLocationStatus = null;
        UpdateQiblahView();
    }

    private void StopQiblahLocationUpdates()
    {
        if (qiblahPositionListener is { } listener)
        {
            qiblahPositionListener = null;
            qiblahLocationManager?.RemoveUpdates(listener);
            qiblahLocationManager = null;
        }
        qiblahFix = null;
        qiblahLocationDeadline = 0;
    }
}
