import Foundation

struct PrayerRow: Decodable {
    let name: String
    let time: String?
}

struct CurrentPrayer: Decodable {
    let name: String
    let isInDailyList: Bool
}

struct NextPrayer: Decodable {
    let name: String
    let time: String
    let starts: TimeInterval
}

struct PrayerMoment: Decodable {
    let at: TimeInterval
    let current: CurrentPrayer?
    let next: NextPrayer?
    let rows: [PrayerRow]
}

struct PrayerEntry {
    let date: Date
    let city: String?
    let english: Bool
    let moment: PrayerMoment?
    let timeZone: TimeZone?
    let validUntil: Date?

    func forDisplay(at renderDate: Date) -> PrayerEntry {
        guard let validUntil, renderDate >= validUntil else { return self }
        return PrayerEntry(date: date, city: city, english: english, moment: nil, timeZone: timeZone, validUntil: nil)
    }

    var nextCountdown: (prayer: NextPrayer, interval: ClosedRange<Date>)? {
        guard let moment, let next = moment.next, moment.at <= date.timeIntervalSince1970,
              next.starts > date.timeIntervalSince1970 else { return nil }
        let start = Date(timeIntervalSince1970: moment.at)
        let due = Date(timeIntervalSince1970: next.starts)
        return (next, start...due)
    }

    var nextDayLabel: String? {
        guard let timeZone, let countdown = nextCountdown else { return nil }
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = timeZone
        let due = countdown.interval.upperBound
        guard !calendar.isDate(due, inSameDayAs: date) else { return nil }
        return english ? "Tomorrow" : "I morgen"
    }
}

struct WidgetSnapshot: Decodable {
    let city: String
    let english: Bool
    let timeZoneId: String?
    let expires: TimeInterval
    let moments: [PrayerMoment]

    func entries(from now: Date) -> [PrayerEntry] {
        let timeZone = timeZoneId.flatMap(TimeZone.init(identifier:))
        func entry(_ date: Date, _ moment: PrayerMoment?, until end: Date? = nil) -> PrayerEntry {
            let prayerStart = moment?.next.map { Date(timeIntervalSince1970: $0.starts) }
            let validUntil = [end, prayerStart].compactMap { $0 }.min()
            return PrayerEntry(date: date, city: city, english: english, moment: moment,
                               timeZone: timeZone, validUntil: validUntil)
        }
        let current = now.timeIntervalSince1970
        guard current < expires else { return [entry(now, nil)] }

        var result: [PrayerEntry] = []
        var start = now
        var active = moments.last { $0.at <= current }
        for upcoming in moments where current < upcoming.at && upcoming.at < expires {
            let boundary = Date(timeIntervalSince1970: upcoming.at)
            result.append(entry(start, active, until: boundary))
            start = boundary
            active = upcoming
        }
        let expiry = Date(timeIntervalSince1970: expires)
        result.append(entry(start, active, until: expiry))
        result.append(entry(expiry, nil))
        return result
    }
}
