using System.Text.Json;
using System.Text.Json.Serialization;
namespace QiGe;

// Endpoint IDs belong to this computer, independently of any imported layout.
internal sealed record AudioPreset {
    public string Name {get;init;}="";
    public string Key {get;init;}="";
    public AudioDevice? Output {get;init;}
    public AudioDevice? Input {get;init;}
    [JsonIgnore] internal bool Assigned=>Output!=null||Input!=null;
}
internal sealed record AudioOptions {
    internal static string FileName=>Path.Combine(Store.Dir,"audio.json");
    const int CurrentVersion=2,MaxPresets=0xBFFF-100;
    public int Version {get;init;}=CurrentVersion;
    public bool Enabled {get;init;}=true;
    public AudioPreset[] Presets {get;init;}=new[]{
        new AudioPreset{Name="耳机",Key="Left"},new AudioPreset{Name="音箱",Key="Right"},
        new AudioPreset{Name="显示器",Key="Up"}
    };
    internal AudioOptions Change(int index,AudioPreset item){
        var updated=(AudioPreset[])Presets.Clone();
        updated[index]=item;
        return (this with{Presets=updated}).Validate();
    }
    internal AudioOptions Add(){
        if(Presets.Length>=MaxPresets)throw new InvalidDataException("音频方案数量已达上限。");
        var names=new HashSet<string>(Presets.Select(p=>p.Name.Trim()));
        int n=1;
        while(names.Contains($"方案 {n}"))n++;
        var item=new AudioPreset{Name=$"方案 {n}"};
        return (this with{Presets=Presets.Concat(new[]{item}).ToArray()}).Validate();
    }
    internal AudioOptions Remove(int index){
        if((uint)index>=(uint)Presets.Length)throw new ArgumentOutOfRangeException(nameof(index));
        return (this with{Presets=Presets.Where((_,i)=>i!=index).ToArray()}).Validate();
    }
    internal AudioOptions Validate(){
        if(Version!=CurrentVersion)throw new InvalidDataException("音频方案版本不受支持。");
        if(Presets==null||Presets.Length>MaxPresets)throw new InvalidDataException("音频方案数量不正确。");
        var used=new HashSet<AudioShortcut>();
        foreach(var p in Presets){
            if(p==null||string.IsNullOrWhiteSpace(p.Name)||p.Name.Length>32||p.Key==null)
                throw new InvalidDataException("音频方案名称或快捷键无效。");
            if(p.Key!=""&&!used.Add(AudioShortcut.Parse(p.Key)))
                throw new InvalidDataException("快捷键已分配给其他音频方案，请先更改那个方案的快捷键。");
            foreach(var d in new[]{p.Output,p.Input})
                if(d!=null&&(string.IsNullOrWhiteSpace(d.Id)||string.IsNullOrWhiteSpace(d.Name)))
                    throw new InvalidDataException("音频设备信息不完整。");
        }
        return this;
    }
    AudioOptions Upgrade(){
        if(Presets is not {Length:4}||Presets.Any(p=>p==null))
            throw new InvalidDataException("旧版音频方案不完整。");
        int count=Presets[3] is {Name:"自定义",Key:"Down",Assigned:false}?3:4;
        var items=Presets.Take(count).ToArray();
        // Old files permitted unused slots to share an active shortcut.
        // Keep the working binding and leave only conflicting idle slots unbound.
        var reserved=new HashSet<string>(items.Where(p=>p.Assigned).Select(p=>p.Key));
        for(int i=0;i<items.Length;i++){
            var p=items[i];
            if(!p.Assigned&&!string.IsNullOrEmpty(p.Key)&&!reserved.Add(p.Key))
                items[i]=p with{Key=""};
        }
        return this with{Version=CurrentVersion,Presets=items};
    }
    internal static AudioOptions Load(){
        if(!File.Exists(FileName))return new();
        using var json=JsonDocument.Parse(File.ReadAllText(FileName));
        var options=json.RootElement.Deserialize<AudioOptions>(Store.Json)??throw new InvalidDataException("音频方案文件为空。");
        if(!json.RootElement.TryGetProperty(nameof(Version),out _)||options.Version==1)options=options.Upgrade();
        return options.Validate();
    }
    internal void Save()=>Store.WriteText(FileName,JsonSerializer.Serialize(Validate(),Store.Json));
}

