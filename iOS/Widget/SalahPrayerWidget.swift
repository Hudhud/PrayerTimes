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
        return [PrayerEntry(date: now, city: nil, english: systemEnglish, moment: nil)]
    }

    func placeholder(in context: Context) -> PrayerEntry {
        let now = Date()
        let rows = [("Fajr", "05:32"), ("Dhuhr", "12:18"), ("Asr", "15:06"),
                    ("Maghrib", "17:41"), ("Isha", "19:08")].map { PrayerRow(name: $0.0, time: $0.1) }
        let next = NextPrayer(name: "Asr", time: "15:06", starts: now.addingTimeInterval(2200).timeIntervalSince1970)
        return PrayerEntry(date: now, city: "København", english: systemEnglish,
                          moment: PrayerMoment(at: now.timeIntervalSince1970, current: "Dhuhr", next: next, rows: rows))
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
    private let backdrop = LinearGradient(colors: [Color(red: 0.14, green: 0.26, blue: 0.24),
                                                   Color(red: 0.07, green: 0.13, blue: 0.15)],
                                          startPoint: .topLeading, endPoint: .bottomTrailing)

    private var lockScreen: some View {
        VStack(alignment: .leading, spacing: 2) {
            if let moment = entry.moment {
                Text(verbatim: "\(entry.english ? "Now" : "Nu") · \(moment.current ?? "—")")
                    .font(.caption.weight(.semibold))
                    .foregroundStyle(.secondary)
                if let next = entry.nextPrayer {
                    HStack(spacing: 4) {
                        Text(verbatim: "\(next.name) \(entry.english ? "in" : "om")")
                            .layoutPriority(1)
                        Text(timerInterval: entry.date...Date(timeIntervalSince1970: next.starts), countsDown: true)
                            .monospacedDigit()
                    }
                    .font(.subheadline.weight(.semibold))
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
        VStack(alignment: .leading, spacing: 3) {
            Label(entry.city ?? "Salah Times", systemImage: "location.fill")
                .font(.caption.weight(.semibold)).foregroundStyle(secondary)
                .lineLimit(1).minimumScaleFactor(0.8)
            Spacer(minLength: 3)
            if let next = entry.nextPrayer {
                Text(entry.english ? "Next prayer" : "Næste bøn")
                    .font(.caption).foregroundStyle(secondary)
                Text(verbatim: next.name)
                    .font(.headline).lineLimit(1).minimumScaleFactor(0.8)
                Text(verbatim: next.time)
                    .font(.system(size: 33, weight: .semibold, design: .rounded)).monospacedDigit()
                    .lineLimit(1).minimumScaleFactor(0.7)
                Spacer(minLength: 2)
                HStack(spacing: 5) {
                    Image(systemName: "timer").accessibilityHidden(true)
                    Text(timerInterval: entry.date...Date(timeIntervalSince1970: next.starts), countsDown: true)
                        .monospacedDigit()
                }
                .font(.caption.weight(.semibold)).foregroundStyle(accent)
                .accessibilityLabel(entry.english ? "Time remaining" : "Tid tilbage")
                .accessibilityValue(Text(timerInterval: entry.date...Date(timeIntervalSince1970: next.starts), countsDown: true))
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
                        HStack {
                            Text(verbatim: row.name)
                            Spacer(minLength: 4)
                            Text(verbatim: row.time ?? "—").monospacedDigit()
                        }
                        .frame(maxHeight: .infinity)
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
            PrayerFace(entry: entry)
        }
        .configurationDisplayName("Salah Times")
        .description("Prayer widget description")
        .supportedFamilies([.systemSmall, .systemMedium, .accessoryRectangular])
    }
}
