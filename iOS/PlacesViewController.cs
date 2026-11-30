using Application.Calendars;
using Foundation;
using UIKit;

namespace SalahTimes.iOS;

internal sealed class PlacesViewController(PrayerAppState state, Action<PrayerCity>? selectQiblahCity = null,
    PrayerCity? qiblahCity = null) : PrayerViewController(state)
{
    private UITextField search = null!;
    private UIStackView results = null!;
    private UIStackView locationPanel = null!;

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        if (selectQiblahCity is null)
        {
            State.Location.Changed += UpdateLocationPanel;
            UpdateLocationPanel();
        }
    }

    public override void ViewWillDisappear(bool animated)
    {
        if (selectQiblahCity is null)
        {
            State.Location.Changed -= UpdateLocationPanel;
        }
        base.ViewWillDisappear(animated);
    }

    protected override void Render()
    {
        Title = selectQiblahCity is null ? T("Skift sted", "Change location") : T("Vælg Qiblah-by", "Choose Qiblah city");
        var hint = T("By eller dansk postnummer", "City or Danish postcode");
        search = new UITextField { Placeholder = hint, AccessibilityLabel = hint, BorderStyle = UITextBorderStyle.RoundedRect,
            ClearButtonMode = UITextFieldViewMode.WhileEditing, ReturnKeyType = UIReturnKeyType.Search,
            Font = UIFont.GetPreferredFontForTextStyle(UIFontTextStyle.Body),
            AdjustsFontForContentSizeCategory = true };
        search.HeightAnchor.ConstraintGreaterThanOrEqualTo(44).Active = true;
        search.EditingChanged += (_, _) => UpdateResults();
        search.ShouldReturn = input => input.ResignFirstResponder();
        results = new UIStackView { Axis = UILayoutConstraintAxis.Vertical, Spacing = 4 };
        if (selectQiblahCity is null)
        {
            locationPanel = Card();
            Content.AddArrangedSubview(locationPanel);
        }
        Content.AddArrangedSubview(search);
        Content.AddArrangedSubview(results);
        UpdateResults();
    }

    private void UpdateLocationPanel()
    {
        var location = State.Location;
        Clear(locationPanel);
        locationPanel.AddArrangedSubview(Label(location.StatusText, UIFontTextStyle.Footnote));
        if (location.Suggestion is { } city)
        {
            locationPanel.AddArrangedSubview(Button(T($"Vælg {city.Name}", $"Choose {city.Name}"), () =>
                location.ConfirmSuggestion(city)));
        }
        if (location.Status == LocationStatus.Denied)
        {
            locationPanel.AddArrangedSubview(Button(T("Åbn iOS-indstillinger", "Open iOS Settings"), () =>
                UIApplication.SharedApplication.OpenUrl(new NSUrl(UIApplication.OpenSettingsUrlString.ToString()),
                    new UIApplicationOpenUrlOptions(), null)));
        }
        else
        {
            var useLocation = Button(T("Brug min placering", "Use my location"), location.UseMyLocation);
            useLocation.Enabled = location.Status is not (LocationStatus.Finding or LocationStatus.WaitingForPermission);
            locationPanel.AddArrangedSubview(useLocation);
        }
        if (location.Enabled)
        {
            locationPanel.AddArrangedSubview(Button(T("Stop automatisk placering", "Stop automatic location"),
                location.StopAutomaticLocation));
        }
        if (string.IsNullOrWhiteSpace(search.Text))
        {
            UpdateResults();
        }
    }

    private void UpdateResults()
    {
        Clear(results);
        var query = search.Text?.Trim() ?? "";
        if (query.Length == 0)
        {
            var selected = selectQiblahCity is null ? State.Place : qiblahCity;
            if (selected is not null)
            {
                AddPlace(selected, null);
            }
            foreach (var city in PrayerCities.All.Where(city => city.Slug != selected?.Slug))
            {
                AddPlace(city, null);
            }
            return;
        }
        if (query.Length < 2)
        {
            results.AddArrangedSubview(Label(T("Skriv mindst to tegn.", "Enter at least two characters.")));
            return;
        }

        var matches = State.Places.Search(query);
        if (matches.Count == 0)
        {
            matches = State.Places.SuggestSpelling(query);
            results.AddArrangedSubview(Label(matches.Count == 0
                ? T("Ingen steder fundet.", "No places found.")
                : T("Mente du?", "Did you mean?"), UIFontTextStyle.Headline));
        }
        foreach (var match in matches)
        {
            AddPlace(State.Places.Find(match.Id) ?? match.ToPrayerCity(), match.Area);
        }
    }

    private void AddPlace(PrayerCity city, string? area)
    {
        var text = string.IsNullOrWhiteSpace(area) || area == city.Name ? city.Name : $"{city.Name} · {area}";
        var button = Button(text, () =>
        {
            search.ResignFirstResponder();
            if (selectQiblahCity is null)
            {
                State.SelectPlace(city);
            }
            else
            {
                selectQiblahCity(city);
            }
            NavigationController?.PopViewController(animated: true);
        });
        button.HorizontalAlignment = UIControlContentHorizontalAlignment.Leading;
        results.AddArrangedSubview(button);
    }
}
