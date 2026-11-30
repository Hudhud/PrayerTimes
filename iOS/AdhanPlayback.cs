using AVFoundation;
using Foundation;
using UIKit;

namespace SalahTimes.iOS;

internal enum AdhanClip
{
    Preview,
    Full
}

internal sealed class AdhanPlayback
{
    private const string AlertResource = "adhan-alert";
    private const string AlertExtension = "wav";
    public const string AlertFileName = AlertResource + "." + AlertExtension;
    private readonly NSUrl? previewUrl = NSBundle.MainBundle.GetUrlForResource(AlertResource, AlertExtension);
    private readonly NSUrl? fullUrl = NSBundle.MainBundle.GetUrlForResource("adhan-full", "m4a");
    private AVAudioPlayer? player;
    private AdhanClip playingClip;
    private NSObject? interruptions;
    private NSObject? routeChanges;

    public bool Available => previewUrl is not null && fullUrl is not null;
    public event Action? Changed;

    public bool IsPlaying(AdhanClip clip) => player is not null && playingClip == clip;

    public bool Play(AdhanClip clip)
    {
        Stop();
        var url = clip == AdhanClip.Preview ? previewUrl : fullUrl;
        if (url is null || AVAudioPlayer.FromUrl(url, out _) is not { } newPlayer)
        {
            return false;
        }

        var session = AVAudioSession.SharedInstance();
        // Explicit playback mixes with other media. Scheduled alerts use iOS notification settings.
        if (!session.SetCategory(AVAudioSessionCategory.Playback, AVAudioSessionCategoryOptions.MixWithOthers, out _) ||
            !session.SetActive(true, out _))
        {
            newPlayer.Dispose();
            return false;
        }

        player = newPlayer;
        playingClip = clip;
        newPlayer.FinishedPlaying += (_, _) => StopOnMainThread(newPlayer);
        newPlayer.DecoderError += (_, _) => StopOnMainThread(newPlayer);
        interruptions = AVAudioSession.Notifications.ObserveInterruption((_, args) =>
        {
            if (args.InterruptionType == AVAudioSessionInterruptionType.Began)
            {
                StopOnMainThread(newPlayer);
            }
        });
        routeChanges = AVAudioSession.Notifications.ObserveRouteChange((_, args) =>
        {
            if (args.Reason == AVAudioSessionRouteChangeReason.OldDeviceUnavailable)
            {
                StopOnMainThread(newPlayer);
            }
        });

        if (!newPlayer.Play())
        {
            Stop();
            return false;
        }
        Changed?.Invoke();
        return true;
    }

    public void Stop(AdhanClip clip)
    {
        if (IsPlaying(clip))
        {
            Stop();
        }
    }

    public void Stop()
    {
        if (player is not { } oldPlayer)
        {
            return;
        }
        player = null;
        RemoveObserver(interruptions);
        RemoveObserver(routeChanges);
        interruptions = null;
        routeChanges = null;
        oldPlayer.Stop();
        oldPlayer.Dispose();
        AVAudioSession.SharedInstance().SetActive(false, out _);
        Changed?.Invoke();
    }

    private void StopOnMainThread(AVAudioPlayer expectedPlayer) =>
        UIApplication.SharedApplication.BeginInvokeOnMainThread(() =>
        {
            if (ReferenceEquals(player, expectedPlayer))
            {
                Stop();
            }
        });

    private static void RemoveObserver(NSObject? observer)
    {
        if (observer is not null)
        {
            NSNotificationCenter.DefaultCenter.RemoveObserver(observer);
            observer.Dispose();
        }
    }
}
