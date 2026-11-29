using Application.Calendars;
using Domain.Models;
using UIKit;

namespace SalahTimes.iOS;

internal abstract class PrayerViewController(PrayerAppState state) : UIViewController
{
    protected PrayerAppState State { get; } = state;
    protected UIStackView Content { get; private set; } = null!;
    protected virtual int MinimumContentWidth => 0;
    protected string T(string danish, string english) => State.Text(danish, english);
    protected string LocationTimeLabel => State.Place.CountryCode == "DK"
        ? T("Dansk lokal tid", "Local time in Denmark")
        : State.Place.TimeZoneId.Replace('_', ' ');

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = PrayerTheme.Background;
        View.TintColor = PrayerTheme.Accent;
        var scroll = new UIScrollView { TranslatesAutoresizingMaskIntoConstraints = false,
            KeyboardDismissMode = UIScrollViewKeyboardDismissMode.Interactive };
        Content = new UIStackView { Axis = UILayoutConstraintAxis.Vertical, Spacing = 12,
            TranslatesAutoresizingMaskIntoConstraints = false };
        View.AddSubview(scroll);
        scroll.AddSubview(Content);
        var safeArea = View.SafeAreaLayoutGuide;
        var preferredWidth = Content.WidthAnchor.ConstraintEqualTo(scroll.FrameLayoutGuide.WidthAnchor, multiplier: 1, constant: -32);
        NSLayoutConstraint.ActivateConstraints([
            scroll.TopAnchor.ConstraintEqualTo(safeArea.TopAnchor),
            scroll.BottomAnchor.ConstraintEqualTo(safeArea.BottomAnchor),
            scroll.LeadingAnchor.ConstraintEqualTo(safeArea.LeadingAnchor),
            scroll.TrailingAnchor.ConstraintEqualTo(safeArea.TrailingAnchor),
            Content.TopAnchor.ConstraintEqualTo(scroll.ContentLayoutGuide.TopAnchor, 16),
            Content.BottomAnchor.ConstraintEqualTo(scroll.ContentLayoutGuide.BottomAnchor, -24),
            scroll.ContentLayoutGuide.WidthAnchor.ConstraintEqualTo(scroll.FrameLayoutGuide.WidthAnchor),
            Content.CenterXAnchor.ConstraintEqualTo(scroll.ContentLayoutGuide.CenterXAnchor),
            Content.WidthAnchor.ConstraintLessThanOrEqualTo(scroll.FrameLayoutGuide.WidthAnchor)
        ]);
        if (MinimumContentWidth > 0)
        {
            var minimumWidth = Content.WidthAnchor.ConstraintGreaterThanOrEqualTo(MinimumContentWidth);
            minimumWidth.Priority = 999;
            minimumWidth.Active = true;
            preferredWidth.Priority = (float)UILayoutPriority.DefaultHigh;
        }
        preferredWidth.Active = true;
        Render();
    }

    internal void Refresh()
    {
        if (IsViewLoaded)
        {
            Clear(Content);
            Render();
        }
    }

    protected abstract void Render();

    protected void OpenPlaces() =>
        NavigationController?.PushViewController(new PlacesViewController(State), animated: true);

    protected UILabel Label(string text, UIFontTextStyle style = UIFontTextStyle.Body) =>
        new()
        {
            Text = text, Font = UIFont.GetPreferredFontForTextStyle(style), TextColor = PrayerTheme.Text,
            Lines = 0, AdjustsFontForContentSizeCategory = true
        };

    protected UILabel Heading(string text, UIFontTextStyle style = UIFontTextStyle.Headline)
    {
        var label = Label(text, style);
        label.AccessibilityTraits |= UIAccessibilityTrait.Header;
        return label;
    }

    protected UILabel MutedLabel(string text, UIFontTextStyle style = UIFontTextStyle.Footnote)
    {
        var label = Label(text, style);
        label.TextColor = PrayerTheme.Muted;
        return label;
    }

    protected UIStackView PlaceHeader(bool prominent = false)
    {
        var city = RowButton(State.Place.Name, OpenPlaces, style: prominent ? UIFontTextStyle.LargeTitle : UIFontTextStyle.Title2);
        city.AccessibilityTraits |= UIAccessibilityTrait.Header;
        city.AccessibilityLabel = T($"Skift sted. Nuværende sted er {State.Place.Name}.",
            $"Change location. Current location is {State.Place.Name}.");
        return new UIStackView([city]) { Axis = UILayoutConstraintAxis.Vertical, Spacing = 0 };
    }

    protected static UIButton RowButton(string title, Action action, string systemImage = "chevron.right",
        UIFontTextStyle style = UIFontTextStyle.Body)
    {
        var button = UIButton.FromType(UIButtonType.System);
        var configuration = UIButtonConfiguration.PlainButtonConfiguration;
        configuration.Title = title;
        configuration.BaseForegroundColor = PrayerTheme.Text;
        configuration.Image = UIImage.GetSystemImage(systemImage)?.ApplyTintColor(PrayerTheme.Muted, UIImageRenderingMode.AlwaysOriginal);
        configuration.ImagePlacement = NSDirectionalRectEdge.Trailing;
        configuration.ImagePadding = 10;
        configuration.PreferredSymbolConfigurationForImage = UIImageSymbolConfiguration.Create(12, UIImageSymbolWeight.Semibold);
        configuration.ContentInsets = new NSDirectionalEdgeInsets(2, 0, 2, 0);
        configuration.TitleLineBreakMode = UILineBreakMode.WordWrap;
        configuration.TitleTextAttributesTransformer = attributes => new UIStringAttributes(new Foundation.NSMutableDictionary(attributes))
        {
            Font = style == UIFontTextStyle.LargeTitle
                ? UIFontMetrics.DefaultMetrics.GetScaledFont(UIFont.SystemFontOfSize(31, UIFontWeight.Bold))
                : UIFont.GetPreferredFontForTextStyle(style)
        }.Dictionary;
        button.Configuration = configuration;
        button.HorizontalAlignment = UIControlContentHorizontalAlignment.Fill;
        button.TitleLabel!.AdjustsFontForContentSizeCategory = true;
        var minimumHeight = button.HeightAnchor.ConstraintGreaterThanOrEqualTo(44);
        minimumHeight.Priority = 999; // A stack view collapses hidden arranged rows to zero height.
        minimumHeight.Active = true;
        button.TouchUpInside += (_, _) => action();
        return button;
    }

    protected static UIButton Button(string title, Action action)
    {
        var button = UIButton.FromType(UIButtonType.System);
        button.SetTitle(title, UIControlState.Normal);
        button.TitleLabel!.Font = UIFont.GetPreferredFontForTextStyle(UIFontTextStyle.Body);
        button.TitleLabel.AdjustsFontForContentSizeCategory = true;
        button.TitleLabel.Lines = 0;
        button.HeightAnchor.ConstraintGreaterThanOrEqualTo(44).Active = true;
        button.TouchUpInside += (_, _) => action();
        return button;
    }

    protected static UIStackView Card(params UIView[] views)
    {
        var card = new PrayerPanel(PrayerTheme.Surface, PrayerTheme.Outline, 14, 14);
        foreach (var view in views)
        {
            card.AddArrangedSubview(view);
        }
        return card;
    }

    protected static UIStackView ActionRows(params UIView[] rows)
    {
        var group = Card();
        group.DirectionalLayoutMargins = new NSDirectionalEdgeInsets(0, 12, 0, 12);
        group.Spacing = 0;
        foreach (var row in rows)
        {
            if (group.ArrangedSubviews.Length > 0)
            {
                group.AddArrangedSubview(Divider());
            }
            group.AddArrangedSubview(row);
        }
        return group;
    }

    private static UIView Divider()
    {
        var divider = new UIView { BackgroundColor = PrayerTheme.Outline, AccessibilityElementsHidden = true };
        divider.HeightAnchor.ConstraintEqualTo(1).Active = true;
        return divider;
    }

    protected static void Clear(UIStackView stack)
    {
        foreach (var view in stack.ArrangedSubviews)
        {
            stack.RemoveArrangedSubview(view);
            view.RemoveFromSuperview();
        }
    }

    protected List<PrayerEvent> DailyEvents(DailyPrayerTimes day)
    {
        var events = PrayerDay.Events(day, State.Hanafi).ToList();
        events.Insert(1, new PrayerEvent(T("Solopgang", "Sunrise"), PrayerDay.AvailableSunrise(day)));
        return events;
    }

    protected UILabel UnavailableTimesNote() => Label(
        T("En streg markerer en manglende tid. Appen lader Fajr stå uden tid, hvis solopgangen mangler, og Isha, hvis solnedgangen mangler. Det gælder, også hvis solen når den valgte vinkel. På lyse nætter kan solen blive over vinklen.",
            "A dash marks an unavailable time. The app leaves Fajr blank without sunrise and Isha blank without sunset, even if the sun reaches the selected angle. On bright nights the sun can stay above the angle."), UIFontTextStyle.Footnote);

    protected UIStackView Times(DailyPrayerTimes day)
    {
        var list = Card();
        list.Spacing = 8;
        foreach (var prayer in DailyEvents(day))
        {
            var value = prayer.Time ?? "—";
            if (prayer.StartsAt is { } start && start.Date > day.Date)
            {
                value += T(" · Næste døgn", " · Next day");
            }
            if (list.ArrangedSubviews.Length > 0)
            {
                list.AddArrangedSubview(Divider());
            }
            var title = Label(prayer.Name);
            var time = Label(value, UIFontTextStyle.Callout);
            time.Font = UIFontMetrics.DefaultMetrics.GetScaledFont(UIFont.MonospacedDigitSystemFontOfSize(16, UIFontWeight.Semibold));
            time.TextAlignment = UITextAlignment.Right;
            time.SetContentHuggingPriority((float)UILayoutPriority.DefaultHigh, UILayoutConstraintAxis.Horizontal);
            var row = new UIStackView([title, time])
            {
                Axis = UILayoutConstraintAxis.Horizontal, Alignment = UIStackViewAlignment.FirstBaseline, Spacing = 8,
                IsAccessibilityElement = true, AccessibilityTraits = UIAccessibilityTrait.StaticText,
                AccessibilityLabel = PrayerAccessibilityLabel(prayer, day.Date)
            };
            list.AddArrangedSubview(row);
        }
        if (day.HasUnavailableTimes)
        {
            list.AddArrangedSubview(UnavailableTimesNote());
        }
        return list;
    }

    protected string PrayerAccessibilityLabel(PrayerEvent prayer, DateTime date, string? status = null)
    {
        var value = prayer.Time ?? T("Tidspunktet er ikke tilgængeligt", "Time unavailable");
        var nextDay = prayer.StartsAt?.Date > date ? T("Næste døgn", "Next day") : null;
        return string.Join(", ", new[] { prayer.Name, value, status, nextDay }.OfType<string>());
    }

    protected string DateText(DateOnly date) =>
        date.ToString(T("dddd d. MMMM yyyy", "dddd d MMMM yyyy"), State.Culture);
}
