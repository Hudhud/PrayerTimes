namespace Calculation;

public enum QiblahHeadingStatus { Unreliable, Tilted, Live, Aligned }
public readonly record struct QiblahGuidance(QiblahHeadingStatus Status, double TurnDegrees, bool Cue);

public sealed class QiblahHeading
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Dwell = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan CueCooldown = TimeSpan.FromSeconds(5);
    private DateTimeOffset? previousSample;
    private DateTimeOffset? steadySince;
    private DateTimeOffset? lastCue;
    private double steadyTurn;
    private double displayedHeading;
    private double previousTurn;
    private bool aligned;

    public static bool IsCurrent(DateTimeOffset sampleTime, DateTimeOffset now) =>
        sampleTime <= now && now - sampleTime <= MaxAge;

    public QiblahGuidance Update(double targetDegrees, double trueHeading, DateTimeOffset sampleTime, DateTimeOffset now,
        bool isFlat, bool isReliable)
    {
        if (!isFlat || !isReliable || !(trueHeading is >= 0 and <= 360) || !(targetDegrees is >= 0 and <= 360)
            || !IsCurrent(sampleTime, now) || sampleTime < previousSample)
        {
            Reset();
            return new(isFlat ? QiblahHeadingStatus.Unreliable : QiblahHeadingStatus.Tilted, 0, false);
        }

        if (previousSample is null || sampleTime - previousSample > MaxAge)
        {
            Reset();
            displayedHeading = trueHeading;
        }
        else
        {
            // A time-based circular filter gives the same response across different sensor rates.
            var elapsed = (sampleTime - previousSample.Value).TotalSeconds;
            var weight = 1 - Math.Exp(-elapsed / 0.15);
            displayedHeading += weight * QiblahBearing.SignedTurn(displayedHeading, trueHeading);
            displayedHeading = QiblahBearing.Normalize(displayedHeading);
        }
        previousSample = sampleTime;

        var rawTurn = QiblahBearing.SignedTurn(trueHeading, targetDegrees);
        var cue = false;
        // A rapid swing across both sides of north can stay inside the exit band
        // on every sample, even though the compass is no longer steady.
        if (aligned && (Math.Abs(rawTurn) > 8 || Math.Abs(QiblahBearing.SignedTurn(previousTurn, rawTurn)) > 8))
            aligned = false;
        previousTurn = rawTurn;
        if (!aligned)
        {
            if (Math.Abs(rawTurn) > 5)
                steadySince = null;
            else if (steadySince is null || Math.Abs(QiblahBearing.SignedTurn(steadyTurn, rawTurn)) > 5)
            {
                steadySince = sampleTime;
                steadyTurn = rawTurn;
            }
            else if (sampleTime - steadySince >= Dwell)
            {
                aligned = true;
                steadySince = null;
                cue = lastCue is null || now - lastCue >= CueCooldown;
                if (cue) lastCue = now;
            }
        }

        return new(aligned ? QiblahHeadingStatus.Aligned : QiblahHeadingStatus.Live,
            QiblahBearing.SignedTurn(displayedHeading, targetDegrees), cue);
    }

    public void Reset()
    {
        previousSample = null;
        steadySince = null;
        aligned = false;
    }
}
