namespace QiGe;

internal sealed record AudioDevice(string Id,string Name);

// Keep the RCWs on the worker that opens this session. Reading devices never
// opens a playback/capture stream or instantiates the optional policy client.
internal sealed class WindowsAudio:IAudioEndpoints,IDisposable {
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class Enumerator {}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator {
        void EnumAudioEndpoints(int flow,uint state,out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow,int role,out IMMDevice device);
    }
    [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection {
        void GetCount(out uint count);
        void Item(uint index,out IMMDevice device);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice {
        void Activate(); // Unused vtable slot.
        void OpenPropertyStore(uint access,out IPropertyStore store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore {
        void GetCount();void GetAt();
        void GetValue(ref PropertyKey key,out PropVariant value);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey { public Guid Format; public uint Id; }
    [StructLayout(LayoutKind.Explicit,Size=24)]
    struct PropVariant {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public nint Data;
    }
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant value);

    // Windows has no public MMDevice setter. This specific IPolicyConfig IID
    // has ten slots between IUnknown and SetDefaultEndpoint. Do not call the
    // placeholder methods. If unavailable, let the caller report the HRESULT.
    [ComImport,Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    class PolicyClient {}
    [ComImport,Guid("F8679F50-850A-41CF-9C72-430F290290C8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig {
        void GetMixFormat();void GetDeviceFormat();void ResetDeviceFormat();void SetDeviceFormat();
        void GetProcessingPeriod();void SetProcessingPeriod();void GetShareMode();void SetShareMode();
        void GetPropertyValue();void SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id,int role);
    }

    IMMDeviceEnumerator? enumerator=(IMMDeviceEnumerator)new Enumerator();
    IMMDeviceEnumerator Reader=>enumerator??throw new ObjectDisposedException(nameof(WindowsAudio));
    IPolicyConfig? policy;

    static AudioDevice Describe(IMMDevice device){
        device.GetId(out var id);
        device.OpenPropertyStore(0,out var store); // STGM_READ
        try{
            var key=new PropertyKey{Format=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),Id=14};
            store.GetValue(ref key,out var value); // PKEY_Device_FriendlyName
            try{
                var name=value.Type==31?Marshal.PtrToStringUni(value.Data):null; // VT_LPWSTR
                return new AudioDevice(id,string.IsNullOrWhiteSpace(name)?id:name!);
            }finally{PropVariantClear(ref value);}
        }finally{Marshal.ReleaseComObject(store);}
    }

    public AudioDevice[] Devices(bool capture){
        Reader.EnumAudioEndpoints(capture?1:0,1,out var devices); // DEVICE_STATE_ACTIVE
        try{
            devices.GetCount(out var count);
            var result=new AudioDevice[count];
            for(uint i=0;i<count;i++){
                devices.Item(i,out var device);
                try{result[i]=Describe(device);}
                finally{Marshal.ReleaseComObject(device);}
            }
            return result;
        }finally{Marshal.ReleaseComObject(devices);}
    }

    public string Default(bool capture,int role){
        if((uint)role>2)throw new ArgumentOutOfRangeException(nameof(role));
        int hr=Reader.GetDefaultAudioEndpoint(capture?1:0,role,out var device);
        if(hr==unchecked((int)0x80070490))return ""; // E_NOTFOUND
        Marshal.ThrowExceptionForHR(hr);
        try{device.GetId(out var id);return id;}
        finally{Marshal.ReleaseComObject(device);}
    }

    public void Set(string id,int role){
        if(enumerator==null)throw new ObjectDisposedException(nameof(WindowsAudio));
        if((uint)role>2)throw new ArgumentOutOfRangeException(nameof(role));
        if(string.IsNullOrWhiteSpace(id)||id.IndexOf('\0')>=0)throw new ArgumentException(nameof(id));
        policy??=(IPolicyConfig)new PolicyClient();
        Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(id,role));
    }

    public void Dispose(){
        if(policy!=null){Marshal.ReleaseComObject(policy);policy=null;}
        if(enumerator!=null){Marshal.ReleaseComObject(enumerator);enumerator=null;}
    }
}
