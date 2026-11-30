using Android.App;
using Android.Content;
using Android.Content.Res;
using Android.Content.PM;
using Android.Views;
using Android.Widget;
using Calculation;
using PermissionNames = Android.Manifest.Permission;
using DeviceSettings = Android.Provider.Settings;

namespace SalahTimes.AndroidApp;

public sealed partial class MainActivity
{
    private const int PrayerNotificationPermissionRequest = 22;
    private const string NotificationPermissionAsked = "notification-permission-asked";
    private bool returningFromPrayerNotificationSettings;

    private void AddPrayerNotificationSettings()
    {
        AddSectionTitle(T("Notifikationer", "Notifications"));
        var options = Panel(Surface, Outline);
        var canPost = PrayerNotificationReceiver.CanPost(this);
        AddReminderSwitch(options, canPost);
        options.AddView(Divider());
        var mode = PrayerPreferences.PrayerStartMode(preferences);
        var recordingsAvailable = AdhanSoundProvider.RecordingsAvailable(this);
        var modeTitle = T("Adhan ved bønnetid", "Adhan at prayer time");
        var modeButton = ActionButton($"{modeTitle}\n{PrayerStartModeLabel(mode)}",
            () => ChoosePrayerStartMode(modeTitle, mode, recordingsAvailable));
        modeButton.Gravity = GravityFlags.CenterVertical | GravityFlags.Left;
        options.AddView(modeButton, MatchWidth());
        content.AddView(options, MatchWidth());
        if (mode == AdhanMode.Sound && recordingsAvailable)
        {
            content.AddView(AdhanPlaybackButton(full: false), MatchWidth(top: 8));
        }
        else if (mode == AdhanMode.Sound)
        {
            content.AddView(Label(T("Adhan-optagelsen er ikke tilgængelig i denne version.",
                "The Adhan recording is unavailable in this build."), 14, Muted), MatchWidth(top: 8));
        }
        if (canPost && mode != AdhanMode.Off)
        {
            AddPrayerStartStatus(mode, recordingsAvailable);
        }

        if (!PrayerNotificationReceiver.Enabled(preferences))
        {
            return;
        }

        if (!canPost)
        {
            content.AddView(Label(T("Android blokerer bønnebeskeder.", "Android is blocking prayer notifications."), 14, Muted), MatchWidth(top: 8));
            content.AddView(ActionButton(T("Tillad notifikationer", "Allow notifications"), AllowPrayerNotifications), MatchWidth(top: 8));
        }
        else if (!HasSelectedPlace)
        {
            content.AddView(Label(T("Vælg et sted for at få bønnebeskeder.", "Choose a location to receive prayer notifications."), 14, Muted), MatchWidth(top: 8));
        }
        else if (OperatingSystem.IsAndroidVersionAtLeast(31) && !PrayerNotificationReceiver.CanScheduleExactly(this) &&
            PrayerNotificationReceiver.HasDeliverableCategory(this, preferences))
        {
            content.AddView(Label(T("Android kan forsinke beskeder, hvis præcise alarmer er slået fra.", "Android can delay notifications when exact alarms are disabled."), 14, Muted), MatchWidth(top: 8));
            content.AddView(ActionButton(T("Tillad præcise alarmer", "Allow exact alarms"), AllowPrecisePrayerAlarms), MatchWidth(top: 7));
        }
    }

    private string PrayerStartModeLabel(AdhanMode mode) => mode switch
    {
        AdhanMode.Standard => T("Vibration", "Vibration"),
        AdhanMode.Sound => T("Adhan-lyd", "Adhan sound"),
        _ => T("Fra", "Off")
    };

