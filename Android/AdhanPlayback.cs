using Android.Content;
using Android.Media;
using Android.OS;
using Android.Widget;

namespace SalahTimes.AndroidApp;

public sealed partial class MainActivity
{
    private bool adhanPlaybackOffered;
    private AdhanPlayback? adhanPlayback;
    private Button? adhanControl;
    private string? adhanPlayTitle;

    private bool ReadAdhanNotification(Intent? intent)
    {
        if (intent?.Action != PrayerNotificationReceiver.OpenAdhanAction)
        {
            return false;
        }

        intent.SetAction(null);
        adhanPlaybackOffered = true;
        return true;
    }

    private Button AdhanPlaybackButton(bool full)
    {
        adhanPlayTitle = full ? T("Afspil hele adhan", "Play full Adhan") : T("Lyt til lyden", "Preview sound");
        adhanControl = ActionButton(adhanPlayTitle, () => ToggleAdhanPlayback(full));
        UpdateAdhanPlaybackButton();
        return adhanControl;
    }

    private void ToggleAdhanPlayback(bool full)
    {
        if (adhanPlayback is not null)
        {
            StopAdhanPlayback();
            return;
        }

        var playback = new AdhanPlayback(this, handler, OnAdhanPlaybackEnded);
        adhanPlayback = playback;
        if (playback.Prepare(full))
        {
            UpdateAdhanPlaybackButton();
        }
        else
        {
            OnAdhanPlaybackEnded(playback, failed: true);
        }
    }

    private void OnAdhanPlaybackEnded(AdhanPlayback playback, bool failed)
    {
        if (adhanPlayback != playback)
        {
            return;
        }

        StopAdhanPlayback();
        if (failed)
        {
            Toast.MakeText(this, T("Adhan kunne ikke afspilles.", "Adhan could not be played."), ToastLength.Short)?.Show();
        }
    }

    private void StopAdhanPlayback()
    {
        var playing = adhanPlayback;
        adhanPlayback = null;
        playing?.Release();
        UpdateAdhanPlaybackButton();
    }

    private void UpdateAdhanPlaybackButton()
    {
        if (adhanControl is { } control)
        {
            control.Text = adhanPlayback is null ? adhanPlayTitle : T("Stop afspilning", "Stop playback");
        }
    }
}

internal sealed class AdhanPlayback(Context context, Handler handler, Action<AdhanPlayback, bool> ended)
    : Java.Lang.Object, AudioManager.IOnAudioFocusChangeListener
{
    private readonly AudioManager? audio = context.GetSystemService(Context.AudioService) as AudioManager;
    private AudioFocusRequestClass? focus;
    private MediaPlayer? player;
    private BroadcastReceiver? noisyAudio;
    private bool hasFocus;

    internal bool Prepare(bool full)
    {
        if (audio is null)
        {
            return false;
        }

        try
        {
            using var attributesBuilder = new AudioAttributes.Builder();
            attributesBuilder.SetUsage(AudioUsageKind.Media);
            attributesBuilder.SetContentType(AudioContentType.Speech);
            using var attributes = attributesBuilder.Build()!;
            using var focusBuilder = new AudioFocusRequestClass.Builder(full ? AudioFocus.Gain : AudioFocus.GainTransient);
            focus = focusBuilder.SetAudioAttributes(attributes).SetWillPauseWhenDucked(true)
                .SetOnAudioFocusChangeListener(this, handler).Build();

            var asset = full ? AdhanSoundProvider.FullRecording : AdhanSoundProvider.ShortRecording;
            using var recording = context.Assets!.OpenFd(asset);
            var media = player = new MediaPlayer();
            media.SetAudioAttributes(attributes);
            media.SetDataSource(recording!);
            media.Prepared += (_, _) => Start();
            media.Completion += (_, _) => ended(this, false);
            media.Error += (_, args) =>
            {
                args.Handled = true;
                ended(this, true);
            };
            media.PrepareAsync();
            return true;
        }
        catch (Exception error) when (error is Java.IO.IOException or Java.Lang.RuntimeException)
        {
            return false;
        }
    }

    private void Start()
    {
        if (player is not { } media || audio is null || focus is null)
        {
            return;
        }

        try
        {
            hasFocus = audio.RequestAudioFocus(focus) == AudioFocusRequest.Granted;
            if (!hasFocus)
            {
                ended(this, true);
                return;
            }

            var receiver = new NoisyAudioReceiver(() => ended(this, false));
            using var filter = new IntentFilter(AudioManager.ActionAudioBecomingNoisy);
            if (OperatingSystem.IsAndroidVersionAtLeast(33))
            {
                context.RegisterReceiver(receiver, filter, ReceiverFlags.NotExported);
            }
            else
            {
                context.RegisterReceiver(receiver, filter);
            }
            noisyAudio = receiver;
            media.Start();
        }
        catch (Java.Lang.RuntimeException)
        {
            ended(this, true);
        }
    }

    public void OnAudioFocusChange(AudioFocus focusChange)
    {
        if (focusChange is AudioFocus.Loss or AudioFocus.LossTransient or AudioFocus.LossTransientCanDuck)
        {
            ended(this, false);
        }
    }

    internal void Release()
    {
        if (noisyAudio is { } receiver)
        {
            noisyAudio = null;
            context.UnregisterReceiver(receiver);
            receiver.Dispose();
        }
        var media = player;
        player = null;
        media?.Release();
        media?.Dispose();
        if (focus is { } request)
        {
            focus = null;
            if (hasFocus)
            {
                hasFocus = false;
                audio?.AbandonAudioFocusRequest(request);
            }
            request.Dispose();
        }
    }

    private sealed class NoisyAudioReceiver(Action stop) : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            if (intent?.Action == AudioManager.ActionAudioBecomingNoisy)
            {
                stop();
            }
        }
    }
}
