namespace Application.Calendars;

public static class PrayerStartSigns
{
    public static string Fajr(bool english) => english
        ? "Fajr begins at true dawn, when a band of light spreads along the eastern horizon. The timetable estimates this using the selected Fajr angle below the horizon before sunrise."
        : "Fajr indtræder ved det sande daggry, når et lysbånd breder sig langs den østlige horisont. I bønneplanen beregnes tidspunktet ud fra den valgte Fajr-vinkel under horisonten før solopgang.";

    public static string Maghrib(bool english) => english
        ? "Maghrib begins when the entire sun has disappeared below the western horizon. The timetable uses the calculated local sunset."
        : "Maghrib indtræder, når hele solskiven er forsvundet under den vestlige horisont. Bønneplanen bruger det beregnede tidspunkt for lokal solnedgang.";

    public static string Isha(bool english) => english
        ? "Isha begins when the evening twilight has faded from the western horizon. The timetable estimates this using the selected Isha angle below the horizon after sunset."
        : "Isha indtræder, når aftenskæret er forsvundet fra den vestlige horisont. I bønneplanen beregnes tidspunktet ud fra den valgte Isha-vinkel under horisonten efter solnedgang.";
}
