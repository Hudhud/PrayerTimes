import SwiftUI
import WidgetKit

extension PrayerEntry: TimelineEntry {}

private struct PrayerProvider: TimelineProvider {
    private let group = "group.dk.salahtimes.ios"
    private var systemEnglish: Bool { !(Locale.preferredLanguages.first ?? "da").hasPrefix("da") }

    private func entries() -> [PrayerEntry] {
        let now = Date()
        if let container = FileManager.default.containerURL(forSecurityApplicationGroupIdentifier: group),
           let data = try? Data(contentsOf: container.appendingPathComponent("prayer-widget-v1.json")),
           let snapshot = try? JSONDecoder().decode(WidgetSnapshot.self, from: data) {
            return snapshot.entries(from: now)
        }
        return [PrayerEntry(date: now, city: nil, english: systemEnglish, moment: nil, timeZone: nil)]
    }

    func placeholder(in context: Context) -> PrayerEntry {
        let now = Date()
        let rows = [("Fajr", "05:32"), ("Dhuhr", "12:18"), ("Asr", "15:06"),
                    ("Maghrib", "17:41"), ("Isha", "19:08")].map { PrayerRow(name: $0.0, time: $0.1) }
        let next = NextPrayer(name: "Asr", time: "15:06", starts: now.addingTimeInterval(2200).timeIntervalSince1970)
        let current = CurrentPrayer(name: "Dhuhr", isInDailyList: true)
        return PrayerEntry(date: now, city: "København", english: systemEnglish,
                          moment: PrayerMoment(at: now.timeIntervalSince1970, current: current, next: next, rows: rows),
                          timeZone: TimeZone(identifier: "Europe/Copenhagen"))
    }

    func getSnapshot(in context: Context, completion: @escaping (PrayerEntry) -> Void) {
        completion(context.isPreview ? placeholder(in: context) : entries()[0])
    }

    func getTimeline(in context: Context, completion: @escaping (Timeline<PrayerEntry>) -> Void) {
        // Every boundary through expiry is already scheduled. The host requests
        // a fresh timeline whenever it replaces the file in the App Group.
        completion(Timeline(entries: entries(), policy: .never))
    }
}

private struct PrayerFace: View {
    @Environment(\.widgetFamily) private var family
    let entry: PrayerEntry

    private let secondary = Color(red: 0.76, green: 0.82, blue: 0.80)
    private let accent = Color(red: 1.0, green: 0.85, blue: 0.57)
    private let currentAccent = Color(red: 0.66, green: 0.88, blue: 0.77)
    private let backdrop = LinearGradient(colors: [Color(red: 0.14, green: 0.26, blue: 0.24),
                                                   Color(red: 0.07, green: 0.13, blue: 0.15)],
                                          startPoint: .topLeading, endPoint: .bottomTrailing)

    private var currentLabel: String {
        "\(entry.english ? "Now" : "Nu") · \(entry.moment?.current?.name ?? "—")"
    }

    private var showsCurrentBadge: Bool {
        guard let current = entry.moment?.current else { return false }
        return family == .systemSmall || !current.isInDailyList
    }

    private func countdown(_ interval: ClosedRange<Date>) -> some View {
        let timer = Text(timerInterval: interval, pauseTime: interval.upperBound, countsDown: true)
        return HStack(alignment: .firstTextBaseline, spacing: 4) {
            Text(entry.english ? "In" : "Om")
                .font(.caption.weight(.semibold))
                .layoutPriority(1)
            timer.monospacedDigit()
        }
        .lineLimit(1)
        .minimumScaleFactor(0.65)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(entry.english ? "Time remaining" : "Tid tilbage")
        .accessibilityValue(timer)
    }

    private var lockScreen: some View {
        VStack(alignment: .leading, spacing: 2) {
            if entry.moment != nil {
                Text(verbatim: currentLabel)
                    .font(.caption.weight(.semibold))
                    .foregroundStyle(.secondary)
                if let next = entry.nextCountdown {
                    let label = next.prayer.name
                    Text(verbatim: entry.nextDayLabel.map { "\($0) · \(label)" } ?? label)
                        .font(.caption.weight(.semibold))
                    countdown(next.interval)
                        .font(.headline.weight(.semibold))
                } else {
                    Text(entry.english ? "Next time unavailable" : "Næste tid ukendt")
                        .font(.subheadline.weight(.medium))
                }
            } else {
                Text(entry.english ? "Open Salah Times" : "Åbn Salah Times")
                    .font(.subheadline.weight(.medium))
            }
        }
        .lineLimit(1)
        .minimumScaleFactor(0.8)
        .frame(maxWidth: .infinity, alignment: .leading)
        .accessibilityElement(children: .combine)
    }

