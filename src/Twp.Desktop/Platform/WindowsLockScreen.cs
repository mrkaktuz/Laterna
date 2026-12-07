using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Twp.Desktop.Platform;

/// <summary>
/// Windows 0.4.0: the lock screen picture through WinRT <c>Windows.System.UserProfile.LockScreen</c>, called over
/// plain COM (no 25 MB WinRT projection in Laterna.exe). Measured on the CI runners: an unpackaged process sets it with
/// <c>SetImageFileAsync</c> / <c>SetImageStreamAsync</c> (0.1–1.5 s), and setting a picture turns "Windows spotlight" off;
/// <c>UserProfilePersonalizationSettings.TrySetLockScreenImageAsync</c> refuses an unpackaged app. Every call runs on its
/// own short MTA thread with its own WinRT initialisation (never the UI thread).
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe partial class WindowsLockScreen
{
    private const string ClassId = "Windows.System.UserProfile.LockScreen";
    private static readonly Guid IidLockScreenStatics = new("3EE9D3AD-B607-40AE-B426-7631D9821269");
    private static readonly Guid IidAsyncInfo = new("00000036-0000-0000-C000-000000000046");
    private static readonly Guid IidStorageFileStatics = new("5984C710-DAF2-43C8-8BB4-A4D3EACFD03F");
    private const string StorageFileClass = "Windows.Storage.StorageFile";

    /// <summary>How long a set may take before it counts as failed (the spike: ≤ 1.5 s; a busy laptop more).</summary>
    internal static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Sets the lock screen picture from a file (<c>SetImageFileAsync</c>: Windows then names this file as the picture's
    /// origin, so <see cref="OriginalFileAsync"/> tells Laterna's picture from another one). Throws on failure (HRESULT kept).
    /// </summary>
    public static Task SetAsync(string path, CancellationToken ct = default) => OnMta(() => Set(path, ct), ct);

    /// <summary>The file Windows says the lock screen picture came from (a file: URI as a path), or null when not a file / unknown.</summary>
    public static Task<string?> OriginalFileAsync(CancellationToken ct = default) => OnMta(OriginalFile, ct);

    /// <summary>
    /// A policy of this PC forbids changing the lock screen (Group Policy / MDM: "Prevent changing lock screen" or a set
    /// lock screen image, machine or user). Read each time (cheap; an administrator may change it while Laterna runs).
    /// </summary>
    public static bool PolicyBlocks()
    {
        foreach (var root in new[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser })
        {
            try
            {
                using (var key = root.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\Personalization"))
                {
                    if (key is not null && (On(key.GetValue("NoChangingLockScreen")) || key.GetValue("LockScreenImage") is string { Length: > 0 })) return true;
                }
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        }
        // An MDM (Intune) lock screen image (PersonalizationCSP) wins over anything an app sets.
        try
        {
            using var csp = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\PersonalizationCSP");
            if (csp is not null && (On(csp.GetValue("LockScreenImageStatus")) || csp.GetValue("LockScreenImagePath") is string { Length: > 0 })) return true;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        return false;
    }

    /// <summary>A policy value that is "on": a non-zero DWORD / QWORD, or a string that reads as a non-zero number (not only DWORD).</summary>
    internal static bool On(object? value) => value switch
    {
        int i => i != 0,
        long l => l != 0,
        string str => long.TryParse(str.Trim(), out var n) ? n != 0 : str.Trim().Equals("true", StringComparison.OrdinalIgnoreCase),
        byte[] b => b.Any(x => x != 0),
        _ => false,
    };

    /// <summary>What Windows shows on the lock screen now, by the person's choice in Settings → Lock screen.</summary>
    public enum LockMode { Picture, Spotlight, Slideshow }

    /// <summary>"Windows spotlight" (ContentDeliveryManager\RotatingLockScreenEnabled) or a slideshow (Lock Screen\SlideshowEnabled) is on.</summary>
    public static LockMode Mode()
    {
        try
        {
            using (var cdm = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager"))
                if (On(cdm?.GetValue("RotatingLockScreenEnabled"))) return LockMode.Spotlight;
            using (var ls = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lock Screen"))
                if (On(ls?.GetValue("SlideshowEnabled"))) return LockMode.Slideshow;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        return LockMode.Picture;
    }

    private static void* Statics()
    {
        var hs = Hstring.Create(ClassId);
        try
        {
            var iid = IidLockScreenStatics;
            Check(RoGetActivationFactory(hs, &iid, out var factory), "activation");
            return factory;
        }
        finally { Hstring.Delete(hs); }
    }

    private static int Set(string path, CancellationToken ct)
    {
        var statics = Statics();
        void* file = null, action = null;
        try
        {
            file = StorageFile(path, ct);
            // ILockScreenStatics: 6 OriginalImageFile, 7 GetImageStream, 8 SetImageFileAsync, 9 SetImageStreamAsync.
            Check(((delegate* unmanaged[Stdcall]<void*, void*, void**, int>)Vtbl(statics)[8])(statics, file, &action), "set");
            Wait(action, "set", ct);
            CloseAsync(action);
            return 0;
        }
        finally
        {
            Release(action);
            Release(file);
            Release(statics);
        }
    }

    /// <summary><c>StorageFile.GetFileFromPathAsync</c>: the file as an <c>IStorageFile</c> (the runtime class's default interface).</summary>
    private static void* StorageFile(string path, CancellationToken ct)
    {
        var hs = Hstring.Create(StorageFileClass);
        void* statics = null, op = null;
        var hpath = Hstring.Create(path);
        try
        {
            var iid = IidStorageFileStatics;
            Check(RoGetActivationFactory(hs, &iid, out statics), "file activation");
            // IStorageFileStatics: 6 GetFileFromPathAsync.
            Check(((delegate* unmanaged[Stdcall]<void*, nint, void**, int>)Vtbl(statics)[6])(statics, hpath, &op), "file");
            Wait(op, "file", ct);
            void* file;
            // IAsyncOperation<T>: 6 put_Completed, 7 get_Completed, 8 GetResults.
            Check(((delegate* unmanaged[Stdcall]<void*, void**, int>)Vtbl(op)[8])(op, &file), "file result");
            CloseAsync(op);
            return file;
        }
        finally
        {
            Release(op);
            Release(statics);
            Hstring.Delete(hpath);
            Hstring.Delete(hs);
        }
    }

    /// <summary>IAsyncInfo.Close — after the results were read (the operation's resources go at once).</summary>
    private static void CloseAsync(void* async)
    {
        if (async is null) return;
        void* info = null;
        try
        {
            var infoIid = IidAsyncInfo;
            if (Query(async, &infoIid, &info) >= 0) ((delegate* unmanaged[Stdcall]<void*, int>)Vtbl(info)[10])(info);
        }
        finally { Release(info); }
    }

    /// <summary>Waits for a WinRT async action / operation by its IAsyncInfo (no completion handler to implement).</summary>
    private static void Wait(void* async, string step, CancellationToken ct)
    {
        void* info = null;
        try
        {
            var infoIid = IidAsyncInfo;
            Check(Query(async, &infoIid, &info), "async info");
            var until = Environment.TickCount64 + (long)Timeout.TotalMilliseconds;
            while (true)
            {
                int status;
                // IAsyncInfo: 6 Id, 7 Status, 8 ErrorCode, 9 Cancel, 10 Close.
                Check(((delegate* unmanaged[Stdcall]<void*, int*, int>)Vtbl(info)[7])(info, &status), "status");
                if (status == 1) return; // Completed
                if (status == 3) // Error
                {
                    int error;
                    ((delegate* unmanaged[Stdcall]<void*, int*, int>)Vtbl(info)[8])(info, &error);
                    throw new COMException($"Lock screen: {step} failed.", error);
                }
                if (status == 2) throw new OperationCanceledException($"Lock screen: {step} cancelled.");
                if (Environment.TickCount64 > until || ct.IsCancellationRequested)
                {
                    ((delegate* unmanaged[Stdcall]<void*, int>)Vtbl(info)[9])(info); // Cancel
                    ct.ThrowIfCancellationRequested();
                    throw new TimeoutException($"Lock screen: {step} did not finish.");
                }
                Thread.Sleep(25);
            }
        }
        finally { Release(info); } // Close only after the results were read (CloseAsync): Close before GetResults is E_ILLEGAL_METHOD_CALL
    }

    private static string? OriginalFile()
    {
        var statics = Statics();
        void* uri = null;
        try
        {
            Check(((delegate* unmanaged[Stdcall]<void*, void**, int>)Vtbl(statics)[6])(statics, &uri), "original");
            if (uri is null) return null;
            nint hs;
            // IUriRuntimeClass: 6 AbsoluteUri.
            Check(((delegate* unmanaged[Stdcall]<void*, nint*, int>)Vtbl(uri)[6])(uri, &hs), "uri");
            try
            {
                var text = Hstring.Read(hs);
                return Uri.TryCreate(text, UriKind.Absolute, out var u) && u.IsFile ? Path.GetFullPath(u.LocalPath) : null;
            }
            finally { Hstring.Delete(hs); }
        }
        finally
        {
            Release(uri);
            Release(statics);
        }
    }

    /// <summary>A WinRT call on its own MTA thread (WinRT initialised for it only), as a task.</summary>
    private static Task<T> OnMta<T>(Func<T> call, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var init = RoInitialize(1 /* RO_INIT_MULTITHREADED */);
            try { done.TrySetResult(call()); }
            catch (Exception ex) { done.TrySetException(ex); }
            finally { if (init >= 0) RoUninitialize(); }
        }) { IsBackground = true, Name = "Laterna lock screen" };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        return done.Task;
    }

    private static Task OnMta(Func<int> call, CancellationToken ct) => OnMta<int>(call, ct);

    private static void** Vtbl(void* obj) => *(void***)obj;

    private static int Query(void* obj, Guid* iid, void** result) => ((delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)Vtbl(obj)[0])(obj, iid, result);

    private static void Release(void* obj)
    {
        if (obj is not null) ((delegate* unmanaged[Stdcall]<void*, uint>)Vtbl(obj)[2])(obj);
    }

    private static void Check(int hr, string step)
    {
        if (hr < 0) throw new COMException($"Lock screen: {step} failed.", hr);
    }

    private static class Hstring
    {
        public static nint Create(string s)
        {
            fixed (char* p = s)
            {
                Check(WindowsCreateString(p, (uint)s.Length, out var hs), "string");
                return hs;
            }
        }

        public static string Read(nint hs)
        {
            uint length;
            var p = WindowsGetStringRawBuffer(hs, &length);
            return p is null ? "" : new string(p, 0, (int)length);
        }

        public static void Delete(nint hs)
        {
            if (hs != 0) WindowsDeleteString(hs);
        }
    }

    [LibraryImport("combase.dll")]
    private static partial int RoInitialize(int initType);

    [LibraryImport("combase.dll")]
    private static partial void RoUninitialize();

    [LibraryImport("combase.dll")]
    private static partial int RoGetActivationFactory(nint activatableClassId, Guid* iid, out void* factory);

    [LibraryImport("combase.dll")]
    private static partial int WindowsCreateString(char* source, uint length, out nint hstring);

    [LibraryImport("combase.dll")]
    private static partial int WindowsDeleteString(nint hstring);

    [LibraryImport("combase.dll")]
    private static partial char* WindowsGetStringRawBuffer(nint hstring, uint* length);

}
