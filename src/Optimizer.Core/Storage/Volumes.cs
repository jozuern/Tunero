using System.Runtime.InteropServices;

namespace Optimizer.Core.Storage;

public static partial class Volumes
{
    /// <summary>The serial number formatting gave the volume of this drive root; null when it cannot be read.</summary>
    public static unsafe uint? SerialNumber(string root)
    {
        uint serial;
        return GetVolumeInformationW(root.TrimEnd('\\') + "\\", null, 0, &serial, null, null, null, 0) && serial != 0 ? serial : null;
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool GetVolumeInformationW(string root, char* name, uint nameSize, uint* serial, uint* maxComponent, uint* flags, char* fileSystem, uint fileSystemSize);
}