    private var summary: some View {
        VStack(alignment: .leading, spacing: showsCurrentBadge ? 2 : 3) {
            Label(entry.city ?? "Salah Times", systemImage: "location.fill")
                .font(.caption.weight(.semibold)).foregroundStyle(secondary)
                .lineLimit(1).minimumScaleFactor(0.8)
            if showsCurrentBadge {
                Text(verbatim: currentLabel)
                    .font(.caption2.weight(.semibold))
                    .foregroundStyle(currentAccent)
                    .lineLimit(1).minimumScaleFactor(0.8)
                    .padding(.horizontal, 6)
                    .padding(.vertical, 2)
                    .background(currentAccent.opacity(0.16), in: Capsule())
            }
            Spacer(minLength: 3)
            if let next = entry.nextCountdown {
                if let day = entry.nextDayLabel {
                    Text(verbatim: day).font(.caption).foregroundStyle(secondary)
                } else if !showsCurrentBadge {
                    Text(entry.english ? "Next prayer" : "Næste bøn").font(.caption).foregroundStyle(secondary)
                }
                Text(verbatim: next.prayer.name)
                    .font(.headline).lineLimit(1).minimumScaleFactor(0.8)
                countdown(next.interval)
                    .font(.system(size: showsCurrentBadge ? 28 : 33, weight: .semibold, design: .rounded))
                    .foregroundStyle(accent)
                Spacer(minLength: 2)
            } else {
                Text(entry.moment == nil
                     ? (entry.english ? "Open Salah Times to update prayer times." : "Åbn Salah Times for at opdatere bedetiderne.")
                     : (entry.english ? "Next prayer time unavailable" : "Tid for næste bøn er ukendt"))
                    .font(.subheadline.weight(.medium)).fixedSize(horizontal: false, vertical: true)
                Spacer(minLength: 0)
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    private var content: some View {
        HStack(spacing: 15) {
            summary
            if family == .systemMedium, let moment = entry.moment {
                Rectangle().fill(secondary.opacity(0.25)).frame(width: 1)
                VStack(spacing: 0) {
                    ForEach(moment.rows, id: \.name) { row in
                        let isCurrent = moment.current?.isInDailyList == true && moment.current?.name == row.name
                        let time = row.time ?? "—"
                        HStack {
                            Text(verbatim: row.name)
                            Spacer(minLength: 4)
                            Text(verbatim: time).monospacedDigit()
                        }
                        .fontWeight(isCurrent ? .bold : .medium)
                        .foregroundStyle(isCurrent ? currentAccent : .white)
                        .padding(.horizontal, 4)
                        .frame(maxHeight: .infinity)
                        .background(isCurrent ? currentAccent.opacity(0.16) : .clear,
                                    in: RoundedRectangle(cornerRadius: 5))
                        .accessibilityElement(children: .combine)
                        .accessibilityLabel(Text(verbatim: isCurrent ? "\(currentLabel), \(time)" : "\(row.name), \(time)"))
                    }
                }
                .frame(maxWidth: .infinity)
                .font(.subheadline.weight(.medium))
                .lineLimit(1)
                .minimumScaleFactor(0.8)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .foregroundStyle(.white)
    }

    var body: some View {
        if family == .accessoryRectangular {
            if #available(iOS 17.0, *) {
                lockScreen.containerBackground(for: .widget) { Color.clear }
            } else {
                lockScreen
            }
        } else if #available(iOS 17.0, *) {
            content.containerBackground(for: .widget) { backdrop }
        } else {
            content.padding(14).background(backdrop)
        }
    }
}

@main
struct SalahPrayerWidget: Widget {
    var body: some WidgetConfiguration {
        StaticConfiguration(kind: "SalahPrayerWidget", provider: PrayerProvider()) { entry in
            // Check at render time: WidgetKit may prepare an entry in advance or render it late.
            PrayerFace(entry: entry.forDisplay(at: Date()))
        }
        .configurationDisplayName("Salah Times")
        .description("Prayer widget description")
        .supportedFamilies([.systemSmall, .systemMedium, .accessoryRectangular])
    }
}
