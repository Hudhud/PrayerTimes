import Foundation

// The clock is deliberately near a city-day boundary. The precomputed transition
// list comes from the app's selected city, independent of the device's time zone.
let json = """
{"city":"København","english":true,"expires":500,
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
precondition(entries[0].nextPrayer?.time == "00:05")
precondition(entries[1].moment?.current?.name == "Maghrib" && entries[1].moment?.current?.isInDailyList == false)
precondition(entries[1].moment?.rows.first?.name == "Fajr")
precondition(entries[1].moment?.rows.first?.time == nil)
precondition(entries[2].moment?.current?.name == "Fajr" && entries[2].moment?.current?.isInDailyList == true)
precondition(entries[2].nextPrayer == nil)
precondition(entries[3].moment == nil && entries[3].nextPrayer == nil && entries[3].english)
// A stale moment must not show a prayer whose start time has already arrived.
let staleEntry = PrayerEntry(date: date(210), city: snapshot.city, english: true, moment: entries[1].moment)
precondition(staleEntry.moment?.next != nil && staleEntry.nextPrayer == nil)
let expired = snapshot.entries(from: date(501))
precondition(expired.count == 1 && expired[0].date == date(501) && expired[0].moment == nil)
let boundary = snapshot.entries(from: date(210))
precondition(boundary.first?.moment?.next == nil && boundary.count == 2)
let backwards = snapshot.entries(from: date(50))
precondition(backwards[0].moment == nil && backwards[1].date == date(100))
print("Widget timeline checks passed")

if let path = CommandLine.arguments.dropFirst().first {
    let data = try Data(contentsOf: URL(fileURLWithPath: path))
    let real = try JSONDecoder().decode(WidgetSnapshot.self, from: data)
    precondition(!real.city.isEmpty && !real.moments.isEmpty)
    precondition(zip(real.moments, real.moments.dropFirst()).allSatisfy { $0.at < $1.at })
    precondition(real.moments.allSatisfy { moment in
        moment.rows.map(\.name) == ["Fajr", "Dhuhr", "Asr", "Maghrib", "Isha"]
            && (moment.next.map { moment.at < $0.starts } ?? true)
    })
    let current = real.entries(from: Date())
    precondition(current[0].moment != nil && current.last?.moment == nil)
    print("Decoded the shared snapshot for \(real.city) with \(real.moments.count) transitions")
}