    private void ChoosePrayerStartMode(string title, AdhanMode current, bool recordingsAvailable)
    {
        AdhanMode[] choices = [AdhanMode.Off, AdhanMode.Standard, AdhanMode.Sound];
        var labels = choices.Select(PrayerStartModeLabel).ToArray();
        if (!recordingsAvailable)
        {
            labels[2] = T("Adhan-lyd (ikke tilgængelig)", "Adhan sound (unavailable)");
        }
        var dialog = new AlertDialog.Builder(this)
            .SetTitle(title)!
            .SetSingleChoiceItems(labels, Array.IndexOf(choices, current), (_, _) => { })!
            .SetNegativeButton(T("Annuller", "Cancel"), (_, _) => { })!
            .SetPositiveButton(T("Gem", "Save"), (_, _) => { })!
            .Show()!;
        dialog.GetButton((int)DialogButtonType.Positive)!.Click += (_, _) =>
        {
            var checkedPosition = dialog.ListView!.CheckedItemPosition;
            if (checkedPosition < 0)
            {
                return;
            }
            var choice = choices[checkedPosition];
            if (choice == AdhanMode.Sound && !recordingsAvailable)
            {
                Toast.MakeText(this, T("Optagelsen er ikke tilgængelig i denne version.",
                    "The recording is unavailable in this build."), ToastLength.Short)?.Show();
                return;
            }
            dialog.Dismiss();
            if (choice == current)
            {
                return;
            }

            StopAdhanPlayback();
            PrayerPreferences.SavePrayerStartMode(preferences, choice);
            RefreshPrayerNotificationSettings();
            PrayerWidgetProvider.Refresh(this);
            if (choice != AdhanMode.Off)
            {
                RequestPrayerNotificationPermission();
            }
        };
    }

    private void AddPrayerStartStatus(AdhanMode selected, bool recordingsAvailable)
    {
        var channelId = PrayerNotificationReceiver.AdhanChannelId(selected);
        var needsFallback = selected == AdhanMode.Sound && !recordingsAvailable;
        if (needsFallback && PrayerNotificationReceiver.CanUseVibrationWithoutRecordings(this))
        {
            content.AddView(Label(T("Bønnebeskeden bruger vibration.", "Prayer-start notifications use vibration."),
                14, Muted), MatchWidth(top: 8));
            return;
        }

        if (needsFallback && GetSystemService(NotificationService) is NotificationManager notifications)
        {
            using var soundChannel = notifications.GetNotificationChannel(channelId);
            if (soundChannel is null)
            {
                channelId = PrayerNotificationReceiver.AdhanChannelId(AdhanMode.Standard);
            }
        }

        string? note = null;
        if (PrayerNotificationReceiver.ChannelBlocked(this, channelId))
        {
            note = T("Adhan-beskeden er slået fra i Android.", "This prayer-start notification is turned off in Android.");
        }
        else if (GetSystemService(NotificationService) is NotificationManager manager)
        {
            using var channel = manager.GetNotificationChannel(channelId);
            if (channel is not null && channelId == PrayerNotificationReceiver.AdhanChannelId(AdhanMode.Sound))
            {
                using var expected = AdhanSoundProvider.SoundUri(this);
                using var sound = channel.Sound;
                if (sound is null || channel.Importance < NotificationImportance.Default)
                {
                    note = T("Android har slået lyden fra for Adhan-beskeden.", "Android has muted the Adhan notification.");
                }
                else if (recordingsAvailable && !expected.Equals(sound))
                {
                    note = T("Android bruger en anden lyd til Adhan-beskeden.", "Android is using a different sound for the Adhan notification.");
                }
            }
            else if (channel is { } && (!channel.ShouldVibrate() || channel.Importance < NotificationImportance.Default))
            {
                note = T("Vibration er slået fra for Adhan-beskeden.", "Vibration is off for the prayer-start notification.");
            }
        }
        if (needsFallback && note is null)
        {
            channelId = PrayerNotificationReceiver.AdhanChannelId(AdhanMode.Standard);
            note = T("Androids indstillinger forhindrer beskeden i at bruge vibration.",
                "Android’s notification settings prevent vibration fallback.");
        }
        if (note is not null)
        {
            content.AddView(Label(note, 14, Muted), MatchWidth(top: 8));
            AddChannelSettingsButton(content, channelId);
        }
    }

