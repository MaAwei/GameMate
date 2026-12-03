using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace GameMate
{
    public enum ERole
    {
        Console = 0,
        Multimedia = 1,
        Communications = 2
    }

    public class AudioDevice
    {
        public string Id;
        public string Name;

        public override string ToString()
        {
            return Name;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PROPERTYKEY
    {
        public Guid fmtid;
        public int pid;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    public struct PROPVARIANT
    {
        public ushort vt;
        public ushort wReserved1;
        public ushort wReserved2;
        public ushort wReserved3;
        public IntPtr p;
        public IntPtr p2;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorComObject
    {
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object interfacePtr);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PROPERTYKEY key);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
        [PreserveSig] int SetValue(ref PROPERTYKEY key, ref PROPVARIANT value);
        [PreserveSig] int Commit();
    }

    // Windows 7+ 未公开接口，用于设置默认音频端点
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, out IntPtr ppFormat);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, [MarshalAs(UnmanagedType.Bool)] bool bDefault, out IntPtr ppFormat);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pEndpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, [MarshalAs(UnmanagedType.Bool)] bool bDefault, out IntPtr pmftDefaultPeriod, out IntPtr pmftMinimumPeriod);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pmftPeriod);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, out IntPtr pMode);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr mode);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, [MarshalAs(UnmanagedType.Bool)] bool bFxStore, IntPtr key, out IntPtr pv);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, [MarshalAs(UnmanagedType.Bool)] bool bFxStore, IntPtr key, IntPtr pv);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, ERole role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, [MarshalAs(UnmanagedType.Bool)] bool bVisible);
    }

    public static class Audio
    {
        const int DEVICE_STATE_ACTIVE = 0x1;
        const int STGM_READ = 0;
        const int VT_LPWSTR = 31;

        static readonly Guid CLSID_PolicyConfigClient = new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9");
        static readonly PROPERTYKEY PKEY_Device_FriendlyName = new PROPERTYKEY
        {
            fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
            pid = 14
        };

        static IMMDeviceEnumerator _enumerator;

        static IMMDeviceEnumerator Enumerator()
        {
            if (_enumerator == null)
                _enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            return _enumerator;
        }

        public static List<AudioDevice> GetActiveDevices()
        {
            var result = new List<AudioDevice>();
            IMMDeviceCollection collection = null;
            try
            {
                int hr = Enumerator().EnumAudioEndpoints(0 /* eRender */, DEVICE_STATE_ACTIVE, out collection);
                if (hr != 0 || collection == null) return result;

                int count;
                if (collection.GetCount(out count) != 0) return result;

                for (int i = 0; i < count; i++)
                {
                    IMMDevice device = null;
                    try
                    {
                        if (collection.Item(i, out device) != 0 || device == null) continue;
                        string id;
                        if (device.GetId(out id) != 0 || string.IsNullOrEmpty(id)) continue;
                        string name = GetFriendlyName(device);
                        if (string.IsNullOrEmpty(name)) name = id;
                        result.Add(new AudioDevice { Id = id, Name = name });
                    }
                    finally
                    {
                        if (device != null) Marshal.ReleaseComObject(device);
                    }
                }
            }
            catch
            {
                // 设备枚举失败时返回已获取的结果
            }
            finally
            {
                if (collection != null) Marshal.ReleaseComObject(collection);
            }

            // 同名设备加序号，便于区分
            var used = new Dictionary<string, int>();
            foreach (var d in result)
            {
                int n;
                used.TryGetValue(d.Name, out n);
                n++;
                used[d.Name] = n;
                if (n > 1) d.Name = d.Name + " (" + n + ")";
            }

            result.Sort(delegate(AudioDevice a, AudioDevice b)
            {
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            return result;
        }

        static string GetFriendlyName(IMMDevice device)
        {
            IPropertyStore store = null;
            try
            {
                if (device.OpenPropertyStore(STGM_READ, out store) != 0 || store == null) return null;
                var key = PKEY_Device_FriendlyName;
                PROPVARIANT pv;
                if (store.GetValue(ref key, out pv) != 0) return null;
                string name = null;
                try
                {
                    if (pv.vt == VT_LPWSTR && pv.p != IntPtr.Zero)
                        name = Marshal.PtrToStringUni(pv.p);
                }
                finally
                {
                    Native.PropVariantClear(ref pv);
                }
                return name;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (store != null) Marshal.ReleaseComObject(store);
            }
        }

        public static string GetDefaultDeviceId()
        {
            IMMDevice device = null;
            try
            {
                if (Enumerator().GetDefaultAudioEndpoint(0, (int)ERole.Console, out device) != 0 || device == null) return null;
                string id;
                if (device.GetId(out id) != 0) return null;
                return id;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (device != null) Marshal.ReleaseComObject(device);
            }
        }

        public static string GetDeviceName(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) return null;
            IMMDevice device = null;
            try
            {
                if (Enumerator().GetDevice(deviceId, out device) != 0 || device == null) return null;
                return GetFriendlyName(device);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (device != null) Marshal.ReleaseComObject(device);
            }
        }

        public static bool SetDefault(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) return false;
            object obj = null;
            try
            {
                Type type = Type.GetTypeFromCLSID(CLSID_PolicyConfigClient);
                obj = Activator.CreateInstance(type);
                var policy = (IPolicyConfig)obj;

                // Console 成功即视为切换成功；同时把多媒体/通信设备一起切过去
                bool consoleOk = policy.SetDefaultEndpoint(deviceId, ERole.Console) == 0;
                policy.SetDefaultEndpoint(deviceId, ERole.Multimedia);
                policy.SetDefaultEndpoint(deviceId, ERole.Communications);
                return consoleOk;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (obj != null) Marshal.ReleaseComObject(obj);
            }
        }
    }
}
