// Accesso HID di basso livello su Windows (hid.dll / setupapi.dll), senza librerie esterne.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace F99ProManager
{
    public class HidDeviceInfo
    {
        public string Path;
        public ushort Vid;
        public ushort Pid;
        public ushort UsagePage;
        public ushort Usage;
        public int InputLen;
        public int OutputLen;
        public int FeatureLen;

        public override string ToString()
        {
            return string.Format("{0:X4}:{1:X4}  usage page {2:X4}  usage {3:X4}  input {4}  output {5}  feature {6}",
                Vid, Pid, UsagePage, Usage, InputLen, OutputLen, FeatureLen);
        }
    }

    internal static class Native
    {
        public const uint GENERIC_READ = 0x80000000;
        public const uint GENERIC_WRITE = 0x40000000;
        public const uint FILE_SHARE_READ = 1;
        public const uint FILE_SHARE_WRITE = 2;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        public const int DIGCF_PRESENT = 0x02;
        public const int DIGCF_DEVICEINTERFACE = 0x10;
        public const int ERROR_IO_PENDING = 997;
        public const int HIDP_STATUS_SUCCESS = 0x00110000;

        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        [DllImport("hid.dll")]
        public static extern void HidD_GetHidGuid(out Guid hidGuid);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES attributes);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr preparsed);

        [DllImport("hid.dll")]
        public static extern bool HidD_FreePreparsedData(IntPtr preparsed);

        [DllImport("hid.dll")]
        public static extern int HidP_GetCaps(IntPtr preparsed, out HIDP_CAPS caps);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buffer, int length);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetFeature(SafeFileHandle h, byte[] buffer, int length);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_FlushQueue(SafeFileHandle h);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, int flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData,
            ref Guid interfaceClassGuid, int memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet,
            ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr detailData, int detailDataSize,
            out int requiredSize, IntPtr deviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern SafeFileHandle CreateFile(string fileName, uint access, uint share, IntPtr security,
            uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadFile(SafeFileHandle h, IntPtr buffer, int toRead, IntPtr read, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool WriteFile(SafeFileHandle h, IntPtr buffer, int toWrite, IntPtr written, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetOverlappedResult(SafeFileHandle h, IntPtr overlapped, out int transferred, bool wait);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CancelIo(SafeFileHandle h);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr CreateEvent(IntPtr attributes, bool manualReset, bool initialState, string name);

        [DllImport("kernel32.dll")]
        public static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

        [DllImport("kernel32.dll")]
        public static extern bool CloseHandle(IntPtr handle);
    }

    public class HidDevice : IDisposable
    {
        private SafeFileHandle handle;
        private readonly bool overlapped;

        public HidDeviceInfo Info { get; private set; }

        private HidDevice(SafeFileHandle h, HidDeviceInfo info, bool overlapped)
        {
            handle = h;
            Info = info;
            this.overlapped = overlapped;
        }

        /// <summary>Elenca le interfacce HID presenti; vid/pid = 0 significa "qualsiasi".</summary>
        public static List<HidDeviceInfo> Enumerate(ushort vid, ushort pid)
        {
            var list = new List<HidDeviceInfo>();
            Guid guid;
            Native.HidD_GetHidGuid(out guid);
            IntPtr set = Native.SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero,
                Native.DIGCF_PRESENT | Native.DIGCF_DEVICEINTERFACE);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return list;
            try
            {
                for (int i = 0; i < 1024; i++)
                {
                    var data = new Native.SP_DEVICE_INTERFACE_DATA();
                    data.cbSize = Marshal.SizeOf(data);
                    if (!Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref data)) break;

                    int required;
                    Native.SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out required, IntPtr.Zero);
                    if (required <= 0) continue;
                    IntPtr buf = Marshal.AllocHGlobal(required);
                    try
                    {
                        // cbSize di SP_DEVICE_INTERFACE_DETAIL_DATA_W: 8 su 64 bit, 6 su 32 bit
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (!Native.SetupDiGetDeviceInterfaceDetail(set, ref data, buf, required, out required, IntPtr.Zero))
                            continue;
                        string path = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                        HidDeviceInfo info = Query(path);
                        if (info == null) continue;
                        if (vid != 0 && info.Vid != vid) continue;
                        if (pid != 0 && info.Pid != pid) continue;
                        list.Add(info);
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buf);
                    }
                }
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(set);
            }
            return list;
        }

        private static HidDeviceInfo Query(string path)
        {
            using (SafeFileHandle h = Native.CreateFile(path, 0, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return null;
                var attr = new Native.HIDD_ATTRIBUTES();
                attr.Size = Marshal.SizeOf(attr);
                if (!Native.HidD_GetAttributes(h, ref attr)) return null;

                var info = new HidDeviceInfo();
                info.Path = path;
                info.Vid = attr.VendorID;
                info.Pid = attr.ProductID;

                IntPtr pre;
                if (Native.HidD_GetPreparsedData(h, out pre))
                {
                    try
                    {
                        Native.HIDP_CAPS caps;
                        if (Native.HidP_GetCaps(pre, out caps) == Native.HIDP_STATUS_SUCCESS)
                        {
                            info.UsagePage = caps.UsagePage;
                            info.Usage = caps.Usage;
                            info.InputLen = caps.InputReportByteLength;
                            info.OutputLen = caps.OutputReportByteLength;
                            info.FeatureLen = caps.FeatureReportByteLength;
                        }
                    }
                    finally
                    {
                        Native.HidD_FreePreparsedData(pre);
                    }
                }
                return info;
            }
        }

        /// <summary>Apre l'interfaccia. overlapped = true per letture/scritture con timeout (2.4 GHz).</summary>
        public static HidDevice Open(HidDeviceInfo info, bool overlapped)
        {
            SafeFileHandle h = Native.CreateFile(info.Path, Native.GENERIC_READ | Native.GENERIC_WRITE,
                Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING,
                overlapped ? Native.FILE_FLAG_OVERLAPPED : 0, IntPtr.Zero);
            if (h.IsInvalid)
            {
                int err = Marshal.GetLastWin32Error();
                throw new AulaException("Impossibile aprire l'interfaccia HID (errore Windows " + err +
                    "). Chiudi il driver ufficiale AULA e riprova.");
            }
            return new HidDevice(h, info, overlapped);
        }

        public bool SetFeature(byte[] buffer)
        {
            return Native.HidD_SetFeature(handle, buffer, buffer.Length);
        }

        public bool GetFeature(byte[] buffer)
        {
            return Native.HidD_GetFeature(handle, buffer, buffer.Length);
        }

        public void Flush()
        {
            Native.HidD_FlushQueue(handle);
        }

        /// <summary>Legge un input report. Restituisce i byte letti, 0 in caso di timeout, -1 in caso di errore.</summary>
        public int Read(byte[] buffer, int timeoutMs)
        {
            return DoIo(true, buffer, timeoutMs);
        }

        /// <summary>Scrive un output report (via WriteFile, come hidapi).</summary>
        public bool Write(byte[] buffer, int timeoutMs)
        {
            return DoIo(false, buffer, timeoutMs) == buffer.Length;
        }

        private int DoIo(bool read, byte[] buffer, int timeoutMs)
        {
            if (!overlapped) throw new InvalidOperationException("Handle non aperto in modalità overlapped");
            IntPtr ev = Native.CreateEvent(IntPtr.Zero, true, false, null);
            IntPtr ov = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeOverlapped)));
            IntPtr mem = Marshal.AllocHGlobal(buffer.Length);
            try
            {
                var o = new NativeOverlapped();
                o.EventHandle = ev;
                Marshal.StructureToPtr(o, ov, false);
                if (!read) Marshal.Copy(buffer, 0, mem, buffer.Length);

                bool ok = read
                    ? Native.ReadFile(handle, mem, buffer.Length, IntPtr.Zero, ov)
                    : Native.WriteFile(handle, mem, buffer.Length, IntPtr.Zero, ov);
                int n;
                if (!ok)
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err != Native.ERROR_IO_PENDING) return -1;
                    uint w = Native.WaitForSingleObject(ev, (uint)timeoutMs);
                    if (w != 0)
                    {
                        Native.CancelIo(handle);
                        Native.GetOverlappedResult(handle, ov, out n, true);
                        return 0;
                    }
                }
                if (!Native.GetOverlappedResult(handle, ov, out n, true)) return -1;
                if (read && n > 0) Marshal.Copy(mem, buffer, 0, Math.Min(n, buffer.Length));
                return n;
            }
            finally
            {
                Marshal.FreeHGlobal(mem);
                Marshal.FreeHGlobal(ov);
                Native.CloseHandle(ev);
            }
        }

        public void Dispose()
        {
            if (handle != null)
            {
                handle.Dispose();
                handle = null;
            }
        }
    }
}