    private void AddReminderSwitch(LinearLayout options, bool canPost)
    {
        var toggle = new Switch(this)
        {
            Text = T("Påmindelse 30 min. før bøn", "Reminder 30 minutes before prayer"),
            TextSize = 14,
            Checked = preferences.GetBoolean(PrayerNotificationReceiver.ReminderKey, false),
            Gravity = GravityFlags.CenterVertical
        };
        toggle.SetMinHeight(Dp(52));
        toggle.SetPadding(Dp(13), Dp(5), Dp(13), Dp(5));
        toggle.SetTextColor(Text);
        var channelBlocked = canPost && PrayerNotificationReceiver.ChannelBlocked(this, PrayerNotificationReceiver.ReminderChannel);
        var blocked = toggle.Checked && (!canPost || channelBlocked);
        var blockedLabel = channelBlocked
            ? T("Denne beskedtype er slået fra i Android.", "This notification type is turned off in Android.")
            : T("Blokeret af Android", "Blocked by Android");
        if (blocked)
        {
            toggle.ThumbTintList = ColorStateList.ValueOf(Muted);
            toggle.TrackTintList = ColorStateList.ValueOf(Outline);
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                toggle.StateDescription = blockedLabel;
            }
        }
        toggle.CheckedChange += (_, args) =>
        {
            using var edit = preferences.Edit();
            edit?.PutBoolean(PrayerNotificationReceiver.ReminderKey, args.IsChecked)?.Apply();
            RefreshPrayerNotificationSettings();
            PrayerWidgetProvider.Refresh(this);
            if (args.IsChecked)
            {
                RequestPrayerNotificationPermission();
            }
        };
        options.AddView(toggle, MatchWidth());
        if (blocked)
        {
            var note = Label(blockedLabel, 13, Accent, bold: true);
            note.SetPadding(Dp(13), 0, Dp(13), Dp(8));
            options.AddView(note, MatchWidth());
            if (channelBlocked)
            {
                AddChannelSettingsButton(options, PrayerNotificationReceiver.ReminderChannel);
            }
        }
    }

    private void AddChannelSettingsButton(LinearLayout parent, string channelId) =>
        parent.AddView(ActionButton(T("Åbn indstillinger for denne beskedtype", "Open settings for this notification type"),
            () => OpenPrayerNotificationSettings(new Intent(DeviceSettings.ActionChannelNotificationSettings)
                .PutExtra(DeviceSettings.ExtraAppPackage, PackageName)
                .PutExtra(DeviceSettings.ExtraChannelId, channelId))), MatchWidth(top: 7));

    private bool RequestPrayerNotificationPermission()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33) ||
            CheckSelfPermission(PermissionNames.PostNotifications) == Permission.Granted ||
            (preferences.GetBoolean(NotificationPermissionAsked, false) &&
             !ShouldShowRequestPermissionRationale(PermissionNames.PostNotifications)))
        {
            return false;
        }

        using var edit = preferences.Edit();
        edit?.PutBoolean(NotificationPermissionAsked, true)?.Apply();
        RequestPermissions([PermissionNames.PostNotifications], PrayerNotificationPermissionRequest);
        return true;
    }

    private void AllowPrayerNotifications()
    {
        if (!RequestPrayerNotificationPermission())
        {
            OpenPrayerNotificationSettings(new Intent(DeviceSettings.ActionAppNotificationSettings)
                .PutExtra(DeviceSettings.ExtraAppPackage, PackageName));
        }
    }

    private void AllowPrecisePrayerAlarms()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            OpenPrayerNotificationSettings(new Intent(DeviceSettings.ActionRequestScheduleExactAlarm,
                global::Android.Net.Uri.FromParts("package", PackageName, null)));
        }
    }

    private void OpenPrayerNotificationSettings(Intent intent)
    {
        using (intent)
        {
            try
            {
                StartActivity(intent);
                returningFromPrayerNotificationSettings = true;
            }
            catch (ActivityNotFoundException)
            {
                Toast.MakeText(this, T("Åbn Salah Times i Androids appindstillinger.", "Open Salah Times in Android app settings."), ToastLength.Long)?.Show();
            }
        }
    }

    private void RefreshPrayerNotificationSettings()
    {
        PrayerNotificationReceiver.Reschedule(this);
        PrayerLocationReceiver.Sync(this);
        if (returningFromPrayerNotificationSettings)
        {
            returningFromPrayerNotificationSettings = false;
            PrayerWidgetProvider.Refresh(this);
        }

        if (screen == Screen.Settings)
        {
            var position = scroll.ScrollY;
            Show(Screen.Settings);
            var settingsScroll = scroll;
            settingsScroll.Post(() => settingsScroll.ScrollTo(0, position));
        }
    }
}
