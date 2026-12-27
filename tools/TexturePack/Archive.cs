using System.Runtime.InteropServices;

namespace MdlVisZF.Pack;

/// <summary>Read-only archive access. The caller supplies a trusted native library path.</summary>
internal sealed partial class Archive : IDisposable
{
    private delegate byte OpenMpq(IntPtr path, uint priority, uint flags, out IntPtr handle);
    private delegate byte OpenCasc(IntPtr path, uint locale, out IntPtr handle);
    private delegate byte FindMpq(IntPtr storage, [MarshalAs(UnmanagedType.LPUTF8Str)] string name,
        uint scope, out IntPtr file);
    private delegate byte FindCasc(IntPtr storage, [MarshalAs(UnmanagedType.LPUTF8Str)] string name,
        uint locale, uint flags, out IntPtr file);
    private delegate uint Size(IntPtr file, out uint high);
    private delegate byte ReadMpq(IntPtr file, [Out] byte[] bytes, uint count, out uint read, IntPtr overlapped);
    private delegate byte ReadCasc(IntPtr file, [Out] byte[] bytes, uint count, out uint read);
    private delegate byte Close(IntPtr handle);

    private IntPtr _lib, _storage;
    private readonly bool _casc;
    private readonly Close _closeStorage, _closeFile;
    private readonly Size _size;
    private readonly FindMpq? _mpq;
    private readonly FindCasc? _cas;
    private readonly ReadMpq? _readMpq;
    private readonly ReadCasc? _readCasc;

    private T Export<T>(string name) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(_lib, name));

    public Archive(bool casc, string library, string source, bool wideCasc = false)
    {
        _casc = casc;
        source = Path.GetFullPath(source);
        if (!(casc ? Directory.Exists(source) : File.Exists(source)))
            throw new IOException($"Missing local source: {source}");
        _lib = NativeLibrary.Load(Path.GetFullPath(library));
        try
        {
            _closeStorage = Export<Close>(casc ? "CascCloseStorage" : "SFileCloseArchive");
            _closeFile = Export<Close>(casc ? "CascCloseFile" : "SFileCloseFile");
            _size = Export<Size>(casc ? "CascGetFileSize" : "SFileGetFileSize");
            if (casc)
            {
                _cas = Export<FindCasc>("CascOpenFile");
                _readCasc = Export<ReadCasc>("CascReadFile");
            }
            else
            {
                _mpq = Export<FindMpq>("SFileOpenFileEx");
                _readMpq = Export<ReadMpq>("SFileReadFile");
            }

            // Upstream Windows DLL projects use Unicode StormLib and narrow CascLib.
            IntPtr path = OperatingSystem.IsWindows() && (!casc || wideCasc)
                ? Marshal.StringToHGlobalUni(source) : Marshal.StringToHGlobalAnsi(source);
            try
            {
                byte ok = casc ? Export<OpenCasc>("CascOpenStorage")(path, 0, out _storage)
                    : Export<OpenMpq>("SFileOpenArchive")(path, 0, 0x100, out _storage);
                if (ok == 0) throw new IOException($"Cannot open {source}.");
            }
            finally { Marshal.FreeHGlobal(path); }
        }
        catch { NativeLibrary.Free(_lib); throw; }
    }

    public byte[]? Read(string key, bool hd)
    {
        // CascLib TVFS mount points use colons. Also try flattened path layouts.
        string[] roots = !_casc ? [""] : hd
            ? ["war3.w3mod:_hd.w3mod:", @"war3.w3mod:_hd.w3mod\", @"war3.w3mod\_hd.w3mod\"]
            : ["war3.w3mod:", @"war3.w3mod\", ""];
        foreach (string root in roots)
        {
            string name = root + key.Replace('/', '\\');
            if (ReadExact(name, 33554432) is { } bytes) return bytes;
        }
        return null;
    }

    private bool OpenEntry(string name, out IntPtr file) =>
        (_casc ? _cas!(_storage, name, 0, 0, out file) : _mpq!(_storage, name, 0, out file)) != 0;

    internal byte[]? ReadExact(string name, int maximum)
    {
        if (!OpenEntry(name, out var file)) return null;
        try
        {
            uint size = _size(file, out uint high);
            if (high != 0 || size == 0 || size > maximum)
                throw new InvalidDataException($"Oversized or empty: {name}");
            var bytes = new byte[size];
            uint count;
            byte ok = _casc ? _readCasc!(file, bytes, size, out count) :
                _readMpq!(file, bytes, size, out count, IntPtr.Zero);
            if (ok == 0 || count != size) throw new IOException($"Incomplete read: {name}");
            return bytes;
        }
        finally { _closeFile(file); }
    }

    public void Dispose()
    {
        if (_lib == IntPtr.Zero) return;
        _closeStorage(_storage);
        NativeLibrary.Free(_lib);
        _lib = _storage = IntPtr.Zero;
    }
}
