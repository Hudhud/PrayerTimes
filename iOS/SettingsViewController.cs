using Application.Calendars;
using Foundation;
using UIKit;
using UserNotifications;

namespace SalahTimes.iOS;

internal sealed class SettingsViewController(PrayerAppState state, PrayerReminders reminders) : PrayerViewController(state)
{
    private UILabel locationMode = null!;
    private UILabel reminderStatus = null!;
    private UIButton allowNotifications = null!;
    private UIButton openNotificationSettings = null!;
    private UIButton retryReminders = null!;

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        reminders.StatusChanged += RefreshReminderStatus;
        State.Location.Changed += UpdateLocationMode;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            reminders.StatusChanged -= RefreshReminderStatus;
            State.Location.Changed -= UpdateLocationMode;
        }
        base.Dispose(disposing);
    }

    protected override void Render()
    {
        locationMode = Label(string.Empty, UIFontTextStyle.Footnote);
        UpdateLocationMode();
        Content.AddArrangedSubview(Card(
            Label(T("Placering", "Location"), UIFontTextStyle.Headline),
            Label($"{State.Place.Name} · {State.Place.TimeZoneId}"), locationMode,
            Button(T("Skift sted", "Change location"), OpenPlaces)));

        var language = new UISegmentedControl(new[] { "Dansk", "English" }) { SelectedSegment = State.English ? 1 : 0 };
        language.AccessibilityLabel = T("Sprog", "Language");
        language.ValueChanged += (_, _) => State.SetLanguage(language.SelectedSegment == 1);
        Content.AddArrangedSubview(Card(Label(T("Sprog", "Language"), UIFontTextStyle.Headline), language));

        var asr = new UISegmentedControl(new[] { "Standard", "Hanafi" }) { SelectedSegment = State.Hanafi ? 1 : 0 };
        asr.AccessibilityLabel = T("Asr-metode", "Asr method");
        asr.ValueChanged += (_, _) => State.SetHanafi(asr.SelectedSegment == 1);
        var angles = State.Angles;
        Content.AddArrangedSubview(Card(
            Label(T("Beregning", "Calculation"), UIFontTextStyle.Headline), asr,
            Label($"Fajr {angles.Fajr.ToString("0.#", State.Culture)}° · Isha {angles.Isha.ToString("0.#", State.Culture)}°"),
            Button(T("Skift vinkler", "Change angles"), ShowAngles)));

        reminderStatus = Label(string.Empty, UIFontTextStyle.Footnote);
        allowNotifications = Button(T("Tillad notifikationer", "Allow notifications"), () => _ = AllowNotificationsAsync());
        openNotificationSettings = Button(T("Åbn iOS-indstillinger", "Open iOS Settings"),
            () => OpenLink(UIApplication.OpenSettingsUrlString.ToString()));
        retryReminders = Button(T("Opdatér påmindelser", "Refresh reminders"), () => _ = reminders.RefreshAsync());
        Content.AddArrangedSubview(Card(
            Label(T("Notifikationer", "Notifications"), UIFontTextStyle.Headline),
            ReminderRow(T("Påmindelse 30 min. før bøn", "Reminder 30 minutes before prayer"), early: true),
            ReminderRow(T("Besked ved bønnetid", "Notification at prayer time"), early: false),
            reminderStatus, allowNotifications, openNotificationSettings, retryReminders));
        UpdateReminderStatus();
        Content.AddArrangedSubview(Card(
            Button(T("Privatlivspolitik", "Privacy policy"), () => OpenLink(
                T("https://salahtimes.dk/privatliv#iphone", "https://salahtimes.dk/en/privatliv#iphone"))),
            Button(T("Steddata fra GeoNames", "Place data from GeoNames"), () => OpenLink("https://www.geonames.org/")),
            Button("CC BY 4.0", () => OpenLink("https://creativecommons.org/licenses/by/4.0/"))));
    }

    private void UpdateLocationMode()
    {
        var location = State.Location;
        locationMode.Text = location.Status switch
        {
            LocationStatus.Denied or LocationStatus.Unavailable or LocationStatus.NoCity => location.StatusText,
            LocationStatus.Approximate when location.Suggestion is { } city =>
                T($"Åbn Skift sted for at bekræfte {city.Name}.", $"Open Change location to confirm {city.Name}."),
            _ => location.Enabled ? T("Automatisk placering er slået til.", "Automatic location is on.")
                : T("Automatisk placering er slået fra.", "Automatic location is off.")
        };
    }

    private UIStackView ReminderRow(string title, bool early)
    {
        var toggle = new UISwitch { On = early ? State.EarlyReminder : State.PrayerReminder, AccessibilityLabel = title };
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
            State.SetReminder(early, enabled);
        };
        var row = new UIStackView([Label(title), toggle])
        {
            Axis = UILayoutConstraintAxis.Horizontal,
            Alignment = UIStackViewAlignment.Center,
            Spacing = 8
        };
        toggle.SetContentHuggingPriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
        return row;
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
        var enabled = State.EarlyReminder || State.PrayerReminder;
        var status = reminders.Status;
        allowNotifications.Hidden = !enabled || status.Authorization != UNAuthorizationStatus.NotDetermined;
        openNotificationSettings.Hidden = !enabled || status.Authorization != UNAuthorizationStatus.Denied;
        retryReminders.Hidden = !enabled || !status.Incomplete && status.Authorization is not null;

        if (!enabled)
        {
            reminderStatus.Text = T("Påmindelser er slået fra.", "Reminders are off.");
            return;
        }

        var permission = status.Authorization switch
        {
            UNAuthorizationStatus.Authorized => T("iOS tillader notifikationer.", "iOS allows notifications."),
            UNAuthorizationStatus.Provisional => T("iOS leverer notifikationer stille.", "iOS delivers notifications quietly."),
            UNAuthorizationStatus.Denied => T("iOS blokerer notifikationer.", "iOS blocks notifications."),
            UNAuthorizationStatus.NotDetermined => T("iOS mangler din tilladelse til notifikationer.", "iOS needs your permission to send notifications."),
            _ => T("Notifikationstilladelsen kunne ikke bekræftes.", "Notification permission could not be confirmed.")
        };
        if (status.Authorization is { } authorization && PrayerReminders.AllowsNotifications(authorization))
        {
            if (status.LastScheduled is { } due)
            {
                var date = LocalTime.FromUtc(due, State.Place.TimeZoneId).ToString("g", State.Culture);
                permission += " " + T($"Planlagt antal: {status.ScheduledCount}. Sidste planlagte besked: {date}.",
                    $"Scheduled: {status.ScheduledCount}. Last scheduled notification: {date}.");
            }
            else
            {
                permission += " " + T("Ingen kommende påmindelser er bekræftet.", "No upcoming reminders are confirmed.");
            }
            if (status.Incomplete)
            {
                permission += " " + T("Nogle påmindelser kunne ikke planlægges.", "Some reminders could not be scheduled.");
            }
            permission += " " + T("Åbn appen jævnligt for at opdatere påmindelserne.", "Open the app regularly to refresh reminders.");
        }
        reminderStatus.Text = permission;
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
