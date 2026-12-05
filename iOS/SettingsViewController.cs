using Application.Calendars;
using Calculation;
using Foundation;
using UIKit;
using UserNotifications;

namespace SalahTimes.iOS;

internal sealed class SettingsViewController(PrayerAppState state, PrayerReminders reminders) : PrayerViewController(state)
{
    private UILabel locationMode = null!;
    private UILabel reminderStatus = null!;
    private UILabel reminderDetail = null!;
    private UIButton allowNotifications = null!;
    private UIButton openNotificationSettings = null!;
    private UIButton retryReminders = null!;
    private UIButton previewSound = null!;
    private UILabel previewStatus = null!;

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        reminders.StatusChanged += RefreshReminderStatus;
        State.AdhanAudio.Changed += UpdatePreviewControl;
        State.Location.Changed += UpdateLocationMode;
    }

    public override void ViewWillDisappear(bool animated)
    {
        State.AdhanAudio.Stop(AdhanClip.Preview);
        base.ViewWillDisappear(animated);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            reminders.StatusChanged -= RefreshReminderStatus;
            State.AdhanAudio.Changed -= UpdatePreviewControl;
            State.Location.Changed -= UpdateLocationMode;
        }
        base.Dispose(disposing);
    }

    protected override void Render()
    {
        Content.Spacing = 18;
        locationMode = MutedLabel(string.Empty);
        UpdateLocationMode();
        var place = RowButton(State.Place.Name, OpenPlaces);
        place.AccessibilityLabel = T($"Skift sted, nu {State.Place.Name}", $"Change location, currently {State.Place.Name}");
        AddSection(T("Sted", "Location"), ActionRows(place), MutedLabel(LocationTimeLabel), locationMode);

        var asrTitle = T("Asr-metode", "Asr method");
        var asr = Choice(asrTitle, "Standard", "Hanafi", State.Hanafi, State.SetHanafi);
        AddSection(asrTitle, asr, MutedLabel(T("Standard lægger én genstandslængde til middagsskyggen. Hanafi lægger to til.",
            "Standard adds one object length to the noon shadow. Hanafi adds two.")));

        var angles = State.Angles;
        var angleSummary = $"Fajr {angles.Fajr.ToString("0.#", State.Culture)}° · Isha {angles.Isha.ToString("0.#", State.Culture)}°";
        var editAngles = RowButton(angleSummary, ShowAngles, "slider.horizontal.3");
        editAngles.AccessibilityLabel = T($"Skift vinkler. {angleSummary}", $"Change angles. {angleSummary}");
        AddSection(T("Fajr- og Isha-vinkler", "Fajr and Isha angles"), ActionRows(editAngles));

        AddSection("Fajr", MutedLabel(PrayerStartSigns.Fajr(State.English)));
        AddSection("Maghrib", MutedLabel(PrayerStartSigns.Maghrib(State.English)));
        AddSection("Isha", MutedLabel(PrayerStartSigns.Isha(State.English)));

        var language = Choice(T("Sprog", "Language"), "Dansk", "English", State.English, State.SetLanguage);
        AddSection(T("Sprog", "Language"), language);

        reminderStatus = Label(string.Empty, UIFontTextStyle.Subheadline);
        reminderDetail = MutedLabel(string.Empty);
        allowNotifications = RowButton(T("Tillad notifikationer", "Allow notifications"), () => _ = AllowNotificationsAsync());
        openNotificationSettings = RowButton(T("Åbn iOS-notifikationsindstillinger", "Open iOS notification settings"),
            () => OpenLink(UIApplication.OpenNotificationSettingsUrl.ToString()), "arrow.up.right");
        retryReminders = RowButton(T("Opdatér påmindelser", "Refresh reminders"), () => _ = reminders.RefreshAsync(),
            "arrow.clockwise");
        var adhanTitle = T("Adhan ved bønnetid", "Adhan at prayer time");
        var adhanSelection = AdhanModeTitle(State.PrayerAdhan);
        var adhanRow = RowButton($"{adhanTitle} · {adhanSelection}", ShowAdhanModes);
        adhanRow.AccessibilityLabel = adhanTitle;
        adhanRow.AccessibilityValue = adhanSelection;
        previewSound = RowButton(T("Lyt til lyden", "Preview sound"), TogglePreview, "speaker.wave.2");
        previewStatus = MutedLabel(string.Empty);
        var soundUnavailable = State.PrayerAdhan == AdhanMode.Sound && !State.AdhanAudio.Available;
        previewStatus.Hidden = !soundUnavailable;
        if (soundUnavailable)
        {
            previewStatus.Text = T("Adhan-optagelsen er ikke tilgængelig. iOS bruger systemlyden.",
                "The Adhan recording is unavailable. iOS will use the system sound.");
        }
        AddSection(T("Notifikationer", "Notifications"),
            ActionRows(EarlyReminderRow(T("Påmindelse 30 min. før bøn", "Reminder 30 minutes before prayer")), adhanRow),
            previewSound, previewStatus, reminderStatus, reminderDetail, allowNotifications, openNotificationSettings,
            retryReminders);
        UpdatePreviewControl();
        UpdateReminderStatus();

        AddSection(T("Om appen", "About"),
            MutedLabel(T("Tiderne beregnes på telefonen og vises i det valgte steds lokale tid.",
                "Prayer times are calculated on your phone and shown in the selected place’s time zone.")),
            ActionRows(
                RowButton(T("Privatliv", "Privacy"), () => OpenLink(
                    T("https://salahtimes.dk/privatliv#iphone", "https://salahtimes.dk/en/privatliv#iphone")), "arrow.up.right"),
                RowButton(T("Steddata fra GeoNames", "Place data from GeoNames"), () => OpenLink("https://www.geonames.org/"), "arrow.up.right"),
                RowButton(T("CC BY 4.0-licens", "CC BY 4.0 licence"), () => OpenLink("https://creativecommons.org/licenses/by/4.0/"), "arrow.up.right")));
    }

    private void AddSection(string title, params UIView[] rows)
    {
        var section = new UIStackView { Axis = UILayoutConstraintAxis.Vertical, Spacing = 6 };
        section.AddArrangedSubview(Heading(title));
        foreach (var row in rows)
        {
            section.AddArrangedSubview(row);
        }
        Content.AddArrangedSubview(section);
    }

    private static UISegmentedControl Choice(string title, string first, string second, bool secondSelected, Action<bool> select)
    {
        var choice = new UISegmentedControl(new[] { first, second })
        {
            AccessibilityLabel = title,
            BackgroundColor = PrayerTheme.Surface,
            SelectedSegmentTintColor = PrayerTheme.Accent,
            SelectedSegment = secondSelected ? 1 : 0
        };
        choice.SetTitleTextAttributes(new UIStringAttributes { ForegroundColor = PrayerTheme.Text }, UIControlState.Normal);
        choice.SetTitleTextAttributes(new UIStringAttributes { ForegroundColor = PrayerTheme.SelectionInk }, UIControlState.Selected);
        choice.HeightAnchor.ConstraintGreaterThanOrEqualTo(44).Active = true;
        choice.ValueChanged += (_, _) => select(choice.SelectedSegment == 1);
        return choice;
    }

    private void UpdateLocationMode()
    {
        var location = State.Location;
        locationMode.Text = location.Status switch
        {
            LocationStatus.Denied or LocationStatus.Unavailable or LocationStatus.NoCity => location.StatusText,
            LocationStatus.Approximate when location.Suggestion is { } city =>
                T($"Bekræft {city.Name} i stedvælgeren.", $"Confirm {city.Name} in the location picker."),
            _ => location.Enabled ? T("Automatisk placering er slået til.", "Automatic location is on.")
                : T("Automatisk placering er slået fra.", "Automatic location is off.")
        };
    }

    private UIStackView EarlyReminderRow(string title)
    {
        var toggle = new UISwitch
        {
            On = State.EarlyReminder,
            OnTintColor = PrayerTheme.SwitchOn,
            AccessibilityLabel = title
        };
        toggle.ValueChanged += async (_, _) =>
        {
            var enabled = toggle.On;
            if (enabled)
            {
                toggle.Enabled = false;
                try
                {
                    await RequestNotificationPermissionAsync();
                }
                finally
                {
                    toggle.Enabled = true;
                }
            }
            State.SetEarlyReminder(enabled);
        };
        var caption = Label(title);
        caption.IsAccessibilityElement = false;
        var row = new UIStackView([caption, toggle])
        {
            Axis = UILayoutConstraintAxis.Horizontal,
            Alignment = UIStackViewAlignment.Center,
            Spacing = 8
        };
        row.HeightAnchor.ConstraintGreaterThanOrEqualTo(44).Active = true;
        toggle.SetContentCompressionResistancePriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
        toggle.SetContentHuggingPriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
        return row;
    }

    private string AdhanModeTitle(AdhanMode mode) => mode switch
    {
        AdhanMode.Standard => T("Systemlyd", "System sound"),
        AdhanMode.Sound => T("Adhan-lyd", "Adhan sound"),
        _ => T("Fra", "Off")
    };

    private void ShowAdhanModes()
    {
        var picker = UIAlertController.Create(T("Adhan ved bønnetid", "Adhan at prayer time"),
            State.AdhanAudio.Available ? null : T("Adhan-optagelsen er ikke tilgængelig i denne version.",
                "The Adhan recording is unavailable in this version."), UIAlertControllerStyle.Alert);
        foreach (var mode in new[] { AdhanMode.Off, AdhanMode.Standard, AdhanMode.Sound })
        {
            var option = UIAlertAction.Create(AdhanModeTitle(mode), UIAlertActionStyle.Default, async _ =>
            {
                State.SetAdhanMode(mode);
                if (mode != AdhanMode.Off)
                {
                    await AllowNotificationsAsync();
                }
            });
            option.Enabled = mode != AdhanMode.Sound || State.AdhanAudio.Available;
            picker.AddAction(option);
        }
        picker.AddAction(UIAlertAction.Create(T("Annuller", "Cancel"), UIAlertActionStyle.Cancel, null));
        PresentViewController(picker, animated: true, null);
    }

    private void TogglePreview()
    {
        previewStatus.Hidden = true;
        if (State.AdhanAudio.IsPlaying(AdhanClip.Preview))
        {
            State.AdhanAudio.Stop();
        }
        else if (!State.AdhanAudio.Play(AdhanClip.Preview))
        {
            previewStatus.Text = T("Lyden kunne ikke afspilles.", "The sound could not be played.");
            previewStatus.Hidden = false;
        }
    }

    private void UpdatePreviewControl()
    {
        previewSound.Hidden = State.PrayerAdhan != AdhanMode.Sound || !State.AdhanAudio.Available;
        var configuration = previewSound.Configuration!;
        configuration.Title = State.AdhanAudio.IsPlaying(AdhanClip.Preview)
            ? T("Stop lydprøven", "Stop preview") : T("Lyt til lyden", "Preview sound");
        previewSound.Configuration = configuration;
    }

    private async Task AllowNotificationsAsync()
    {
        await RequestNotificationPermissionAsync();
        await reminders.RefreshAsync();
    }

    private async Task RequestNotificationPermissionAsync()
    {
        try
        {
            await reminders.RequestPermissionAsync();
        }
        catch (NSErrorException)
        {
            ShowMessage(T("Notifikationstilladelsen kunne ikke kontrolleres. Prøv igen.",
                "Notification permission could not be checked. Try again."));
        }
    }

    private void RefreshReminderStatus() => BeginInvokeOnMainThread(UpdateReminderStatus);

    private void UpdateReminderStatus()
    {
        var enabled = State.EarlyReminder || State.PrayerAdhan != AdhanMode.Off;
        var status = reminders.Status;
        allowNotifications.Hidden = !enabled || status.Authorization != UNAuthorizationStatus.NotDetermined;
        var settingsNeeded = status.Authorization is UNAuthorizationStatus.Denied or UNAuthorizationStatus.Provisional ||
            status.Authorization == UNAuthorizationStatus.Authorized && status.Sound == UNNotificationSetting.Disabled;
        openNotificationSettings.Hidden = !enabled || !settingsNeeded;
        retryReminders.Hidden = !enabled || !status.Incomplete && status.Authorization is not null;

        reminderDetail.Hidden = true;
        if (!enabled)
        {
            reminderStatus.Text = T("Påmindelser er slået fra", "Reminders are off");
            return;
        }

        if (status.Authorization is not { } authorization || !PrayerReminders.AllowsNotifications(authorization))
        {
            reminderStatus.Text = status.Authorization switch
            {
                UNAuthorizationStatus.Denied => T("Blokeret af iOS", "Blocked by iOS"),
                UNAuthorizationStatus.NotDetermined => T("Tilladelse kræves", "Permission needed"),
                _ => T("Tilladelse kunne ikke bekræftes", "Permission could not be confirmed")
            };
            return;
        }

        var count = status.ScheduledCount;
        var confirmed = count == 1 ? T("1 bekræftet påmindelse", "1 confirmed reminder")
            : T($"{count} bekræftede påmindelser", $"{count} confirmed reminders");
        reminderStatus.Text = status.Incomplete ? T("Ufuldstændig tidsplan", "Schedule incomplete")
            : count == 0 ? T("Ingen bekræftede påmindelser", "No confirmed reminders") : confirmed;

        var details = new List<string>();
        if (status.Incomplete)
        {
            details.Add(confirmed);
        }
        if (status.LastScheduled is { } due)
        {
            var local = LocalTime.FromUtc(due, State.Place.TimeZoneId).ToString("g", State.Culture);
            details.Add(T($"Planlagt frem til {local}.", $"Scheduled through {local}."));
        }
        if (authorization == UNAuthorizationStatus.Provisional)
        {
            details.Add(T("iOS leverer beskeder stille.", "iOS delivers notifications quietly."));
        }
        if (status.Sound == UNNotificationSetting.Disabled)
        {
            details.Add(T("Lyde til appens notifikationer er slået fra i iOS.", "Notification sounds are off for this app in iOS."));
        }
        details.Add(T("Åbn appen jævnligt for at opdatere påmindelserne.", "Open the app regularly to refresh reminders."));
        reminderDetail.Text = string.Join("\n", details);
        reminderDetail.Hidden = false;
    }

    private void ShowAngles()
    {
        var editor = UIAlertController.Create(T("Fajr- og Isha-vinkler", "Fajr and Isha angles"),
            T("Vælg 5–30° under horisonten med højst én decimal.", "Choose 5–30° below the horizon, with at most one decimal place."),
            UIAlertControllerStyle.Alert);
        void SetField(UITextField field, string label, decimal angle)
        {
            field.Placeholder = label;
            field.AccessibilityLabel = label;
            field.KeyboardType = UIKeyboardType.DecimalPad;
            field.Text = angle.ToString("0.#", State.Culture);
        }
        editor.AddTextField(field => SetField(field, "Fajr (°)", State.Angles.Fajr));
        editor.AddTextField(field => SetField(field, "Isha (°)", State.Angles.Isha));
        editor.AddAction(UIAlertAction.Create(T("Annuller", "Cancel"), UIAlertActionStyle.Cancel, null));
        editor.AddAction(UIAlertAction.Create(T("Nulstil", "Reset"), UIAlertActionStyle.Default, _ => State.SetAngles(null)));
        editor.AddAction(UIAlertAction.Create(T("Gem", "Save"), UIAlertActionStyle.Default, _ =>
        {
            var fields = editor.TextFields;
            if (fields is { Length: 2 } && TwilightAngles.TryParse(fields[0].Text, fields[1].Text, out var angles))
            {
                State.SetAngles(angles);
                return;
            }
            ShowMessage(T("Kontrollér begge vinkler, før du gemmer.", "Check both angles before saving."));
        }));
        PresentViewController(editor, animated: true, null);
    }

    private void ShowMessage(string message)
    {
        var alert = UIAlertController.Create(null, message, UIAlertControllerStyle.Alert);
        alert.AddAction(UIAlertAction.Create("OK", UIAlertActionStyle.Default, null));
        PresentViewController(alert, animated: true, null);
    }

    private static void OpenLink(string url) =>
        UIApplication.SharedApplication.OpenUrl(new NSUrl(url), new UIApplicationOpenUrlOptions(), null);
}
