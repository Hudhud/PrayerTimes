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

    var nextPrayer: NextPrayer? {
        guard let next = moment?.next, next.starts > date.timeIntervalSince1970 else {
            return nil
        }
        return next
    }
}

struct WidgetSnapshot: Decodable {
    let city: String
    let english: Bool
    let expires: TimeInterval
    let moments: [PrayerMoment]

    func entries(from now: Date) -> [PrayerEntry] {
        func entry(_ date: Date, _ moment: PrayerMoment?) -> PrayerEntry {
            PrayerEntry(date: date, city: city, english: english, moment: moment)
        }
        let current = now.timeIntervalSince1970
        guard current < expires else { return [entry(now, nil)] }

        var result = [entry(now, moments.last { $0.at <= current })]
        for moment in moments where current < moment.at && moment.at < expires {
            result.append(entry(Date(timeIntervalSince1970: moment.at), moment))
        }
        result.append(entry(Date(timeIntervalSince1970: expires), nil))
        return result
    }
}
