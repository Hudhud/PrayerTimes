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

    var asOfLabel: String? {
        guard moment != nil else { return nil }
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: english ? "en_GB" : "da_DK")
        formatter.timeZone = timeZone ?? TimeZone(secondsFromGMT: 0)
        formatter.dateFormat = english ? "dd/MM/yyyy HH:mm" : "dd.MM.yyyy HH:mm"
        let prefix = english ? "As of" : "Pr."
        let suffix = timeZone == nil ? " UTC" : ""
        return "\(prefix) \(formatter.string(from: date))\(suffix)"
    }

    var nextPrayer: NextPrayer? {
        guard let next = moment?.next, next.starts > date.timeIntervalSince1970 else {
            return nil
        }
        return next
    }

    var nextDayLabel: String? {
        guard let timeZone, let next = nextPrayer else { return nil }
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = timeZone
        let due = Date(timeIntervalSince1970: next.starts)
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
        func entry(_ date: Date, _ moment: PrayerMoment?) -> PrayerEntry {
            PrayerEntry(date: date, city: city, english: english, moment: moment, timeZone: timeZone)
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
