using Android.Content;
using Android.Provider;

namespace Twp.Android.Platform;

/// <summary>
/// 0.3.0 (В5): "Save" — a copy of the original in the phone's pictures (Pictures/Laterna) through MediaStore: no storage
/// permission (Android 10+ lets an app add its own files there), a new entry each time (never over an older copy).
/// </summary>
internal static class AndroidGallery
{
    public static bool Save(Context context, string path, string name, string mime)
    {
        var resolver = context.ContentResolver!;
        using var values = new ContentValues();
        values.Put(MediaStore.IMediaColumns.DisplayName, name);
        values.Put(MediaStore.IMediaColumns.MimeType, mime);
        values.Put(MediaStore.IMediaColumns.RelativePath, global::Android.OS.Environment.DirectoryPictures + "/Laterna");
        values.Put(MediaStore.IMediaColumns.IsPending, 1);
        var uri = resolver.Insert(MediaStore.Images.Media.GetContentUri(MediaStore.VolumeExternalPrimary)!, values);
        if (uri is null) return false;
        try
        {
            using (var output = resolver.OpenOutputStream(uri) ?? throw new IOException("No stream."))
            using (var input = File.OpenRead(path))
                input.CopyTo(output);
            using var done = new ContentValues();
            done.Put(MediaStore.IMediaColumns.IsPending, 0);
            resolver.Update(uri, done, null, null);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Twp.Core.AppLog.Warn($"Picture not saved to the gallery ({ex.GetType().Name}).");
            try { resolver.Delete(uri, null, null); } catch (Exception e) when (e is not OutOfMemoryException) { }
            return false;
        }
    }
}
