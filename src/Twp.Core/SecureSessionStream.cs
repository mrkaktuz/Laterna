using Twp.Core.Abstractions;

namespace Twp.Core;

/// <summary>
/// Session store for the MTProto client. The client reads the whole session once at start, then
/// writes the whole session with a single Write() call each time it changes. Every write is
/// encrypted with <see cref="ISecretProtector"/> and replaces the file atomically.
/// </summary>
public sealed class SecureSessionStream : Stream
{
    private string _path;
    private readonly ISecretProtector _protector;
    private readonly MemoryStream _current;
    private readonly Lock _gate = new();
    private bool _closed;

    public SecureSessionStream(string path, ISecretProtector protector)
    {
        _path = path;
        _protector = protector;
        _current = new MemoryStream();
        if (File.Exists(path))
        {
            var bytes = ReadWithRetries(path); // IO errors (file briefly locked) propagate: the session is NOT given up
            try
            {
                var plain = protector.Unprotect(bytes);
                _current.Write(plain);
                _current.Position = 0;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException and not IOException)
            {
                // Corrupt file or encrypted for another user/machine: start with an empty session (new login). An
                // IOException from the protector (the key store not reachable now, e.g. right after a boot) propagates:
                // the session is kept and tried again later, never deleted.
                LoadFailed = true;
                _current.SetLength(0);
            }
        }
    }

    private static byte[] ReadWithRetries(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return File.ReadAllBytes(path); }
            catch (Exception ex) when (attempt < 3 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(200 * attempt); // e.g. an antivirus scans it at startup
            }
        }
    }

    /// <summary>True when an existing session file could not be decrypted.</summary>
    public bool LoadFailed { get; }

    public static void Delete(string path)
    {
        if (File.Exists(path)) File.Delete(path);
        var tmp = path + ".tmp";
        if (File.Exists(tmp)) File.Delete(tmp);
    }

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => true;
    public override long Length { get { lock (_gate) return _current.Length; } }

    public override long Position
    {
        get { lock (_gate) return _current.Position; }
        set { lock (_gate) _current.Position = value; }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        lock (_gate) return _current.Read(buffer, offset, count);
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        lock (_gate)
        {
            if (_closed) return; // late save after sign-out must not re-create the file
            _current.SetLength(0);
            _current.Write(buffer, offset, count);
            Save(_path, buffer.AsSpan(offset, count));
        }
    }

    /// <summary>
    /// A finished sign-in: the session (so far in the "pending" file) moves to <paramref name="path"/> and is saved there
    /// from now on. An unfinished QR sign-in therefore never leaves a file that looks like a signed-in session.
    /// </summary>
    public void Promote(string path)
    {
        lock (_gate)
        {
            if (_closed || path == _path) return;
            Save(path, _current.ToArray());
            var old = _path;
            _path = path;
            Delete(old);
        }
    }

    private void Save(string path, ReadOnlySpan<byte> plain)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        var encrypted = _protector.Protect(plain);
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        {
            fs.Write(encrypted);
            fs.Flush(flushToDisk: true); // survive power loss before the rename
        }
        File.Move(tmp, path, overwrite: true);
    }

    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) { lock (_gate) return _current.Seek(offset, origin); }
    public override void SetLength(long value) { lock (_gate) _current.SetLength(value); }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            lock (_gate)
            {
                _closed = true;
                _current.Dispose();
            }
        base.Dispose(disposing);
    }
}
