using System.Runtime.InteropServices;

namespace Barcraft.Core;

/// <summary>A file or folder an app used recently, as its taskbar jump list shows it.</summary>
public sealed record RecentItem(string Name, string Path, bool IsFileSystem);

/// <summary>
/// Reads the recent and frequent items of an app's jump list through the shell
/// (IApplicationDocumentLists), the same lists the Windows taskbar shows on right-click.
/// The app's own tasks ("New window" ...) are not readable through any public API.
/// </summary>
public static class JumpList
{
    const int ADLT_RECENT = 0, ADLT_FREQUENT = 1;
    const uint SIGDN_NORMALDISPLAY = 0, SIGDN_DESKTOPABSOLUTEPARSING = 0x80028000, SIGDN_FILESYSPATH = 0x80058000;

    /// <summary>Recent items for the app ID, or for the program file when the app has no explicit ID.</summary>
    public static List<RecentItem> Recent(string? appId, string? exePath, int max = 10)
    {
        foreach (string id in CandidateIds(appId, exePath))
        {
            List<RecentItem> items = Read(id, ADLT_RECENT, max);
            if (items.Count == 0) items = Read(id, ADLT_FREQUENT, max);
            if (items.Count > 0) return items;
        }
        return [];
    }

    /// <summary>
    /// An app without an explicit AppUserModelID is known to the shell by its program path, with
    /// the start of the path written as a known-folder GUID ("{6D809377-...}\App\app.exe").
    /// </summary>
    static IEnumerable<string> CandidateIds(string? appId, string? exePath)
    {
        if (!string.IsNullOrWhiteSpace(appId)) yield return appId;
        if (string.IsNullOrWhiteSpace(exePath) || !exePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) yield break;
        if (Path.GetFileName(exePath).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase))
        {
            yield return "Microsoft.Windows.Explorer";
            yield break;
        }
        foreach ((Environment.SpecialFolder folder, string guid) in KnownFolders)
        {
            string root = Environment.GetFolderPath(folder);
            if (root.Length > 0 && exePath.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
            {
                yield return guid + exePath[root.TrimEnd('\\').Length..];
                break;
            }
        }
        yield return exePath;
    }

    // most specific first: System32 lies inside Windows, Local AppData inside the user profile
    static readonly (Environment.SpecialFolder, string)[] KnownFolders =
    [
        (Environment.SpecialFolder.System, "{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}"),
        (Environment.SpecialFolder.SystemX86, "{D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27}"),
        (Environment.SpecialFolder.Windows, "{F38BF404-1D43-42F2-9305-67DE0B28FC23}"),
        (Environment.SpecialFolder.ProgramFiles, "{6D809377-6AF0-444B-8957-A3773F02200E}"),
        (Environment.SpecialFolder.ProgramFilesX86, "{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}"),
        (Environment.SpecialFolder.LocalApplicationData, "{F1B32785-6FBA-4FCF-9D55-7B8E7F157091}"),
        (Environment.SpecialFolder.ApplicationData, "{3EB685DB-65F9-4CF6-A03A-E3EF65729F3D}"),
        (Environment.SpecialFolder.UserProfile, "{5E6C858F-0E22-4760-9AFE-EA3317B67173}"),
    ];

    static List<RecentItem> Read(string appId, int listType, int max)
    {
        var result = new List<RecentItem>();
        object? lists = null, array = null;
        try
        {
            lists = new ApplicationDocumentLists();
            var adl = (IApplicationDocumentLists)lists;
            adl.SetAppID(appId);
            Guid iidArray = typeof(IObjectArray).GUID;
            if (adl.GetList(listType, (uint)max, ref iidArray, out array) != 0 || array is not IObjectArray items) return result;
            items.GetCount(out uint count);
            Guid iidItem = typeof(IShellItem).GUID;
            for (uint i = 0; i < count && result.Count < max; i++)
            {
                object? o = null;
                try
                {
                    if (items.GetAt(i, ref iidItem, out o) != 0 || o is not IShellItem item) continue; // e.g. a link, not a document
                    string name = DisplayName(item, SIGDN_NORMALDISPLAY) ?? "";
                    string? file = DisplayName(item, SIGDN_FILESYSPATH);
                    string? parsing = file ?? DisplayName(item, SIGDN_DESKTOPABSOLUTEPARSING);
                    if (parsing == null || name.Length == 0) continue;
                    result.Add(new RecentItem(name, parsing, file != null));
                }
                catch { }
                finally { Release(o); }
            }
        }
        catch { }
        finally
        {
            Release(array);
            Release(lists);
        }
        return result;
    }

    static string? DisplayName(IShellItem item, uint sigdn)
    {
        if (item.GetDisplayName(sigdn, out IntPtr p) != 0 || p == IntPtr.Zero) return null;
        try { return Marshal.PtrToStringUni(p); }
        finally { Marshal.FreeCoTaskMem(p); }
    }

    static void Release(object? o)
    {
        if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o);
    }

    [ComImport, Guid("86bec222-30f2-47e0-9f25-60d11cd75c28")]
    class ApplicationDocumentLists { }

    [ComImport, Guid("3c594f9f-9f30-47a1-979a-c9e83d3d0a06"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IApplicationDocumentLists
    {
        void SetAppID([MarshalAs(UnmanagedType.LPWStr)] string appId);
        [PreserveSig] int GetList(int listType, uint itemsDesired, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
    }

    [ComImport, Guid("92CA9DCD-5622-4bba-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IObjectArray
    {
        void GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
        void GetParent(out IShellItem parent);
        [PreserveSig] int GetDisplayName(uint sigdnName, out IntPtr name);
        void GetAttributes(uint mask, out uint attribs);
        void Compare(IShellItem other, uint hint, out int order);
    }
}
