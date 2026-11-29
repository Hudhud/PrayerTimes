import Foundation

// The clock is deliberately near a city-day boundary. The precomputed transition
// list comes from the app's selected city, independent of the device's time zone.
let json = """
{"city":"Tokyo","english":true,"timeZoneId":"Asia/Tokyo","expires":500,
 "moments":[{"at":100,"next":{"name":"Isha","time":"00:05","starts":210},"rows":[{"name":"Isha","time":"00:05"}]},
            {"at":200,"current":{"name":"Maghrib","isInDailyList":false},"next":{"name":"Isha","time":"00:05","starts":210},"rows":[{"name":"Fajr","time":null}]},
            {"at":210,"current":{"name":"Fajr","isInDailyList":true},"next":null,"rows":[{"name":"Fajr","time":"05:00"}]}]}
"""
let snapshot = try JSONDecoder().decode(WidgetSnapshot.self, from: Data(json.utf8))
func date(_ second: Int) -> Date { Date(timeIntervalSince1970: Double(second)) }

let entries = snapshot.entries(from: date(150))
precondition(entries.map(\.date) == [date(150), date(200), date(210), date(500)])
// Older snapshots omit the current prayer but can still supply the next one.
precondition(entries[0].moment?.current == nil)
precondition(entries[0].nextCountdown?.prayer.time == "00:05")
precondition(entries[0].nextCountdown?.interval == date(100)...date(210))
precondition(entries[1].nextCountdown?.interval == date(200)...date(210))
// WidgetKit can render future entries ahead of time or evaluate an old entry late.
precondition(entries[1].forDisplay(at: date(150)).nextCountdown != nil)
precondition(entries[0].forDisplay(at: date(199)).nextCountdown != nil)
let newDay = entries[0].forDisplay(at: date(200))
precondition(newDay.moment?.current?.name == "Maghrib" && newDay.moment?.rows.first?.name == "Fajr")
precondition(newDay.nextCountdown?.interval.upperBound == date(210))
precondition(entries[1].forDisplay(at: date(210)).moment?.current?.name == "Fajr")
precondition(entries[1].forDisplay(at: date(210)).nextCountdown == nil)
precondition(entries[0].forDisplay(at: date(500)).moment == nil)
precondition(entries[1].moment?.current?.name == "Maghrib" && entries[1].moment?.current?.isInDailyList == false)
precondition(entries[1].moment?.rows.first?.name == "Fajr")
precondition(entries[1].moment?.rows.first?.time == nil)
precondition(entries[2].moment?.current?.name == "Fajr" && entries[2].moment?.current?.isInDailyList == true)
precondition(entries[2].nextCountdown == nil)
precondition(entries[3].moment == nil && entries[3].nextCountdown == nil && entries[3].english)
precondition(entries[3].nextCountdown == nil)
// A stale moment must not show a prayer whose start time has already arrived.
let staleEntry = PrayerEntry(date: date(210), city: snapshot.city, english: true, moment: entries[1].moment, timeZone: nil)
precondition(staleEntry.moment?.next != nil && staleEntry.nextCountdown == nil)
let expired = snapshot.entries(from: date(501))
precondition(expired.count == 1 && expired[0].date == date(501) && expired[0].moment == nil)
let boundary = snapshot.entries(from: date(210))
precondition(boundary.first?.moment?.next == nil && boundary.count == 2)
let beforeSchedule = snapshot.entries(from: date(50))
precondition(beforeSchedule[0].moment == nil && beforeSchedule[1].date == date(100))
let backwards = snapshot.entries(from: date(105))
precondition(backwards[0].nextCountdown?.prayer.name == "Isha")
precondition(backwards[0].nextCountdown?.interval == date(100)...date(210))
let danishJSON = json.replacingOccurrences(of: "\"english\":true", with: "\"english\":false")
let danish = try JSONDecoder().decode(WidgetSnapshot.self, from: Data(danishJSON.utf8))
precondition(danish.entries(from: date(150))[0].nextCountdown?.interval == date(100)...date(210))
let legacyJSON = json.replacingOccurrences(of: "\"timeZoneId\":\"Asia/Tokyo\",", with: "")
let legacy = try JSONDecoder().decode(WidgetSnapshot.self, from: Data(legacyJSON.utf8))
precondition(legacy.entries(from: date(150))[0].nextCountdown?.interval == date(100)...date(210))

