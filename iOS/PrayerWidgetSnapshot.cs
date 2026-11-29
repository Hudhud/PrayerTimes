using System.Runtime.InteropServices;
using System.Text.Json;
using Application.Calendars;
using Foundation;

namespace SalahTimes.iOS;

internal static class PrayerWidgetSnapshot
{
    private const string AppGroup = "group.dk.salahtimes.ios";
    private sealed record Selection(PrayerCity Place, TwilightAngles Angles, bool Hanafi, bool English, DateOnly Day);
    private static Selection? selection;
    private static CancellationTokenSource? pending;

    [DllImport("__Internal", EntryPoint = "salah_widget_reload")]
    private static extern void ReloadTimelines();

    // Scene, clock and settings events all arrive on the main thread.
    public static async Task RefreshAsync(PrayerAppState state, bool reloadUnchanged = false)
    {
        var requested = new Selection(state.Place, state.Angles, state.Hanafi, state.English, state.Today);
        if (selection == requested)
        {
            // WidgetKit can reuse the same schedule, but needs new entries after a clock change.
            if (reloadUnchanged && pending is null)
            {
                ReloadTimelines();
            }
            return;
        }
        using var container = NSFileManager.DefaultManager.GetContainerUrl(AppGroup);
        if (container?.Path is not { } directory) return;
        selection = requested;
        pending?.Cancel();
        using var source = new CancellationTokenSource();
        pending = source;
        var token = source.Token;
        var file = Path.Combine(directory, "prayer-widget-v1.json");
        var temporary = file + "." + Guid.NewGuid().ToString("N");
        try
        {
            await Task.Run(() =>
            {
                var data = WidgetSchedule.Build(requested.Place, requested.Angles, requested.Hanafi, requested.English,
                    requested.Day, token);
                using var stream = File.Create(temporary);
                JsonSerializer.Serialize(stream, data, WidgetJsonContext.Default.WidgetSchedule);
            }, token);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, file, overwrite: true);
            ReloadTimelines();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (pending == source) selection = null;
            Console.Error.WriteLine($"Prayer widget update failed: {error.Message}");
        }
        finally
        {
            if (pending == source) pending = null;
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
