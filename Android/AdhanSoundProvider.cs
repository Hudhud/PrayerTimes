using Android.Content;
using Android.Database;
using Android.OS;
using Uri = Android.Net.Uri;

namespace SalahTimes.AndroidApp;

[ContentProvider(["${applicationId}.adhan"], Exported = true)]
public sealed class AdhanSoundProvider : ContentProvider
{
    internal const string ShortRecording = "adhan-alert.wav";
    internal const string FullRecording = "adhan-full.m4a";
    private readonly object extractionLock = new();
    private bool extracted;

    // The system persists this URI in the notification channel across app updates.
    internal static Uri SoundUri(Context context) => Uri.Parse($"content://{context.PackageName}.adhan/{ShortRecording}")!;

    internal static bool RecordingsAvailable(Context context)
    {
        try
        {
            using var clip = context.Assets!.OpenFd(ShortRecording);
            using var full = context.Assets.OpenFd(FullRecording);
            return clip is not null && full is not null;
        }
        catch (Java.IO.IOException)
        {
            return false;
        }
    }

    public override bool OnCreate() => true;

    public override string? GetType(Uri uri) => IsSoundUri(uri) ? "audio/wav" : null;

    public override Uri? Canonicalize(Uri uri) => IsSoundUri(uri) ? uri : null;

    public override Uri? Uncanonicalize(Uri uri) => Canonicalize(uri);

    public override ParcelFileDescriptor? OpenFile(Uri uri, string mode)
    {
        if (Context is not { } context || !IsSoundUri(uri) || mode != "r" ||
            context.CacheDir is not { AbsolutePath: { } cachePath })
        {
            throw new Java.IO.FileNotFoundException();
        }

        // An asset descriptor refers to the entire APK. Give the caller a file containing only the clip.
        var path = Path.Combine(cachePath, ShortRecording);
        lock (extractionLock)
        {
            if (!extracted || !File.Exists(path))
            {
                var temporary = path + ".tmp";
                try
                {
                    using var source = context.Assets!.Open(ShortRecording);
                    using (var copy = File.Create(temporary))
                    {
                        source.CopyTo(copy);
                    }
                    File.Move(temporary, path, overwrite: true);
                    extracted = true;
                }
                catch (IOException error)
                {
                    throw new Java.IO.FileNotFoundException(error.Message);
                }
            }

            using var clip = new Java.IO.File(path);
            return ParcelFileDescriptor.Open(clip, ParcelFileMode.ReadOnly);
        }
    }

    public override ICursor? Query(Uri uri, string[]? projection, string? selection, string[]? selectionArgs,
        string? sortOrder) => null;

    public override Uri? Insert(Uri uri, ContentValues? values) => throw new Java.Lang.UnsupportedOperationException();

    public override int Update(Uri uri, ContentValues? values, string? selection, string[]? selectionArgs) =>
        throw new Java.Lang.UnsupportedOperationException();

    public override int Delete(Uri uri, string? selection, string[]? selectionArgs) =>
        throw new Java.Lang.UnsupportedOperationException();

    private bool IsSoundUri(Uri uri)
    {
        if (Context is not { } context)
        {
            return false;
        }

        using var sound = SoundUri(context);
        return sound.Equals(uri);
    }
}
