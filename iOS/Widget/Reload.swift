import WidgetKit

@_cdecl("salah_widget_reload")
public func reloadPrayerWidget() {
    WidgetCenter.shared.reloadTimelines(ofKind: "SalahPrayerWidget")
}
