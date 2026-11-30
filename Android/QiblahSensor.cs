using Android.Hardware;
using Android.OS;
using Android.Views;
using Calculation;
using SensorAxis = Android.Hardware.Axis;

namespace SalahTimes.AndroidApp;

internal sealed class QiblahSensor(
    SensorManager manager, Func<SurfaceOrientation> displayRotation, Action<QiblahSensorReading> receive)
    : Java.Lang.Object, ISensorEventListener
{
    private const double DegreesPerRadian = 180 / Math.PI;
    private readonly float[] matrix = new float[9];
    private readonly float[] remapped = new float[9];
    private readonly float[] orientation = new float[3];
    private readonly float[] quaternion = new float[4];
    private readonly float[] gravity = new float[3];
    private readonly float[] magnetic = new float[3];
    private QiblahSensorReading? rotationReading;
    private QiblahSensorReading? magneticReading;
    private QiblahSensorReading? lastPublished;
    private long gravityTime;
    private long magneticTime;
    private SensorStatus magneticStatus;
    private double? previousHeading;
    private long previousHeadingTime;
    private int consistentSamples;

    internal bool Start()
    {
        var hasRotationVector = Register(SensorType.RotationVector);
        // Keep the calibrated fallback available if the fused heading loses accuracy.
        var hasMagneticHeading = Register(SensorType.MagneticField) &&
            (Register(SensorType.Gravity) || Register(SensorType.Accelerometer));
        if (hasRotationVector || hasMagneticHeading)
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
            // Android can report a generic high event status for this sensor. Heading accuracy is in values[4].
            var reliable = values.Count >= 5 && values[4] >= 0 && values[4] * DegreesPerRadian <= 15;
            rotationReading = ReadMatrix(sample.Timestamp, reliable, fromRotationVector: true);
            Publish();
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

        if (gravityTime == 0 || magneticTime == 0 || Math.Abs(gravityTime - magneticTime) > QiblahSensorReading.MaximumAge)
        {
            magneticReading = null;
            Publish();
            return;
        }
        // The newest component cannot make a pair fresher than its oldest input.
        var pairTime = Math.Min(gravityTime, magneticTime);
        magneticReading = SensorManager.GetRotationMatrix(matrix, null, gravity, magnetic)
            ? ReadMatrix(pairTime, magneticStatus is SensorStatus.AccuracyMedium or SensorStatus.AccuracyHigh,
                fromRotationVector: false)
            : new QiblahSensorReading(0, ReadGravityLevel(), false, null, pairTime, FromRotationVector: false);
        Publish();
    }

    private QiblahLevel? ReadGravityLevel()
    {
        // Match the display axes used by RemapCoordinateSystem when a heading matrix is unavailable.
        var (right, top) = displayRotation() switch
        {
            SurfaceOrientation.Rotation90 => (-gravity[1], gravity[0]),
            SurfaceOrientation.Rotation180 => (-gravity[0], -gravity[1]),
            SurfaceOrientation.Rotation270 => (gravity[1], -gravity[0]),
            _ => (gravity[0], gravity[1])
        };
        return QiblahLevel.FromUpVector(right, top, gravity[2]);
    }

    private QiblahSensorReading? ReadMatrix(long timestamp, bool reliable, bool fromRotationVector)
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
            return null;
        }

        SensorManager.GetOrientation(remapped, orientation);
        var heading = orientation[0] * DegreesPerRadian;
        var level = QiblahLevel.FromUpVector(remapped[6], remapped[7], remapped[8]);
        if (!fromRotationVector)
        {
            if (timestamp > previousHeadingTime)
            {
                var stable = previousHeading is { } previous &&
                    timestamp - previousHeadingTime <= QiblahSensorReading.MaximumAge &&
                    Math.Abs(QiblahBearing.SignedTurn(previous, heading)) <= 20;
                consistentSamples = stable ? Math.Min(3, consistentSamples + 1) : 0;
                previousHeading = heading;
                previousHeadingTime = timestamp;
            }
            reliable &= consistentSamples >= 2;
        }
        return new QiblahSensorReading(heading, level, reliable && double.IsFinite(heading), null, timestamp, fromRotationVector);
    }

    private void Publish()
    {
        var timestamp = SystemClock.ElapsedRealtimeNanos();
        if (QiblahSensorReading.Select(rotationReading, magneticReading, timestamp) is not { } reading)
        {
            return;
        }

        var strength = magneticTime != 0 && timestamp - magneticTime is >= 0 and <= QiblahSensorReading.MaximumAge
            ? (double?)Math.Sqrt(magnetic[0] * magnetic[0] + magnetic[1] * magnetic[1] + magnetic[2] * magnetic[2])
            : null;
        reading = reading with { FieldMicrotesla = strength };
        if (lastPublished != reading)
        {
            lastPublished = reading;
            receive(reading);
        }
    }
}
