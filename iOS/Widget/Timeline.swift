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
    // Scheduled entries share the snapshot's immutable array. The rendered
    // view keeps just the selected moment.
    var snapshot: WidgetSnapshot? = nil

    func forDisplay(at renderDate: Date) -> PrayerEntry {
        guard let snapshot else { return self }
        let effectiveDate = max(date, renderDate)
        return PrayerEntry(date: effectiveDate, city: city, english: english,
                          moment: snapshot.moment(at: effectiveDate), timeZone: timeZone)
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

    fileprivate func moment(at date: Date) -> PrayerMoment? {
        let instant = date.timeIntervalSince1970
        guard instant < expires, let active = moments.last(where: { $0.at <= instant }) else { return nil }
        // A missing transition leaves the current prayer unknown after the last known deadline.
        if let next = active.next, next.starts <= instant { return nil }
        return active
    }

    func entries(from now: Date) -> [PrayerEntry] {
        let timeZone = timeZoneId.flatMap(TimeZone.init(identifier:))
        func entry(_ date: Date, _ moment: PrayerMoment?) -> PrayerEntry {
            PrayerEntry(date: date, city: city, english: english, moment: moment, timeZone: timeZone, snapshot: self)
        }
        let current = now.timeIntervalSince1970
        guard current < expires else { return [entry(now, nil)] }

        var result = [entry(now, moment(at: now))]
        for upcoming in moments where current < upcoming.at && upcoming.at < expires {
            result.append(entry(Date(timeIntervalSince1970: upcoming.at), upcoming))
        }
        result.append(entry(Date(timeIntervalSince1970: expires), nil))
        return result
    }
}
