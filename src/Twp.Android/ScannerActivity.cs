using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Hardware.Camera2;
using Android.Media;
using Android.OS;
using Android.Views;
using Android.Widget;
using Twp.Core;
using Twp.Core.Sharing;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;

namespace Twp.Android;

/// <summary>
/// 0.4.4: the QR scanner for «Отримати добірку» — the back camera's frames read on the phone (ZXing.Net,
/// no Google Play Services), never kept or sent; the camera is closed when the scanner closes or goes to the background.
/// The camera permission is asked here only. A mix's code → the import page (nothing is added there before «Додати»);
/// another code → a short note, scanning goes on; refused → a note and «Вставити посилання».
/// </summary>
[Activity(Exported = false, Theme = "@style/TwpTheme", ScreenOrientation = ScreenOrientation.Portrait)]
[global::Android.Runtime.Register("yydev.laterna.ScannerActivity")]
public sealed class ScannerActivity : Activity, TextureView.ISurfaceTextureListener
{
    private const int CameraRequest = 4401;
    private TextureView? _view;
    private TextView? _note;
    private CameraDevice? _camera;
    private CameraCaptureSession? _session;
    private ImageReader? _reader;
    private HandlerThread? _thread;
    private Handler? _handler;
    private int _busy;
    private long _notOursAt;
    private bool _done;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        var root = new FrameLayout(this);
        root.SetBackgroundColor(Color.Black);
        _view = new TextureView(this) { SurfaceTextureListener = this };
        root.AddView(_view, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        var column = new LinearLayout(this) { Orientation = global::Android.Widget.Orientation.Vertical };
        column.SetPadding(48, 96, 48, 96);
        var title = new TextView(this) { Text = Twp.App.T.Get("scan.title"), TextSize = 20 };
        title.SetTextColor(Color.White);
        var aim = new TextView(this) { Text = Twp.App.T.Get("scan.aim"), TextSize = 14 };
        aim.SetTextColor(Color.White);
        var priv = new TextView(this) { Text = Twp.App.T.Get("scan.private"), TextSize = 12 };
        priv.SetTextColor(Color.Argb(200, 255, 255, 255));
        _note = new TextView(this) { TextSize = 13, Visibility = ViewStates.Gone };
        _note.SetTextColor(Color.White);
        _note.SetBackgroundColor(Color.Argb(160, 0, 0, 0));
        _note.SetPadding(24, 12, 24, 12);
        var paste = new Button(this) { Text = Twp.App.T.Get("scan.paste") };
        paste.Click += (_, _) => { Finish(); Twp.App.AppHost.Current.RequestOpen("getmix"); };
        var close = new Button(this) { Text = Twp.App.T.Get("sh.close") };
        close.Click += (_, _) => Finish();
        foreach (var v in new View[] { title, aim, priv, _note, paste, close }) column.AddView(v);
        root.AddView(column, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Bottom));
        SetContentView(root);
        if (CheckSelfPermission(global::Android.Manifest.Permission.Camera) != Permission.Granted)
            RequestPermissions([global::Android.Manifest.Permission.Camera], CameraRequest);
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode != CameraRequest) return;
        if (grantResults.Length > 0 && grantResults[0] == Permission.Granted) { if (_view?.IsAvailable == true) Open(); }
        else ShowNote(Twp.App.T.Get("scan.deniedT") + "\n" + Twp.App.T.Get("scan.deniedB"), stay: true);
    }

    protected override void OnResume()
    {
        base.OnResume();
        _thread = new HandlerThread("Laterna scanner");
        _thread.Start();
        _handler = new Handler(_thread.Looper!);
        if (_view?.IsAvailable == true) Open();
    }

    protected override void OnPause()
    {
        Close(); // never kept on in the background
        _thread?.QuitSafely();
        _thread = null;
        _handler = null;
        base.OnPause();
    }

    public void OnSurfaceTextureAvailable(SurfaceTexture surface, int width, int height) => Open();
    public bool OnSurfaceTextureDestroyed(SurfaceTexture surface) { Close(); return true; }
    public void OnSurfaceTextureSizeChanged(SurfaceTexture surface, int width, int height) { }
    public void OnSurfaceTextureUpdated(SurfaceTexture surface) { }

    private void Open()
    {
        if (_camera is not null || _handler is null || CheckSelfPermission(global::Android.Manifest.Permission.Camera) != Permission.Granted) return;
        try
        {
            var manager = (CameraManager)GetSystemService(CameraService)!;
            var ids = manager.GetCameraIdList();
            var id = ids.FirstOrDefault(i => (manager.GetCameraCharacteristics(i).Get(CameraCharacteristics.LensFacing!) as Java.Lang.Integer)?.IntValue() == (int)LensFacing.Back)
                ?? ids.FirstOrDefault();
            if (id is null) { ShowNote(Twp.App.T.Get("scan.noCam"), stay: true); return; }
            _reader = ImageReader.NewInstance(1280, 720, ImageFormatType.Yuv420888, 2);
            _reader.SetOnImageAvailableListener(new Frames(this), _handler);
            manager.OpenCamera(id, new Opened(this), _handler);
        }
        catch (Exception ex) when (ex is CameraAccessException or Java.Lang.SecurityException or Java.Lang.IllegalArgumentException)
        {
            AppLog.Warn($"Scanner: the camera did not open ({ex.GetType().Name}).");
            ShowNote(Twp.App.T.Get("scan.noCam"), stay: true);
        }
    }

    private void Close()
    {
        try { _session?.Close(); } catch (Java.Lang.Exception) { }
        try { _camera?.Close(); } catch (Java.Lang.Exception) { }
        try { _reader?.Close(); } catch (Java.Lang.Exception) { }
        _session = null;
        _camera = null;
        _reader = null;
    }

    private void Started(CameraDevice camera)
    {
        _camera = camera;
        if (_view?.SurfaceTexture is not { } texture || _reader?.Surface is not { } frames) return;
        texture.SetDefaultBufferSize(1280, 720);
        var preview = new Surface(texture);
        var request = camera.CreateCaptureRequest(CameraTemplate.Preview);
        request.AddTarget(preview);
        request.AddTarget(frames);
        request.Set(CaptureRequest.ControlAfMode!, Java.Lang.Integer.ValueOf((int)ControlAFMode.ContinuousPicture));
#pragma warning disable CA1422 // the list form works on every API this app runs on
        camera.CreateCaptureSession([preview, frames], new Session(this, request.Build()), _handler);
#pragma warning restore CA1422
    }

    /// <summary>One frame at a time: its brightness plane read for a QR code (in memory only).</summary>
    private void Frame(ImageReader reader)
    {
        if (_done || Interlocked.Exchange(ref _busy, 1) == 1) return;
        Image? image = null;
        try
        {
            image = reader.AcquireLatestImage(); // may throw when the reader was closed meanwhile (OnPause)
            if (image is null) return;
            var plane = image.GetPlanes()![0];
            int w = image.Width, h = image.Height, stride = plane.RowStride;
            var buffer = plane.Buffer!;
            var row = new byte[stride];
            var y = new byte[w * h];
            for (var r = 0; r < h; r++)
            {
                buffer.Position(r * stride);
                buffer.Get(row, 0, Math.Min(stride, buffer.Remaining()));
                Buffer.BlockCopy(row, 0, y, r * w, w);
            }
            var source = new PlanarYUVLuminanceSource(y, w, h, 0, 0, w, h, false);
            var result = new QRCodeReader().decode(new BinaryBitmap(new HybridBinarizer(source)), new Dictionary<DecodeHintType, object> { [DecodeHintType.TRY_HARDER] = true });
            if (result?.Text is not { } text) return;
            if (MixLink.Decode(text) is null)
            {
                if (System.Environment.TickCount64 - _notOursAt > 3000) { _notOursAt = System.Environment.TickCount64; RunOnUiThread(() => ShowNote(Twp.App.T.Get("scan.notOurs"), stay: false)); }
                return;
            }
            _done = true;
            AppLog.Info("Scanner: a mix's code read."); // never its contents
            RunOnUiThread(() =>
            {
                try { (GetSystemService(VibratorManagerService) as VibratorManager)?.DefaultVibrator.Vibrate(VibrationEffect.CreateOneShot(20, VibrationEffect.DefaultAmplitude)); } catch (Java.Lang.Exception) { }
                Finish();
                Twp.App.AppHost.Current.RequestOpen("link:" + text);
            });
        }
        catch (Exception ex) when (ex is ReaderException or Java.Lang.Exception or InvalidOperationException) { }
        finally { image?.Close(); Volatile.Write(ref _busy, 0); }
    }

    private void ShowNote(string text, bool stay)
    {
        if (_note is null) return;
        _note.Text = text;
        _note.Visibility = ViewStates.Visible;
        if (!stay) _note.PostDelayed(() => _note.Visibility = ViewStates.Gone, 3000);
    }

    private sealed class Opened(ScannerActivity owner) : CameraDevice.StateCallback
    {
        public override void OnOpened(CameraDevice camera) => owner.Started(camera);
        public override void OnDisconnected(CameraDevice camera) { camera.Close(); owner._camera = null; }
        public override void OnError(CameraDevice camera, CameraError error) { camera.Close(); owner._camera = null; AppLog.Warn($"Scanner: camera error {error}."); }
    }

    private sealed class Session(ScannerActivity owner, CaptureRequest request) : CameraCaptureSession.StateCallback
    {
        public override void OnConfigured(CameraCaptureSession session)
        {
            owner._session = session;
            try { session.SetRepeatingRequest(request, null, owner._handler); }
            catch (Exception ex) when (ex is CameraAccessException or Java.Lang.IllegalStateException) { AppLog.Warn($"Scanner: preview not started ({ex.GetType().Name})."); }
        }
        public override void OnConfigureFailed(CameraCaptureSession session) => AppLog.Warn("Scanner: the camera session failed.");
    }

    private sealed class Frames(ScannerActivity owner) : Java.Lang.Object, ImageReader.IOnImageAvailableListener
    {
        public void OnImageAvailable(ImageReader? reader) { if (reader is not null) owner.Frame(reader); }
    }
}
