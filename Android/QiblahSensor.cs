using Android.Hardware;
using Android.Views;
using Calculation;
using SensorAxis = Android.Hardware.Axis;

namespace SalahTimes.AndroidApp;

internal readonly record struct QiblahSensorReading(
    double MagneticHeading, bool IsFlat, bool IsReliable, double? FieldMicrotesla, long Timestamp);

internal sealed class QiblahSensor(
    SensorManager manager, Func<SurfaceOrientation> displayRotation, Action<QiblahSensorReading> receive)
    : Java.Lang.Object, ISensorEventListener
{
    private const long MaximumPairAge = 1_000_000_000;
    private const double DegreesPerRadian = 180 / Math.PI;
    private readonly float[] matrix = new float[9];
    private readonly float[] remapped = new float[9];
    private readonly float[] orientation = new float[3];
    private readonly float[] quaternion = new float[4];
    private readonly float[] gravity = new float[3];
    private readonly float[] magnetic = new float[3];
    private bool usingRotationVector;
    private long gravityTime;
    private long magneticTime;
    private SensorStatus magneticStatus;
    private double? previousHeading;
    private long previousHeadingTime;
    private int consistentSamples;

    internal bool Start()
    {
        usingRotationVector = Register(SensorType.RotationVector);
        if (usingRotationVector)
        {
            // Pair the primary heading with field strength when the hardware reports it.
            Register(SensorType.MagneticField);
            return true;
        }

        if ((Register(SensorType.Gravity) || Register(SensorType.Accelerometer)) &&
            Register(SensorType.MagneticField))
        {
            return true;
        }

        Stop();
        return false;
    }

    internal void Stop() => manager.UnregisterListener(this);

    private bool Register(SensorType type) =>
        manager.GetDefaultSensor(type) is { } sensor && manager.RegisterListener(this, sensor, SensorDelay.Ui);

    public void OnAccuracyChanged(Sensor? sensor, SensorStatus accuracy)
    {
        if (sensor?.Type == SensorType.MagneticField)
        {
            magneticStatus = accuracy;
        }
    }

    public void OnSensorChanged(SensorEvent? sample)
    {
        if (sample?.Values is not { Count: >= 3 } values || sample.Sensor is not { } sensor)
        {
            return;
        }

        if (sensor.Type == SensorType.RotationVector)
        {
            for (var i = 0; i < 3; i++)
            {
                quaternion[i] = values[i];
            }
            quaternion[3] = values.Count > 3 ? values[3] : MathF.Sqrt(Math.Max(0,
                1 - quaternion[0] * quaternion[0] - quaternion[1] * quaternion[1] - quaternion[2] * quaternion[2]));
            SensorManager.GetRotationMatrixFromVector(matrix, quaternion);
            var angularAccuracy = values.Count >= 5 && float.IsFinite(values[4]) && values[4] >= 0
                ? (double?)values[4] * DegreesPerRadian : null;
            Publish(sample.Timestamp, sample.Accuracy, angularAccuracy);
            return;
        }

        if (sensor.Type == SensorType.MagneticField)
        {
            if (sample.Timestamp <= magneticTime)
            {
                return;
            }
            for (var i = 0; i < magnetic.Length; i++)
            {
                magnetic[i] = values[i];
            }
            magneticTime = sample.Timestamp;
            magneticStatus = sample.Accuracy;
            if (usingRotationVector)
            {
                return;
            }
        }
        else
        {
            if (sample.Timestamp <= gravityTime)
            {
                return;
            }
            var filter = sensor.Type == SensorType.Accelerometer && gravityTime != 0 ? 0.85f : 0;
            for (var i = 0; i < gravity.Length; i++)
            {
                gravity[i] = filter * gravity[i] + (1 - filter) * values[i];
            }
            gravityTime = sample.Timestamp;
        }

        if (gravityTime == 0 || magneticTime == 0 || Math.Abs(gravityTime - magneticTime) > MaximumPairAge)
        {
            return;
        }
        // The newest component cannot make a pair fresher than its oldest input.
        var pairTime = Math.Min(gravityTime, magneticTime);
        if (SensorManager.GetRotationMatrix(matrix, null, gravity, magnetic))
        {
            Publish(pairTime, magneticStatus, angularAccuracy: null);
        }
        else
        {
            receive(new QiblahSensorReading(0, true, false, null, pairTime));
        }
    }

    private void Publish(long timestamp, SensorStatus status, double? angularAccuracy)
    {
        var (x, y) = displayRotation() switch
        {
            SurfaceOrientation.Rotation90 => (SensorAxis.Y, SensorAxis.MinusX),
            SurfaceOrientation.Rotation180 => (SensorAxis.MinusX, SensorAxis.MinusY),
            SurfaceOrientation.Rotation270 => (SensorAxis.MinusY, SensorAxis.X),
            _ => (SensorAxis.X, SensorAxis.Y)
        };
        if (!SensorManager.RemapCoordinateSystem(matrix, x, y, remapped))
        {
            return;
        }

        SensorManager.GetOrientation(remapped, orientation);
        var heading = orientation[0] * DegreesPerRadian;
        var flat = remapped[8] >= Math.Cos(Math.PI / 6);
        if (timestamp > previousHeadingTime)
        {
            var stable = previousHeading is { } previous &&
                timestamp - previousHeadingTime <= MaximumPairAge &&
                Math.Abs(QiblahBearing.SignedTurn(previous, heading)) <= 20;
            consistentSamples = stable ? Math.Min(3, consistentSamples + 1) : 0;
            previousHeading = heading;
            previousHeadingTime = timestamp;
        }
        var reliable = double.IsFinite(heading) && (angularAccuracy is { } degrees
            ? degrees <= 15
            : (status is SensorStatus.AccuracyMedium or SensorStatus.AccuracyHigh) && consistentSamples >= 2);
        var strength = magneticTime != 0 && Math.Abs(timestamp - magneticTime) <= MaximumPairAge
            ? (double?)Math.Sqrt(magnetic[0] * magnetic[0] + magnetic[1] * magnetic[1] + magnetic[2] * magnetic[2])
            : null;
        receive(new QiblahSensorReading(heading, flat, reliable, strength, timestamp));
    }
}
