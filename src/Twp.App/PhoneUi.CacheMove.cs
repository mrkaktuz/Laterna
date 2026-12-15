using Twp.Core.Engine;

namespace Twp.App;

/// <summary>Windows 0.4.1: the cache's confirmation, the toasts after a move, the default folder again.</summary>
internal sealed partial class PhoneUi
{
    /// <summary>«Перенести кеш?» — on «Перенести» the move starts (it goes on with the window closed).</summary>
    private void ConfirmCacheMove(string target, long size) =>
        ShowConfirm(T.Get("win.cacheMoveT"), T.Get("win.cacheMoveB", ("size", SizeText(size)), ("path", target)), T.Get("set.cancel"), T.Get("win.cacheMoveOk"),
            danger: false, () => _ = _app.MoveCacheAsync(target));

    private void OnCacheMoveEnded(CacheMoveResult result, string disk)
    {
        switch (result)
        {
            case CacheMoveResult.Moved or CacheMoveResult.MovedOldLeft: Shell.ShowToast(T.Get("win.cacheMoved", ("disk", disk))); break;
            case CacheMoveResult.Stopped: Shell.ShowToast(T.Get("win.cacheStopped")); break;
            // A failure is said under the folder's row (it stays until the next try).
        }
    }

    /// <summary>«Повернути типову теку»: nothing is deleted on the gone drive; the pictures come again.</summary>
    private void ResetCacheFolder()
    {
        _app.ResetCacheFolder();
        Shell.ShowToast(T.Get("win.cacheResetDone"));
    }
}