// In Tokyo, midnight here is 15:00 UTC. Both the snapshot and Isha start are on the same UTC date.
let overnightJSON = """
{"city":"Tokyo","english":true,"timeZoneId":"Asia/Tokyo","expires":75000,
 "moments":[{"at":53940,"next":{"name":"Isha","time":"00:05","starts":54300},"rows":[]},
            {"at":54000,"next":{"name":"Isha","time":"00:05","starts":54300},"rows":[]},
            {"at":54300,"current":{"name":"Isha","isInDailyList":false},"next":{"name":"Fajr","time":"05:00","starts":72000},"rows":[]}]}
"""
let overnight = try JSONDecoder().decode(WidgetSnapshot.self, from: Data(overnightJSON.utf8))
let overnightEntries = overnight.entries(from: date(53940))
precondition(overnightEntries[0].forDisplay(at: date(53999)).nextDayLabel == "Tomorrow")
let justAfterMidnight = overnightEntries[0].forDisplay(at: date(54001))
precondition(justAfterMidnight.nextDayLabel == nil && justAfterMidnight.nextCountdown?.interval.upperBound == date(54300))
precondition(overnightEntries[1].nextCountdown?.prayer.name == "Isha" && overnightEntries[1].nextDayLabel == nil)
let afterIsha = overnightEntries[0].forDisplay(at: date(54301))
precondition(afterIsha.moment?.current?.name == "Isha" && afterIsha.nextCountdown?.prayer.name == "Fajr")
precondition(afterIsha.nextCountdown?.interval.upperBound == date(72000) && afterIsha.nextDayLabel == nil)
let legacyOvernightJSON = overnightJSON.replacingOccurrences(of: "\"timeZoneId\":\"Asia/Tokyo\",", with: "")
let legacyOvernight = try JSONDecoder().decode(WidgetSnapshot.self, from: Data(legacyOvernightJSON.utf8))
precondition(legacyOvernight.entries(from: date(53940))[0].nextDayLabel == nil)

let fajrJSON = """
{"city":"Tokyo","english":false,"timeZoneId":"Asia/Tokyo","expires":75000,
 "moments":[{"at":53940,"next":{"name":"Fajr","time":"05:00","starts":72000},"rows":[]}]}
"""
let fajr = try JSONDecoder().decode(WidgetSnapshot.self, from: Data(fajrJSON.utf8))
precondition(fajr.entries(from: date(53940))[0].nextDayLabel == "I morgen")
precondition(fajr.entries(from: date(54000))[0].nextDayLabel == nil)
// Even an incomplete snapshot must stop presenting the old prayer at its known deadline.
precondition(fajr.entries(from: date(53940))[0].forDisplay(at: date(72000)).moment == nil)
print("Widget timeline checks passed")

if let path = CommandLine.arguments.dropFirst().first {
    let data = try Data(contentsOf: URL(fileURLWithPath: path))
    let real = try JSONDecoder().decode(WidgetSnapshot.self, from: data)
    precondition(!real.city.isEmpty && !real.moments.isEmpty)
    precondition(real.timeZoneId.flatMap(TimeZone.init(identifier:)) != nil)
    precondition(zip(real.moments, real.moments.dropFirst()).allSatisfy { $0.at < $1.at })
    precondition(real.moments.allSatisfy { moment in
        moment.rows.map(\.name) == ["Fajr", "Dhuhr", "Asr", "Maghrib", "Isha"]
            && (moment.next.map { moment.at < $0.starts } ?? true)
    })
    let current = real.entries(from: Date())
    precondition(current[0].moment != nil && current.last?.moment == nil)
    // Render an old entry across every actual transition, including sunrise,
    // city midnight and changes of prayer in the host-generated timetable.
    let first = real.entries(from: Date(timeIntervalSince1970: real.moments[0].at))[0]
    for expected in real.moments {
        let rendered = first.forDisplay(at: Date(timeIntervalSince1970: expected.at))
        precondition(rendered.moment?.at == expected.at)
        precondition(rendered.moment?.current?.name == expected.current?.name)
        precondition(rendered.nextCountdown?.interval.upperBound.timeIntervalSince1970 == expected.next?.starts)
    }
    precondition(first.forDisplay(at: Date(timeIntervalSince1970: real.expires)).moment == nil)
    print("Decoded the shared snapshot for \(real.city) with \(real.moments.count) transitions")
}
