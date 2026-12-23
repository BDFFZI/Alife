#if WINDOWS
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Alife.Client;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Alife.Function.DeskPet;

static class WindowsRecycleDrop
{
    public static bool IsDraggingOver(Rectangle bounds, Rectangle hitbox, float dpi)
    {
        if ((GetAsyncKeyState(1) & 0x8000) == 0) return false;
        Point cursor = Cursor.Position;
        return hitbox.Contains((int)Math.Floor(cursor.X / dpi - bounds.X), (int)Math.Floor(cursor.Y / dpi - bounds.Y));
    }

    public static Task AttachAsync(IAlifeWindow window, Action<string, byte[]?> recycled)
    {
        Form form = (Form)window;
        return form.InvokeAsync(() => {
            WebView2 view = form.Controls.OfType<WebView2>().Single();
            view.WebMessageReceived += OnMessage;
        });

        void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (e.TryGetWebMessageAsString() != "recycle" || e.AdditionalObjects is not [CoreWebView2File file]) return;
            string path = file.Path;
            // 在 WebView2 消息回调返回后再打开模态确认框。
            form.BeginInvoke(() => Confirm(form, path, recycled));
        }
    }

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);

    static void Confirm(Form form, string file, Action<string, byte[]?> recycled)
    {
        if (GetIdentity(file) is not { } identity)
        {
            MessageBox.Show(form, "仅支持本机固定 NTFS 卷上的普通文件。不处理系统位置、链接或网络文件。", "无法回收文件");
            return;
        }
        if (MessageBox.Show(form, $"移到 Windows 回收站？\n{file}", "确认回收文件",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK)
            return;
        using Bitmap? icon = GetFileIcon(file);
        using MemoryStream png = new();
        icon?.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        if (TryRecycle(file, form.Handle, identity))
            recycled(Path.GetFileName(file), icon is null ? null : png.ToArray());
        else MessageBox.Show(form, "无法安全移入回收站。未尝试永久删除。", "无法回收文件");
    }

    static Bitmap? GetFileIcon(string path)
    {
        const uint iconFlag = 0x100;
        if (SHGetFileInfo(path, 0, out ShellFileInfo info, (uint)Marshal.SizeOf<ShellFileInfo>(), iconFlag) == 0)
            return null;
        try
        {
            using Icon icon = Icon.FromHandle(info.Icon);
            return icon.ToBitmap();
        }
        finally { DestroyIcon(info.Icon); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ShellFileInfo
    {
        public nint Icon;
        public int Index;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern nuint SHGetFileInfo(string path, uint attributes, out ShellFileInfo info, uint size, uint flags);

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(nint icon);

    static bool IsEligible(string path)
    {
        try
        {
            if (path.Length < 4 || path[1] != ':' || path[2] != (char)92 ||
                path.Contains('*') || path.Contains('?') || path.AsSpan(2).Contains(':') ||
                string.Equals(path, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase) == false ||
                path.Split((char)92).Any(part => part.EndsWith('.') || part.EndsWith(' ')))
                return false;
            if (new DriveInfo(path[..3]).DriveType != DriveType.Fixed ||
                new DriveInfo(path[..3]).DriveFormat != "NTFS" || File.Exists(path) == false)
                return false;

            foreach (Environment.SpecialFolder folder in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles,
                Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData })
            {
                string protectedRoot = Environment.GetFolderPath(folder);
                if (protectedRoot.Length > 0 && path.StartsWith(
                    Path.TrimEndingDirectorySeparator(protectedRoot) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase)) return false;
            }
            if ((File.GetAttributes(path) & FileAttributes.System) != 0) return false;

            for (string? part = path; part is not null; part = Path.GetDirectoryName(part))
            {
                if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0 ||
                    string.Equals(Path.GetFileName(part), "$Recycle.Bin", StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            return true;
        }
        catch (Exception) { return false; }
    }

    readonly record struct FileIdentity(uint Volume, uint High, uint Low);
    static FileIdentity? GetIdentity(string path)
    {
        if (IsEligible(path) == false) return null;
        try
        {
            using Microsoft.Win32.SafeHandles.SafeFileHandle handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return GetFileInformationByHandle(handle, out HandleFileInfo info)
                ? new FileIdentity(info.VolumeSerialNumber, info.FileIndexHigh, info.FileIndexLow) : null;
        }
        catch (Exception) { return null; }
    }

    static bool TryRecycle(string path, nint window, FileIdentity identity)
    {
        if (GetIdentity(path) != identity) return false;
        IFileOperation? operation = null;
        IShellItem? item = null;
        try
        {
            Guid itemType = new("43826D1E-E718-42EE-BC55-A1E261C37BFE");
            Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path, 0, in itemType, out item));
            Type shellType = Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09"), true)!;
            operation = (IFileOperation)Activator.CreateInstance(shellType)!;
            operation.SetOwnerWindow(window);
            const uint RecycleOnDelete = 0x00080000, NoErrorUi = 0x0400, Silent = 0x0004,
                EarlyFailure = 0x00100000, NoCopyHooks = 0x00800000;
            operation.SetOperationFlags(RecycleOnDelete | NoErrorUi | Silent | EarlyFailure | NoCopyHooks);
            RecycleGuard guard = new(path, identity);
            operation.DeleteItem(item, guard);
            operation.PerformOperations();
            operation.GetAnyOperationsAborted(out bool aborted);
            return aborted == false && guard.Recycled;
        }
        catch (Exception) { return false; }
        finally
        {
            if (item is not null && Marshal.IsComObject(item)) Marshal.ReleaseComObject(item);
            if (operation is not null && Marshal.IsComObject(operation)) Marshal.ReleaseComObject(operation);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct HandleFileInfo
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
        public uint VolumeSerialNumber, SizeHigh, SizeLow, LinkCount, FileIndexHigh, FileIndexLow;
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle handle, out HandleFileInfo info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int SHCreateItemFromParsingName(string path, nint bindContext, in Guid iid,
        out IShellItem item);

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem { }

    // COM vtables: unused slots intentionally remain declared in their original order.
    [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperation
    {
        void Advise(); void Unadvise(); void SetOperationFlags(uint flags); void SetProgressMessage();
        void SetProgressDialog(); void SetProperties(); void SetOwnerWindow(nint window);
        void ApplyPropertiesToItem(); void ApplyPropertiesToItems(); void RenameItem(); void RenameItems();
        void MoveItem(); void MoveItems(); void CopyItem(); void CopyItems();
        void DeleteItem(IShellItem item,
            [MarshalAs(UnmanagedType.Interface)] IRecycleProgress sink);
        void DeleteItems(); void NewItem(); void PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }

    [ComVisible(true), Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IRecycleProgress
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int result);
        [PreserveSig] int PreRenameItem(uint flags, nint item, nint name);
        [PreserveSig] int PostRenameItem(uint flags, nint item, nint name, int hr, nint newItem);
        [PreserveSig] int PreMoveItem(uint flags, nint item, nint folder, nint name);
        [PreserveSig] int PostMoveItem(uint flags, nint item, nint folder, nint name, int hr, nint newItem);
        [PreserveSig] int PreCopyItem(uint flags, nint item, nint folder, nint name);
        [PreserveSig] int PostCopyItem(uint flags, nint item, nint folder, nint name, int hr, nint newItem);
        [PreserveSig] int PreDeleteItem(uint flags, nint item);
        [PreserveSig] int PostDeleteItem(uint flags, nint item, int hr, nint newItem);
        [PreserveSig] int PreNewItem(uint flags, nint folder, nint name);
        [PreserveSig] int PostNewItem(uint flags, nint folder, nint name, nint sourceName, uint attributes, int hr, nint newItem);
        [PreserveSig] int UpdateProgress(uint total, uint soFar);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    sealed class RecycleGuard(string path, FileIdentity identity) : IRecycleProgress
    {
        const int Abort = unchecked((int)0x80004004);
        public bool Recycled { get; private set; }
        public int StartOperations() => 0;
        public int FinishOperations(int result) => 0;
        public int PreRenameItem(uint f, nint i, nint n) => Abort;
        public int PostRenameItem(uint f, nint i, nint n, int h, nint p) => 0;
        public int PreMoveItem(uint f, nint i, nint d, nint n) => Abort;
        public int PostMoveItem(uint f, nint i, nint d, nint n, int h, nint p) => 0;
        public int PreCopyItem(uint f, nint i, nint d, nint n) => Abort;
        public int PostCopyItem(uint f, nint i, nint d, nint n, int h, nint p) => 0;
        public int PreDeleteItem(uint flags, nint item) => (flags & 0x80) == 0 || GetIdentity(path) != identity ? Abort : 0;
        public int PostDeleteItem(uint flags, nint item, int hr, nint newItem)
        {
            Recycled = hr >= 0 && newItem != 0 && (flags & 0x80) != 0;
            return 0;
        }
        public int PreNewItem(uint f, nint d, nint n) => Abort;
        public int PostNewItem(uint f, nint d, nint n, nint s, uint a, int h, nint p) => 0;
        public int UpdateProgress(uint t, uint s) => 0;
        public int ResetTimer() => 0;
        public int PauseTimer() => 0;
        public int ResumeTimer() => 0;
    }
}
#endif
