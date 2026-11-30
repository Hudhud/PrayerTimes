using Calculation;
using CoreLocation;
using CoreMotion;
using Foundation;
using UIKit;

namespace SalahTimes.iOS;

internal enum QiblahLocationStatus { Idle, WaitingForPermission, Finding, Available, Denied, Unavailable }

internal sealed record QiblahDeviceFix(QiblahDirection Direction, DateTimeOffset Timestamp, bool PrecisePermission,
    bool CanGuide, MagneticField? Field);

internal sealed class QiblahSensors : CLLocationManagerDelegate
{
    private CLLocationManager? location;
    private CMMotionManager? motion;
    private NSTimer? timer;
    private DateTimeOffset findingSince;
    private bool takingLocations;
    private bool takingHeading;

    public event Action? Changed;
    public QiblahLocationStatus Status { get; private set; }
    public QiblahDeviceFix? Fix { get; private set; }
    public QiblahHeadingSample? Heading { get; private set; }
    public bool HasCompass => CLLocationManager.HeadingAvailable;
    public bool HasMotion => motion?.DeviceMotionAvailable == true;
    public QiblahLevel? Level
    {
        get
        {
            if (motion?.DeviceMotion is not { } reading ||
                NSProcessInfo.ProcessInfo.SystemUptime - reading.Timestamp is not (>= 0 and <= 1))
            {
                return null;
            }
            // The iPhone app uses portrait orientation. Core Motion gravity points down.
            var gravity = reading.Gravity;
            return QiblahLevel.FromUpVector(-gravity.X, -gravity.Y, -gravity.Z);
        }
    }

    public void Start(UIInterfaceOrientation orientation, bool allowPrompt)
    {
        Stop();
        var manager = new CLLocationManager
        {
            DesiredAccuracy = CLLocation.AccuracyNearestTenMeters,
            DistanceFilter = -1,
            HeadingFilter = -1,
            PausesLocationUpdatesAutomatically = false
        };
        location = manager;
        SetOrientation(orientation);
        manager.Delegate = this;
        if (manager.AuthorizationStatus == CLAuthorizationStatus.NotDetermined)
        {
            if (allowPrompt)
            {
                Status = QiblahLocationStatus.WaitingForPermission;
                manager.RequestWhenInUseAuthorization();
            }
            else
            {
                Stop();
            }
            Changed?.Invoke();
            return;
        }
        DidChangeAuthorization(manager);
    }

    public void Stop()
    {
        StopHeading();
        timer?.Invalidate();
        timer?.Dispose();
        timer = null;
        if (location is { } manager)
        {
            location = null;
            manager.WeakDelegate = null;
            if (takingLocations)
            {
                manager.StopUpdatingLocation();
            }
            manager.Dispose();
        }
        takingLocations = false;
        Fix = null;
        Status = QiblahLocationStatus.Idle;
    }

    public void SetOrientation(UIInterfaceOrientation orientation)
    {
        if (location is not { } manager)
        {
            return;
        }
        // Interface landscape names are reversed relative to the physical device orientation.
        var headingOrientation = orientation switch
        {
            UIInterfaceOrientation.LandscapeLeft => CLDeviceOrientation.LandscapeRight,
            UIInterfaceOrientation.LandscapeRight => CLDeviceOrientation.LandscapeLeft,
            UIInterfaceOrientation.PortraitUpsideDown => CLDeviceOrientation.PortraitUpsideDown,
            _ => CLDeviceOrientation.Portrait
        };
        if (manager.HeadingOrientation != headingOrientation)
        {
            Heading = null;
            manager.HeadingOrientation = headingOrientation;
        }
    }

    public override void DidChangeAuthorization(CLLocationManager manager)
    {
        if (location != manager)
        {
            return;
        }
        switch (manager.AuthorizationStatus)
        {
            case CLAuthorizationStatus.AuthorizedAlways:
            case CLAuthorizationStatus.AuthorizedWhenInUse:
                if (!takingLocations)
                {
                    takingLocations = true;
                    findingSince = DateTimeOffset.UtcNow;
                    Status = QiblahLocationStatus.Finding;
                    timer = NSTimer.CreateRepeatingTimer(TimeSpan.FromSeconds(0.2), _ => Tick());
                    NSRunLoop.Main.AddTimer(timer, NSRunLoopMode.Common);
                    manager.StartUpdatingLocation();
                }
                else if (Fix?.PrecisePermission == true && manager.AccuracyAuthorization != CLAccuracyAuthorization.FullAccuracy)
                {
                    Fix = null;
                    Status = QiblahLocationStatus.Finding;
                    findingSince = DateTimeOffset.UtcNow;
                    StopHeading();
                }
                Changed?.Invoke();
                break;
            case CLAuthorizationStatus.Denied:
            case CLAuthorizationStatus.Restricted:
                DenyLocation();
                break;
        }
    }

