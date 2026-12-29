using System.Runtime.InteropServices;
using System.Text;

namespace MdlVisZF.Pack;

internal sealed partial class Archive
{
    private delegate IntPtr First(IntPtr storage, [MarshalAs(UnmanagedType.LPUTF8Str)] string mask,
        IntPtr data, IntPtr listFile);
    private delegate byte Next(IntPtr search, IntPtr data);

    internal bool Contains(string name)
    {
        if (!OpenEntry(name, out var file)) return false;
        _closeFile(file);
        return true;
    }

    internal IEnumerable<string> Models(CancellationToken token) => Entries(".mdx", token);

    internal IEnumerable<string> Entries(string extension, CancellationToken token)
    {
        string prefix = _casc ? "Casc" : "SFile";
        var first = Export<First>(prefix + "FindFirstFile");
        var next = Export<Next>(prefix + "FindNextFile");
        var close = Export<Close>(prefix + "FindClose");
        // Both pinned ABIs begin with char name[MAX_PATH]. Leave space for
        // the trailing metadata without depending on its platform alignment.
        int capacity = OperatingSystem.IsWindows() ? 260 : 1024;
        var data = Marshal.AllocHGlobal(4096);
        var bytes = new byte[capacity];
        IntPtr search = IntPtr.Zero;
        try
        {
            search = first(_storage, "*" + extension, data, IntPtr.Zero);
            if (search == IntPtr.Zero || search == new IntPtr(-1)) yield break;
            do
            {
                token.ThrowIfCancellationRequested();
                Marshal.Copy(data, bytes, 0, capacity);
                int length = Array.IndexOf(bytes, (byte)0);
                if (length <= 0) continue;
                string name = Encoding.UTF8.GetString(bytes, 0, length);
                if (name.EndsWith(extension, StringComparison.OrdinalIgnoreCase) &&
                    !name.Contains('\uFFFD') && !name.Any(char.IsControl)) yield return name;
            } while (next(search, data) != 0);
        }
        finally
        {
            if (search != IntPtr.Zero && search != new IntPtr(-1)) close(search);
            Marshal.FreeHGlobal(data);
        }
    }
}