internal interface IAudioEndpoints {
    AudioDevice[] Devices(bool capture);
    string Default(bool capture,int role);
    void Set(string id,int role);
}

internal sealed record AudioState(AudioDevice[] Outputs,AudioDevice[] Inputs,string[] Playback,string[] Recording){
    internal static readonly AudioState Empty=new(Array.Empty<AudioDevice>(),Array.Empty<AudioDevice>(),
        new[]{"","",""},new[]{"","",""});
    internal static AudioState Read(IAudioEndpoints api)=>new(api.Devices(false),api.Devices(true),
        Defaults(api,false),Defaults(api,true));
    static string[] Defaults(IAudioEndpoints api,bool capture)=>new[]{api.Default(capture,0),api.Default(capture,1),api.Default(capture,2)};
    internal static bool Same(string a,string b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    internal static AudioDevice? Find(AudioDevice[] devices,string id)=>devices.FirstOrDefault(d=>Same(d.Id,id));
    internal bool Active(AudioPreset p)=>p.Assigned&&(p.Output==null||Playback.All(id=>Same(id,p.Output.Id)))&&
        (p.Input==null||Recording.All(id=>Same(id,p.Input.Id)));
    internal string Current(bool capture){
        var devices=capture?Inputs:Outputs;
        var ids=capture?Recording:Playback;
        string Name(int role)=>Find(devices,ids[role])?.Name??"无默认设备";
        var text=Name(1);
        if(!Same(ids[0],ids[1]))text+="   系统 · "+Name(0);
        if(!Same(ids[2],ids[1]))text+="   通信 · "+Name(2);
        return text;
    }
    // Preflight both directions before changing any role. A null direction
    // means keep all its roles, including a separate communications device.
    internal static AudioState Apply(IAudioEndpoints api,AudioPreset preset){
        var before=Read(api);
        if(!preset.Assigned)throw new InvalidOperationException("请先选择扬声器或麦克风。");
        var changes=new List<(bool capture,string target,string[] old)>();
        void Plan(bool capture,AudioDevice? device){
            if(device==null)return;
            var live=Find(capture?before.Inputs:before.Outputs,device.Id);
            if(live==null)throw new InvalidOperationException($"设备未连接 · {device.Name}");
            var old=capture?before.Recording:before.Playback;
            if(!old.All(id=>Same(id,live.Id)))changes.Add((capture,live.Id,old));
        }
        Plan(false,preset.Output);Plan(true,preset.Input);
        if(changes.Count==0)return before;
        int started=0;
        try{
            foreach(var change in changes){
                started++;
                // Console, multimedia and communications may be linked by Windows.
                for(int role=0;role<3;role++)api.Set(change.target,role);
            }
            for(int i=0;i<6;i++){
                if(i>0)Thread.Sleep(50);
                var after=Read(api);
                if(after.Active(preset))return after;
            }
            throw new InvalidOperationException("Windows 未应用全部默认设备。");
        }catch(Exception ex){
            bool restored=true;
            foreach(var change in changes.Take(started).Reverse()){
                for(int role=0;role<3;role++){
                    try{
                        var original=change.old[role];
                        if(Same(original,api.Default(change.capture,role)))continue;
                        if(original!="")api.Set(original,role);
                    }catch(Exception error){Store.Log(error);}
                }
                try{restored&=change.old.SequenceEqual(Defaults(api,change.capture),StringComparer.OrdinalIgnoreCase);}
                catch{restored=false;}
            }
            throw new InvalidOperationException(restored?"切换未完成，已保留原设备。":"部分设备未能还原，请检查 Windows 声音设置。",ex);
        }
    }
}