    public override void LocationsUpdated(CLLocationManager manager, CLLocation[] locations)
    {
        if (location != manager || !takingLocations)
        {
            return;
        }
        var now = DateTimeOffset.UtcNow;
        var precisePermission = manager.AccuracyAuthorization == CLAccuracyAuthorization.FullAccuracy;
        foreach (var fix in locations.Reverse())
        {
            var timestamp = ToDateTimeOffset(fix.Timestamp);
            if (LocationFix.Classify((now - timestamp).TotalSeconds, fix.HorizontalAccuracy, precisePermission)
                == LocationFixQuality.Invalid)
            {
                continue;
            }
            if (Fix is { } current && timestamp <= current.Timestamp)
            {
                return;
            }
            var direction = QiblahBearing.Calculate(fix.Coordinate.Latitude, fix.Coordinate.Longitude, fix.HorizontalAccuracy);
            if (direction.Status == QiblahBearingStatus.Invalid)
            {
                continue;
            }
            var canGuide = precisePermission && QiblahBearing.IsLiveFix(timestamp, fix.HorizontalAccuracy, now);
            var needsHeading = canGuide && direction.Status == QiblahBearingStatus.Valid;
            var field = needsHeading ? Wmm2025.Evaluate(fix.Coordinate.Latitude, fix.Coordinate.Longitude,
                fix.VerticalAccuracy >= 0 ? fix.Altitude : 0, timestamp) : null;
            Fix = new QiblahDeviceFix(direction, timestamp, precisePermission, canGuide, field);
            Status = QiblahLocationStatus.Available;
            if (needsHeading)
            {
                StartHeading(manager);
            }
            else
            {
                StopHeading();
            }
            Changed?.Invoke();
            return;
        }
    }

    public override void UpdatedHeading(CLLocationManager manager, CLHeading newHeading)
    {
        if (location != manager || !takingHeading)
        {
            return;
        }
        var fieldMicrotesla = double.Hypot(double.Hypot(newHeading.X, newHeading.Y), newHeading.Z);
        Heading = QiblahHeadingSample.From(newHeading.TrueHeading, newHeading.MagneticHeading,
            newHeading.HeadingAccuracy, ToDateTimeOffset(newHeading.Timestamp), Fix?.Field, fieldMicrotesla);
        Changed?.Invoke();
    }

    public override bool ShouldDisplayHeadingCalibration(CLLocationManager manager) => location == manager && takingHeading;

    public override void Failed(CLLocationManager manager, NSError error)
    {
        if (location == manager && error.Code == (int)CLError.Denied)
        {
            DenyLocation();
        }
        // LocationUnknown is transient. The timeout surfaces the retry and the listener can still recover.
    }

    private void Tick()
    {
        var now = DateTimeOffset.UtcNow;
        if (Fix is { } fix && (now - fix.Timestamp).TotalSeconds is not (>= 0 and <= 60))
        {
            Fix = null;
            StopHeading();
            findingSince = now;
        }
        if (Fix is null)
        {
            Status = now - findingSince >= TimeSpan.FromSeconds(20) ? QiblahLocationStatus.Unavailable : QiblahLocationStatus.Finding;
        }
        Changed?.Invoke();
    }

    private void StartHeading(CLLocationManager manager)
    {
        if (takingHeading || !HasCompass)
        {
            return;
        }
        takingHeading = true;
        motion = new CMMotionManager { DeviceMotionUpdateInterval = 0.1 };
        if (motion.DeviceMotionAvailable)
        {
            motion.StartDeviceMotionUpdates();
        }
        manager.StartUpdatingHeading();
    }

    private void StopHeading()
    {
        if (takingHeading && location is { } manager)
        {
            takingHeading = false;
            manager.StopUpdatingHeading();
            manager.DismissHeadingCalibrationDisplay();
        }
        Heading = null;
        if (motion is { } motionManager)
        {
            motionManager.StopDeviceMotionUpdates();
            motionManager.Dispose();
            motion = null;
        }
    }

    private void DenyLocation()
    {
        Stop();
        Status = QiblahLocationStatus.Denied;
        Changed?.Invoke();
    }

    private static DateTimeOffset ToDateTimeOffset(NSDate timestamp) =>
        DateTimeOffset.UnixEpoch.AddSeconds(timestamp.SecondsSince1970);
}
